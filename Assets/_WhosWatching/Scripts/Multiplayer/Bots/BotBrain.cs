using System.Collections.Generic;
using UnityEngine;

namespace WhosWatching
{
    // Server-only controller for a practice bot. It plays through the same rules as a person:
    // it only produces move/look/work input and calls the same server actions (jump, punch, pickup).
    [DisallowMultipleComponent]
    public sealed class BotBrain : MonoBehaviour
    {
        NetworkPlayer self;
        BotTuning tuning;
        BotDifficulty appliedDifficulty = (BotDifficulty)255;

        public BotGoal Goal { get; private set; } = BotGoal.Idle;
        int targetIndex = -1;            // checkpoint or crate index for the current goal
        NetworkPlayer focus;             // escort target (human teammate)
        NetworkPlayer stareTarget;       // enemy being stared at (gaze debuff)
        float stareUntil;
        float nextPlan, rollUntil, sabotageRoll, escortRoll, punchRollAt;
        bool punchRollOk;

        // View (smoothed toward the desired look)
        float yaw, pitch;
        float noiseSeed;

        // Path following
        readonly List<Vector3> corners = new();
        int corner;
        Vector3 routedTo = new(float.NaN, 0, 0);
        float nextRoute;
        Vector3 steering;
        int layoutRevision = -1;

        // Stuck handling
        Vector3 lastProbe; float nextProbe; int stuck; float sidestepUntil; Vector3 sidestep;
        readonly Dictionary<int, float> avoidUntil = new(); // goal target blacklisted after repeated stuck

        public void Init(NetworkPlayer player)
        {
            self = player;
            yaw = player.transform.eulerAngles.y;
            noiseSeed = Random.value * 100f;
        }

        void Update()
        {
            if (!self || !self.IsSpawned || !self.IsServer) return;
            var arena = ArenaGameplay.Instance;
            var session = NetworkGameManager.Instance;
            if (!arena || !arena.IsSpawned || !session || !TeamLobby.GameplayAllowed) { Goal = BotGoal.Idle; return; }
            if (arena.Completed.Count != arena.Checkpoints.Length) return;
            if (layoutRevision != arena.LayoutRevision)
            {
                layoutRevision = arena.LayoutRevision;
                corners.Clear();
                nextPlan = nextRoute = sidestepUntil = 0;
                steering = Vector3.zero;
            }
            BotNav.Ensure(arena); // no-op after the first bake

            var difficulty = BotManager.Instance ? BotManager.Instance.Difficulty : BotDifficulty.Normal;
            if (difficulty != appliedDifficulty) { appliedDifficulty = difficulty; tuning = BotTuning.For(difficulty); }

            if (Time.time >= nextPlan)
            {
                nextPlan = Time.time + tuning.ReactionSeconds * Random.Range(0.8f, 1.25f);
                Plan(arena, session);
            }
            Act(arena, session);
        }

        // ── Planning ─────────────────────────────────────────────
        void Plan(ArenaGameplay arena, NetworkGameManager session)
        {
            if (Time.time >= rollUntil)
            {
                // Commit to a mood for a few seconds so bots don't dither between goals.
                rollUntil = Time.time + Random.Range(3f, 6f);
                sabotageRoll = Random.value; escortRoll = Random.value;
            }
            TeamId team = self.Team.Value;
            Vector3 pos = self.transform.position;
            int carried = arena.Carrying(self);

            int ownOpen = -1, ownCrate = -1, enemyDone = -1, openCount = 0;
            float bestOpen = float.MaxValue, bestCrate = float.MaxValue, bestEnemy = float.MaxValue;
            for (int i = 0; i < arena.Checkpoints.Length; i++)
            {
                if (i == arena.FinalCheckpoint || !arena.Checkpoints[i] || Avoided(i)) continue;
                float d = (arena.Checkpoints[i].position - pos).sqrMagnitude;
                if (arena.Teams[i] == team && !arena.Completed[i]) { openCount++; if (d < bestOpen) { bestOpen = d; ownOpen = i; } }
                else if (arena.Teams[i] != team && arena.Teams[i] != TeamId.None && arena.Completed[i] && d < bestEnemy) { bestEnemy = d; enemyDone = i; }
            }
            for (int i = 0; i < arena.Crates.Count; i++)
            {
                var c = arena.Crates[i];
                if (!c.Available || !c.Eligible(team) || Avoided(100 + i)) continue;
                float d = (arena.Crates[i].Position - pos).sqrMagnitude;
                if (d < bestCrate) { bestCrate = d; ownCrate = i; }
            }
            bool humanMate = false; int matesCarrying = 0; NetworkPlayer human = null;
            foreach (var p in session.Gaze.Players)
            {
                if (!p || p == self || !p.IsSpawned || p.Team.Value != team) continue;
                if (!p.Bot) { humanMate = true; human = p; }
                if (arena.Carrying(p) >= 0) matesCarrying++;
            }

            var snapshot = new BotSnapshot
            {
                Carrying = carried >= 0,
                FinalUnlocked = arena.FinalUnlocked(team),
                Overtime = arena.Overtime.Value,
                OwnOpenCheckpoint = ownOpen,
                OwnCrate = ownCrate,
                EnemyCompleted = enemyDone,
                HasHumanTeammate = humanMate,
                TeammateCovering = matesCarrying > 0 && matesCarrying >= Mathf.Max(1, openCount),
                SabotageRoll = sabotageRoll,
                EscortRoll = escortRoll
            };
            var goal = BotPlanner.Choose(snapshot, tuning);
            int target = goal switch
            {
                BotGoal.PickupCrate => ownCrate,
                BotGoal.Deliver => ownOpen,
                BotGoal.CaptureFinal => arena.FinalCheckpoint,
                BotGoal.Sabotage => enemyDone,
                _ => -1
            };
            if (arena.RandomSupply)
            {
                int locked = carried < 0 ? -1 : arena.Crates[carried].LockedZone;
                target = carried >= 0 ? (locked >= 0 ? locked : arena.ActiveZone.Value) : ownCrate;
                goal = target < 0 ? BotGoal.Defend : carried >= 0 ? BotGoal.Deliver : BotGoal.PickupCrate;
            }
            if (goal != Goal || target != targetIndex) { stuck = 0; corners.Clear(); routedTo = new Vector3(float.NaN, 0, 0); }
            Goal = goal; targetIndex = target;
            focus = goal == BotGoal.Escort ? human : null;
        }

        bool Avoided(int key) => avoidUntil.TryGetValue(key, out float until) && Time.time < until;

        // ── Acting ───────────────────────────────────────────────
        void Act(ArenaGameplay arena, NetworkGameManager session)
        {
            Vector3 eye = self.Eye ? self.Eye.position : self.transform.position + Vector3.up * 0.7f;
            Vector3 pos = self.transform.position;
            Vector3? destination = null;      // where to walk
            Vector3? look = null;             // what to aim at (null → face the walking direction)
            bool work = false;
            float arrive = 1.2f;              // stop walking within this horizontal distance

            switch (Goal)
            {
                case BotGoal.PickupCrate when targetIndex >= 0 && targetIndex < arena.Crates.Count:
                {
                    Vector3 point = arena.Crates[targetIndex].Position + Vector3.up * 0.35f;
                    destination = arena.Crates[targetIndex].Position; arrive = 1.3f;
                    if ((point - eye).sqrMagnitude < 3.2f * 3.2f) look = point;
                    if (arena.CanReach(self, point)) self.ServerPickup();
                    break;
                }
                case BotGoal.Deliver:
                case BotGoal.CaptureFinal:
                case BotGoal.Sabotage:
                    if (targetIndex >= 0 && targetIndex < arena.Checkpoints.Length && arena.Checkpoints[targetIndex])
                    {
                        var cp = arena.Checkpoints[targetIndex];
                        Vector3 point = cp.position + Vector3.up * 0.6f;
                        destination = cp.position; arrive = 1.6f;
                        if ((point - eye).sqrMagnitude < 3.4f * 3.4f) look = point;
                        work = arena.CanReach(self, point, cp);
                    }
                    break;
                case BotGoal.Escort when focus && focus.IsSpawned:
                {
                    // Trail the human and keep them in view: that is what buffs them.
                    Vector3 toBot = pos - focus.transform.position; toBot.y = 0;
                    if (toBot.sqrMagnitude < 0.01f) toBot = -focus.transform.forward;
                    destination = focus.transform.position + toBot.normalized * 4f; arrive = 1.5f;
                    look = focus.Chest ? focus.Chest.position : focus.transform.position;
                    break;
                }
                default: // Defend / Idle
                {
                    var threat = NearestEnemy(session, 16f, preferBusy: true);
                    if (threat)
                    {
                        look = threat.Chest ? threat.Chest.position : threat.transform.position;
                        bool busy = threat.Working.Value || arena.Carrying(threat) >= 0;
                        if (busy || (threat.transform.position - pos).sqrMagnitude < 6f * 6f)
                        { destination = threat.transform.position; arrive = 1.6f; }
                    }
                    else destination = GuardPoint(arena);
                    break;
                }
            }

            // Opportunistic: stare at a nearby enemy while walking (gaze debuff), or punch one up close.
            var close = NearestEnemy(session, 2.4f, preferBusy: true);
            bool swing = false;
            if (close && !work)
            {
                if (Time.time >= punchRollAt) { punchRollAt = Time.time + 0.6f; punchRollOk = Random.value < tuning.PunchChance; }
                if (punchRollOk && !close.Invulnerable) { look = close.Chest ? close.Chest.position : close.transform.position; swing = true; }
            }
            else if (look == null && !work && Goal != BotGoal.PickupCrate)
            {
                // Hold a stare for a couple of seconds so the gaze lock (0.15 s) actually lands.
                bool staring = stareTarget && stareTarget.IsSpawned && Time.time < stareUntil &&
                    (stareTarget.transform.position - pos).sqrMagnitude < 15f * 15f;
                if (!staring && Time.time >= stareUntil + 0.5f && Random.value < tuning.StareBias * Time.deltaTime * 2f)
                {
                    stareTarget = NearestEnemy(session, 14f, preferBusy: true);
                    stareUntil = Time.time + Random.Range(1.5f, 3f);
                    staring = stareTarget;
                }
                if (staring) look = stareTarget.Chest ? stareTarget.Chest.position : stareTarget.transform.position;
            }

            // Movement
            Vector3 walk = Vector3.zero;
            if (destination.HasValue)
            {
                Vector3 flat = destination.Value - pos; flat.y = 0;
                if (flat.magnitude > arrive && !work) walk = Steer(destination.Value, pos);
            }
            if (!work && Time.time < sidestepUntil && BotNav.Clear(pos, pos + sidestep)) walk = sidestep;
            steering = walk == Vector3.zero ? Vector3.zero : Vector3.MoveTowards(steering, walk, 9f * Time.deltaTime);
            if (steering != Vector3.zero && !BotNav.Clear(pos, pos + steering * .6f)) steering = walk;
            walk = steering;
            CheckStuck(walk.sqrMagnitude > 0.01f, pos);

            // View: aim at the look point, else face where we're going.
            float wantYaw = yaw, wantPitch = 0;
            if (look.HasValue) { var a = BotPlanner.LookAngles(eye, look.Value); wantYaw = a.x; wantPitch = a.y; }
            else if (walk.sqrMagnitude > 0.01f) wantYaw = Mathf.Atan2(walk.x, walk.z) * Mathf.Rad2Deg;
            float step = tuning.TurnDegreesPerSec * Time.deltaTime;
            yaw = Mathf.MoveTowardsAngle(yaw, wantYaw, step);
            pitch = Mathf.MoveTowards(pitch, wantPitch, step);
            float t = Time.time * 0.7f + noiseSeed;
            float noisyYaw = yaw + (Mathf.PerlinNoise(t, 0) - 0.5f) * 2f * tuning.AimErrorDegrees;
            float noisyPitch = Mathf.Clamp(pitch + (Mathf.PerlinNoise(0, t) - 0.5f) * 2f * tuning.AimErrorDegrees * 0.5f, -80, 80);

            Vector2 stick = BotPlanner.LocalMove(walk, noisyYaw) * (tuning.MoveScale * walk.magnitude);
            self.ServerApplyBotInput(stick, Mathf.Repeat(noisyYaw, 360), noisyPitch, work);

            if (swing && self.PunchReady && Mathf.Abs(Mathf.DeltaAngle(yaw, wantYaw)) < 25f) self.ServerPunch();
        }

        Vector3 Steer(Vector3 goal, Vector3 pos)
        {
            if (Time.time >= nextRoute || float.IsNaN(routedTo.x) || (routedTo - goal).sqrMagnitude > 1f)
            {
                nextRoute = Time.time + .45f; routedTo = goal; corner = 0;
                if (!BotNav.Route(pos, goal, corners)) corners.Clear();
            }
            if (corners.Count == 0) return Vector3.zero;
            // The first sample is the current position. A path corner can sit on
            // a polygon edge where a ray test to the exact vertex reports a hit.
            while (corner + 1 < corners.Count)
            {
                Vector3 delta = corners[corner] - pos;
                delta.y = 0;
                if (delta.sqrMagnitude > .04f) break;
                corner++;
            }
            // Look ahead only across connected walkable ground. Never cut across a gap.
            while (corner + 1 < corners.Count && BotNav.Clear(pos, corners[corner+1])) corner++;
            Vector3 next = corners[corner];
            Vector3 dir = next - pos; dir.y = 0;
            return dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.zero;
        }

        void CheckStuck(bool wantsToMove, Vector3 pos)
        {
            if (Time.time < nextProbe) return;
            nextProbe = Time.time + 1f;
            float moved = Vector3.Distance(new Vector3(pos.x, 0, pos.z), new Vector3(lastProbe.x, 0, lastProbe.z));
            lastProbe = pos;
            if (!wantsToMove || moved > 0.35f) { stuck = 0; return; }
            stuck++;
            Vector3 side = Quaternion.Euler(0, Random.value < 0.5f ? 90 : -90, 0) * (Quaternion.Euler(0, yaw, 0) * Vector3.forward);
            sidestep = BotNav.Clear(pos, pos + side) ? side : -side;
            sidestepUntil = Time.time + .18f;
            corners.Clear(); routedTo = new Vector3(float.NaN, 0, 0);
            if (stuck >= 4)
            {
                // Give up on this target for a while and re-plan.
                int key = Goal == BotGoal.PickupCrate ? 100 + targetIndex : targetIndex;
                if (targetIndex >= 0 && Goal != BotGoal.CaptureFinal) avoidUntil[key] = Time.time + 6f;
                stuck = 0; nextPlan = 0;
            }
        }

        NetworkPlayer NearestEnemy(NetworkGameManager session, float range, bool preferBusy)
        {
            NetworkPlayer best = null; float bestScore = float.MaxValue;
            Vector3 pos = self.transform.position;
            foreach (var p in session.Gaze.Players)
            {
                if (!p || !p.IsSpawned || p.Team.Value == self.Team.Value || p.Team.Value == TeamId.None) continue;
                float d = (p.transform.position - pos).sqrMagnitude;
                if (d > range * range) continue;
                float score = d;
                if (preferBusy && (p.Working.Value || (ArenaGameplay.Instance && ArenaGameplay.Instance.Carrying(p) >= 0))) score *= 0.35f;
                if (score < bestScore) { bestScore = score; best = p; }
            }
            return best;
        }

        // Stand between the enemy base and our completed stations; fall back to the map middle.
        Vector3 GuardPoint(ArenaGameplay arena)
        {
            TeamId team = self.Team.Value;
            Vector3 sum = Vector3.zero; int n = 0;
            for (int i = 0; i < arena.Checkpoints.Length; i++)
                if (arena.Checkpoints[i] && arena.Teams[i] == team && arena.Completed[i]) { sum += arena.Checkpoints[i].position; n++; }
            if (n > 0) return sum / n;
            if (arena.FinalCheckpoint >= 0 && arena.FinalCheckpoint < arena.Checkpoints.Length && arena.Checkpoints[arena.FinalCheckpoint])
                return arena.Checkpoints[arena.FinalCheckpoint].position;
            return arena.transform.position;
        }
    }
}
