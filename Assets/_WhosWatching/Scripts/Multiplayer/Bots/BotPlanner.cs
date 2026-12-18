using UnityEngine;

namespace WhosWatching
{
    public enum BotDifficulty : byte { Easy, Normal, Hard }

    public enum BotGoal : byte
    {
        Idle,
        PickupCrate,   // walk to an own-team crate and pick it up
        Deliver,       // carry a crate to an unfinished own checkpoint and hold work
        CaptureFinal,  // carry a crate to the unlocked crown and hold work
        Sabotage,      // hold work on a completed enemy checkpoint
        Escort,        // stay near a human teammate and keep them in view (ally gaze buff)
        Defend         // guard own stations, stare at enemies (gaze debuff), punch intruders
    }

    // Everything the planner needs, gathered by BotBrain. Indices are -1 when there is none.
    public struct BotSnapshot
    {
        public bool Carrying;
        public bool FinalUnlocked;
        public bool Overtime;
        public int OwnOpenCheckpoint;      // nearest unfinished own checkpoint
        public int OwnCrate;               // nearest available own-team crate
        public int EnemyCompleted;         // nearest completed enemy checkpoint
        public bool HasHumanTeammate;
        public bool TeammateCovering;      // another teammate is already doing the crate run
        public float SabotageRoll;         // 0..1, rolled per decision cycle
        public float EscortRoll;           // 0..1, rolled per decision cycle
    }

    public struct BotTuning
    {
        public float ReactionSeconds;   // delay between re-planning
        public float TurnDegreesPerSec; // how fast the bot can turn its view
        public float AimErrorDegrees;   // wobble added to aim
        public float MoveScale;         // 0..1 stick magnitude (Easy bots walk slower)
        public float PunchChance;       // chance per opportunity to swing
        public float SabotageBias;      // how eagerly it sabotages instead of defending
        public float EscortBias;        // how often a bot teammate escorts / watches the human
        public float StareBias;         // how often it turns to stare at nearby enemies

        public static BotTuning For(BotDifficulty d) => d switch
        {
            BotDifficulty.Easy => new BotTuning
            {
                ReactionSeconds = 0.65f, TurnDegreesPerSec = 200, AimErrorDegrees = 7, MoveScale = 0.72f,
                PunchChance = 0.2f, SabotageBias = 0.25f, EscortBias = 0.35f, StareBias = 0.25f
            },
            BotDifficulty.Hard => new BotTuning
            {
                ReactionSeconds = 0.12f, TurnDegreesPerSec = 600, AimErrorDegrees = 1, MoveScale = 1f,
                PunchChance = 0.95f, SabotageBias = 0.85f, EscortBias = 0.7f, StareBias = 0.9f
            },
            _ => new BotTuning
            {
                ReactionSeconds = 0.3f, TurnDegreesPerSec = 360, AimErrorDegrees = 3, MoveScale = 0.9f,
                PunchChance = 0.55f, SabotageBias = 0.55f, EscortBias = 0.55f, StareBias = 0.6f
            }
        };
    }

    // Pure decision logic: no Unity objects, so it is unit-testable.
    public static class BotPlanner
    {
        public static BotGoal Choose(in BotSnapshot s, in BotTuning t)
        {
            if (s.Carrying)
            {
                if (s.FinalUnlocked) return BotGoal.CaptureFinal;
                if (s.OwnOpenCheckpoint >= 0) return BotGoal.Deliver;
                return BotGoal.Defend; // nothing to build right now: hold the crate and guard
            }
            // Overtime: a successful sabotage wins outright.
            if (s.Overtime && s.EnemyCompleted >= 0) return BotGoal.Sabotage;
            bool needSupply = s.OwnOpenCheckpoint >= 0 || s.FinalUnlocked;
            if (needSupply && s.OwnCrate >= 0 && !s.TeammateCovering) return BotGoal.PickupCrate;
            if (s.EnemyCompleted >= 0 && s.SabotageRoll < t.SabotageBias) return BotGoal.Sabotage;
            if (s.HasHumanTeammate && s.EscortRoll < t.EscortBias) return BotGoal.Escort;
            if (needSupply && s.OwnCrate >= 0) return BotGoal.PickupCrate;
            if (s.EnemyCompleted >= 0) return BotGoal.Sabotage;
            return BotGoal.Defend;
        }

        // Yaw/pitch (degrees, NetworkPlayer convention: positive pitch looks down) from an eye to a point.
        public static Vector2 LookAngles(Vector3 eye, Vector3 point)
        {
            Vector3 d = point - eye;
            float flat = new Vector2(d.x, d.z).magnitude;
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(d.y, Mathf.Max(0.001f, flat)) * Mathf.Rad2Deg;
            return new Vector2(Mathf.Repeat(yaw, 360), Mathf.Clamp(pitch, -80, 80));
        }

        // World-space horizontal direction to the local move stick for a body facing `yaw`.
        public static Vector2 LocalMove(Vector3 worldDirection, float yaw)
        {
            worldDirection.y = 0;
            if (worldDirection.sqrMagnitude < 0.0001f) return Vector2.zero;
            Vector3 local = Quaternion.Euler(0, -yaw, 0) * worldDirection.normalized;
            return new Vector2(local.x, local.z);
        }
    }
}
