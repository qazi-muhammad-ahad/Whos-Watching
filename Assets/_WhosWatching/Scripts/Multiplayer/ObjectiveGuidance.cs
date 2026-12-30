using System;
using UnityEngine;

namespace WhosWatching
{
    public enum ObjectiveType : byte
    {
        PickupCrate,
        DeliverToCheckpoint,
        SabotageEnemy,
        CaptureFinalCrown,
        DefendOrDistract
    }

    [DisallowMultipleComponent]
    public sealed class ObjectiveGuidance : MonoBehaviour
    {
        public static ObjectiveGuidance Instance { get; private set; }

        public ObjectiveType CurrentType { get; private set; }
        public string PrimaryText { get; private set; } = "GET READY!";
        public string SecondaryText { get; private set; } = "Follow markers to complete objectives";
        public Vector3 TargetWorldPosition { get; private set; }
        public float TargetDistance { get; private set; }
        public bool HasActiveTarget { get; private set; }

        // 3D visual beacon marker
        Transform beaconTransform;
        Renderer beaconRenderer;
        Material beaconMaterial;
        MaterialPropertyBlock propBlock;

        // Banner toast notification on objective completion
        string toastTitle = "";
        string toastSubtitle = "";
        float toastTimer = 0f;
        int lastCompletedA = 0, lastCompletedB = 0;
        bool wasPlaying;
        double lastEndsAt;
        bool lastFinalUnlocked;
        int sabotageAlerted = -1;          // checkpoint index we already toasted about
        Transform ringTransform; Renderer ringRenderer; Material ringMaterial;

        void Awake()
        {
            if (Instance && Instance != this) { Destroy(this); return; }
            Instance = this;
            propBlock = new MaterialPropertyBlock();
            CreateBeaconVisual();
        }

        void OnDestroy()
        {
            if (beaconTransform) Destroy(beaconTransform.gameObject);
            if (beaconMaterial) Destroy(beaconMaterial);
            if (ringTransform) Destroy(ringTransform.gameObject);
            if (ringMaterial) Destroy(ringMaterial);
            if (Instance == this) Instance = null;
        }

        void CreateBeaconVisual()
        {
            // Floating gem: a cube balanced on a vertex reads as a diamond from every angle.
            var beaconObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            beaconObj.name = "ObjectiveBeaconGem";
            beaconObj.transform.SetParent(transform, false);
            var col = beaconObj.GetComponent<Collider>();
            if (col) Destroy(col);
            beaconTransform = beaconObj.transform;
            beaconRenderer = beaconObj.GetComponent<Renderer>();
            beaconRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
            beaconMaterial = new Material(shader);
            beaconMaterial.EnableKeyword("_EMISSION");
            beaconRenderer.sharedMaterial = beaconMaterial;
            beaconObj.SetActive(false);

            // Ground ripple that pulses outward from the target.
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "ObjectiveBeaconRipple";
            ring.transform.SetParent(transform, false);
            var rc = ring.GetComponent<Collider>();
            if (rc) Destroy(rc);
            ringTransform = ring.transform;
            ringRenderer = ring.GetComponent<Renderer>();
            ringRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ringRenderer.receiveShadows = false;
            ringMaterial = ArenaGameplay.MakeGlowMaterial();
            ringRenderer.sharedMaterial = ringMaterial;
            ring.SetActive(false);
        }

        void Update()
        {
            var arena = ArenaGameplay.Instance;
            var lobby = TeamLobby.Instance;
            var session = NetworkGameManager.Instance;

            bool playingNow = arena && arena.IsSpawned && lobby && lobby.Playing.Value && !arena.Finished.Value;
            // A new round (start, or a solo restart mid-round) gets a fresh deadline: re-baseline the score toasts.
            bool newRound = playingNow && (!wasPlaying || (arena.EndsAt.Value - lastEndsAt > 1 && !arena.Overtime.Value));
            if (arena && arena.IsSpawned) lastEndsAt = arena.EndsAt.Value;
            if (newRound)
            {
                lastCompletedA = arena.CompletedCount(TeamId.A); lastCompletedB = arena.CompletedCount(TeamId.B);
                lastFinalUnlocked = false; sabotageAlerted = -1;
            }
            if (newRound)
                ShowToast($"{lobby.Name(TeamId.A).ToUpperInvariant()}  vs  {lobby.Name(TeamId.B).ToUpperInvariant()}", arena.FiniteSupply ? "Bank the most points before the neutral crates run out." :
                    arena.RandomSupply ? "Collect your color and hold E at the lit zone." : "Race to the crown!", 3f);
            wasPlaying = playingNow;

            if (!playingNow)
            {
                HasActiveTarget = false;
                HideBeacon();
                return;
            }

            var local = session && session.Network.LocalClient?.PlayerObject ?
                        session.Network.LocalClient.PlayerObject.GetComponent<NetworkPlayer>() : null;

            if (!local || !local.IsSpawned)
            {
                HasActiveTarget = false;
                HideBeacon();
                return;
            }

            // Track completions for celebration toasts
            int countA = arena.CompletedCount(TeamId.A);
            int countB = arena.CompletedCount(TeamId.B);
            if (countA > lastCompletedA)
            {
                ShowToast(local.Team.Value == TeamId.A ? "CHECKPOINT SECURED!" : $"{lobby.Name(TeamId.A).ToUpperInvariant()} SCORED!", 
                          local.Team.Value == TeamId.A ? "Great teamwork! Keep advancing!" : "Watch out! Reclaim ground with sabotage!", 3.5f);
            }
            else if (countA < lastCompletedA)
            {
                ShowToast(local.Team.Value == TeamId.A ? "CHECKPOINT SABOTAGED!" : "SABOTAGE SUCCESSFUL!",
                          local.Team.Value == TeamId.A ? "Enemy dismantled your crate!" : "Enemy progress reset!", 3.5f);
            }
            if (countB > lastCompletedB)
            {
                ShowToast(local.Team.Value == TeamId.B ? "CHECKPOINT SECURED!" : $"{lobby.Name(TeamId.B).ToUpperInvariant()} SCORED!",
                          local.Team.Value == TeamId.B ? "Great teamwork! Keep advancing!" : "Watch out! Reclaim ground with sabotage!", 3.5f);
            }
            else if (countB < lastCompletedB)
            {
                ShowToast(local.Team.Value == TeamId.B ? "CHECKPOINT SABOTAGED!" : "SABOTAGE SUCCESSFUL!",
                          local.Team.Value == TeamId.B ? "Enemy dismantled your crate!" : "Enemy progress reset!", 3.5f);
            }
            lastCompletedA = countA;
            lastCompletedB = countB;

            // Crown unlock moment
            bool unlocked = arena.FinalUnlocked(local.Team.Value);
            if (unlocked && !lastFinalUnlocked) ShowToast("CROWN UNLOCKED!", "Grab a crate and deliver it to the center crown to win!", 4f);
            lastFinalUnlocked = unlocked;

            // Our completed station is being sabotaged: warn once per attack
            int attacked = SabotagedStation(arena, local);
            if (attacked >= 0 && attacked != sabotageAlerted) ShowToast("STATION UNDER ATTACK!", "An enemy is sabotaging your station. Stop them!", 3f);
            sabotageAlerted = attacked;

            if (toastTimer > 0) toastTimer -= Time.deltaTime;

            // Evaluate optimal active objective
            EvaluateObjective(arena, lobby, local);

            // Update 3D beacon visual
            UpdateBeacon(local, lobby);
        }

        void EvaluateObjective(ArenaGameplay arena, TeamLobby lobby, NetworkPlayer local)
        {
            var team = local.Team.Value;
            var enemyTeam = team == TeamId.A ? TeamId.B : TeamId.A;
            int carried = arena.Carrying(local);
            bool isCarrying = carried >= 0;
            if (arena.RandomSupply)
            {
                int zone = isCarrying && arena.Crates[carried].LockedZone >= 0
                    ? arena.Crates[carried].LockedZone : arena.ActiveZone.Value;
                CurrentType = isCarrying ? ObjectiveType.DeliverToCheckpoint : ObjectiveType.PickupCrate;
                TargetWorldPosition = isCarrying && arena.ValidZone(zone)
                    ? arena.Checkpoints[zone].position : FindNearestCrate(arena, local, team);
                TargetDistance = Vector3.Distance(local.transform.position, TargetWorldPosition);
                HasActiveTarget = isCarrying ? arena.ValidZone(zone) : TargetDistance > 0;
                PrimaryText = !HasActiveTarget ? "WAITING FOR OBJECTIVE" :
                    isCarrying ? (zone != arena.ActiveZone.Value ? $"LOCKED ON ZONE {zone + 1}" : $"DELIVER TO ZONE {zone + 1}") :
                    arena.FiniteSupply ? "[F] PICK UP NEUTRAL CRATE" : "[F] PICK UP YOUR COLOR";
                SecondaryText = isCarrying ? $"Hold [E] to score {arena.Crates[carried].Points} at the pad" : "Follow the crate marker";
                return;
            }

            // Check if own team checkpoints are all done
            bool ownDone = true;
            int nextOwnCheckpoint = -1;
            for (int i = 0; i < arena.Checkpoints.Length; i++)
            {
                if (arena.Teams[i] == team && !arena.Completed[i])
                {
                    ownDone = false;
                    nextOwnCheckpoint = i;
                    break;
                }
            }

            // Check enemy checkpoints
            int enemyCheckpointToSabotage = -1;
            for (int i = 0; i < arena.Checkpoints.Length; i++)
            {
                if (arena.Teams[i] == enemyTeam && arena.Completed[i])
                {
                    enemyCheckpointToSabotage = i;
                    break;
                }
            }

            bool finalUnlocked = arena.FinalUnlocked(team);

            if (arena.Overtime.Value)
            {
                if (isCarrying && finalUnlocked)
                {
                    CurrentType = ObjectiveType.CaptureFinalCrown;
                    TargetWorldPosition = arena.Checkpoints[arena.FinalCheckpoint].position;
                    PrimaryText = "OVERTIME: DELIVER TO THE CROWN TO WIN!";
                    SecondaryText = "Hold [E] at the center platform. Stare down rivals!";
                    HasActiveTarget = true;
                }
                else if (enemyCheckpointToSabotage >= 0)
                {
                    CurrentType = ObjectiveType.SabotageEnemy;
                    TargetWorldPosition = arena.Checkpoints[enemyCheckpointToSabotage].position;
                    PrimaryText = "OVERTIME: SABOTAGE ENEMY CHECKPOINT TO WIN!";
                    SecondaryText = "Hold [E] at their station to trigger sudden-death victory!";
                    HasActiveTarget = true;
                }
                else
                {
                    CurrentType = ObjectiveType.PickupCrate;
                    TargetWorldPosition = FindNearestCrate(arena, local, team);
                    PrimaryText = "OVERTIME: GRAB A CRATE TO WIN!";
                    SecondaryText = "Press [F] at your supply to grab a delivery crate";
                    HasActiveTarget = true;
                }
            }
            else if (isCarrying)
            {
                if (!ownDone && nextOwnCheckpoint >= 0)
                {
                    CurrentType = ObjectiveType.DeliverToCheckpoint;
                    TargetWorldPosition = arena.Checkpoints[nextOwnCheckpoint].position;
                    PrimaryText = $"DELIVER CRATE TO STATION {(nextOwnCheckpoint % 2) + 1}";
                    SecondaryText = "Hold [E] at the station. Have allies look at you for 1.8x build speed!";
                    HasActiveTarget = true;
                }
                else if (finalUnlocked)
                {
                    CurrentType = ObjectiveType.CaptureFinalCrown;
                    TargetWorldPosition = arena.Checkpoints[arena.FinalCheckpoint].position;
                    PrimaryText = "DELIVER CRATE TO CENTER CROWN PLATFORM!";
                    SecondaryText = "Hold [E] at the golden crown platform to win the match!";
                    HasActiveTarget = true;
                }
                else
                {
                    CurrentType = ObjectiveType.DefendOrDistract;
                    TargetWorldPosition = arena.Checkpoints[arena.FinalCheckpoint].position;
                    PrimaryText = "DEFEND SUPPLY & DELIVER TO CENTER";
                    SecondaryText = "Stay alert. Press [Q] if you need to return your crate.";
                    HasActiveTarget = true;
                }
            }
            else
            {
                if (!ownDone)
                {
                    CurrentType = ObjectiveType.PickupCrate;
                    TargetWorldPosition = FindNearestCrate(arena, local, team);
                    PrimaryText = "PICK UP A TEAM SUPPLY CRATE";
                    SecondaryText = "Walk up to your base crate and press [F] to pick it up";
                    HasActiveTarget = true;
                }
                else if (finalUnlocked)
                {
                    CurrentType = ObjectiveType.PickupCrate;
                    TargetWorldPosition = FindNearestCrate(arena, local, team);
                    PrimaryText = "GET FINAL CRATE FOR CENTER CROWN!";
                    SecondaryText = "Pick up crate [F] and rush to the center platform!";
                    HasActiveTarget = true;
                }
                else if (enemyCheckpointToSabotage >= 0)
                {
                    CurrentType = ObjectiveType.SabotageEnemy;
                    TargetWorldPosition = arena.Checkpoints[enemyCheckpointToSabotage].position;
                    PrimaryText = "SABOTAGE ENEMY CHECKPOINT!";
                    SecondaryText = "Sneak over and hold [E] to dismantle their crate";
                    HasActiveTarget = true;
                }
                else
                {
                    CurrentType = ObjectiveType.DefendOrDistract;
                    TargetWorldPosition = arena.Checkpoints[arena.FinalCheckpoint].position;
                    PrimaryText = "PATROL & PROTECT YOUR BASE";
                    SecondaryText = "Watch allies to boost them, punch rivals with [Left Click]";
                    HasActiveTarget = true;
                }
            }

            TargetDistance = Vector3.Distance(local.transform.position, TargetWorldPosition);
        }

        Vector3 FindNearestCrate(ArenaGameplay arena, NetworkPlayer player, TeamId team)
        {
            Vector3 best = player.transform.position;
            float minDist = float.MaxValue;
            for (int i = 0; i < arena.Crates.Count; i++)
            {
                if (arena.Crates[i].Eligible(team) && arena.Crates[i].Available)
                {
                    float d = Vector3.Distance(player.transform.position, arena.Crates[i].Position);
                    if (d < minDist) { minDist = d; best = arena.Crates[i].Position; }
                }
            }
            return best;
        }

        void HideBeacon()
        {
            if (beaconTransform) beaconTransform.gameObject.SetActive(false);
            if (ringTransform) ringTransform.gameObject.SetActive(false);
        }

        public static Color TypeColor(ObjectiveType type) => type switch
        {
            ObjectiveType.CaptureFinalCrown => GameUI.Gold,
            ObjectiveType.SabotageEnemy => new Color(1f, 0.35f, 0.35f),
            ObjectiveType.DefendOrDistract => GameUI.SkyBlue,
            _ => GameUI.Mint
        };
        public static string TypeIcon(ObjectiveType type) => type switch
        {
            ObjectiveType.PickupCrate => "▣",
            ObjectiveType.DeliverToCheckpoint => "⚑",
            ObjectiveType.SabotageEnemy => "✖",
            ObjectiveType.CaptureFinalCrown => "♛",
            _ => "◆"
        };
        public static string TypeVerb(ObjectiveType type) => type switch
        {
            ObjectiveType.PickupCrate => "PICK UP",
            ObjectiveType.DeliverToCheckpoint => "DELIVER",
            ObjectiveType.SabotageEnemy => "SABOTAGE",
            ObjectiveType.CaptureFinalCrown => "CROWN",
            _ => "DEFEND"
        };

        void UpdateBeacon(NetworkPlayer local, TeamLobby lobby)
        {
            if (!beaconTransform || !HasActiveTarget) { HideBeacon(); return; }
            beaconTransform.gameObject.SetActive(true);

            Color c = CurrentType == ObjectiveType.DeliverToCheckpoint ? lobby.Color(local.Team.Value) : TypeColor(CurrentType);
            float t = Time.time;
            bool crown = CurrentType == ObjectiveType.CaptureFinalCrown;
            beaconTransform.position = TargetWorldPosition + Vector3.up * (2.3f + Mathf.Sin(t * 2.4f) * 0.18f);
            beaconTransform.rotation = Quaternion.Euler(0, t * 90f, 0) * Quaternion.Euler(45f, 0, 35.264f);
            float s = 0.42f * (1f + Mathf.Sin(t * 5f) * 0.05f);
            beaconTransform.localScale = Vector3.one * s;
            propBlock.Clear();
            propBlock.SetColor("_BaseColor", Color.Lerp(c, Color.white, 0.25f));
            propBlock.SetColor("_EmissionColor", c * 1.6f);
            beaconRenderer.SetPropertyBlock(propBlock);

            if (ringTransform)
            {
                ringTransform.gameObject.SetActive(true);
                float phase = Mathf.Repeat(t * 0.75f, 1f);
                float size = 0.7f + phase * 2.2f;
                ringTransform.position = TargetWorldPosition + Vector3.up * (crown ? 0.56f : 0.1f);
                ringTransform.localScale = new Vector3(size, 0.01f, size);
                propBlock.Clear();
                var rc = c; rc.a = 0.5f * (1f - phase);
                propBlock.SetColor("_BaseColor", rc);
                propBlock.SetColor("_EmissionColor", c * (1.2f * (1f - phase)));
                ringRenderer.SetPropertyBlock(propBlock);
            }
        }

        // Index of one of the local team's completed stations an enemy is currently working on, or -1.
        static int SabotagedStation(ArenaGameplay arena, NetworkPlayer local)
        {
            var session = NetworkGameManager.Instance;
            if (!session) return -1;
            foreach (var p in session.Gaze.Players)
            {
                if (!p || !p.IsSpawned || p.Team.Value == local.Team.Value || p.Team.Value == TeamId.None || !p.Working.Value) continue;
                int i = NearestCheckpoint(arena, p.transform.position, ArenaGameplay.Reach + 1.2f);
                if (i >= 0 && i != arena.FinalCheckpoint && arena.Teams[i] == local.Team.Value && arena.Completed[i]) return i;
            }
            return -1;
        }

        static int NearestCheckpoint(ArenaGameplay arena, Vector3 pos, float within)
        {
            int best = -1; float bestD = within * within;
            for (int i = 0; i < arena.Checkpoints.Length; i++)
            {
                if (!arena.Checkpoints[i]) continue;
                float d = (arena.Checkpoints[i].position - pos).sqrMagnitude;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        public void ShowToast(string title, string subtitle, float duration = 3.5f)
        {
            toastTitle = title;
            toastSubtitle = subtitle;
            toastTimer = duration;
        }

        public void DrawGUI(Camera playerCamera)
        {
            var arena = ArenaGameplay.Instance;
            var lobby = TeamLobby.Instance;
            var session = NetworkGameManager.Instance;
            var local = session && session.Network.LocalClient?.PlayerObject ?
                        session.Network.LocalClient.PlayerObject.GetComponent<NetworkPlayer>() : null;
            if (playerCamera && arena && arena.IsSpawned && lobby && local && arena.Completed.Count == arena.Checkpoints.Length)
                DrawWorldMarkers(playerCamera, arena, lobby, local);

            // Toast
            if (toastTimer > 0)
            {
                float toastW = 460, toastH = 64;
                float toastX = GameUI.Width / 2 - toastW / 2;
                float toastY = arena && arena.RandomSupply ? 152 : 132;
                GameUI.Card(new Rect(toastX, toastY, toastW, toastH), new Color(0.04f, 0.08f, 0.12f, 0.95f));
                GameUI.Fill(new Rect(toastX, toastY, toastW, 3), GameUI.Gold, false);
                GUI.Label(new Rect(toastX, toastY + 8, toastW, 26), toastTitle, GameUI.Step);
                GUI.Label(new Rect(toastX, toastY + 34, toastW, 22), toastSubtitle, GameUI.Center);
            }

            if (!HasActiveTarget)
            {
                if (arena && arena.RandomSupply)
                {
                    var waiting = new Rect(GameUI.Width / 2 - 220, 110, 440, 34);
                    GameUI.Card(waiting);
                    GUI.Label(waiting, "No free crate   /   Guard allies or snatch with R", GameUI.Center);
                }
                return;
            }
            Color accent = TypeColor(CurrentType);

            // Compact single-line banner: icon · objective · distance
            float bannerW = 440, bannerH = 34;
            float bannerX = GameUI.Width / 2 - bannerW / 2, bannerY = arena && arena.RandomSupply ? 110 : 82;
            GameUI.Card(new Rect(bannerX, bannerY, bannerW, bannerH), new Color(0.035f, 0.065f, 0.09f, 0.90f));
            GameUI.Fill(new Rect(bannerX, bannerY, 30, bannerH), new Color(accent.r * 0.3f, accent.g * 0.3f, accent.b * 0.3f, 0.95f), false);
            GameUI.Fill(new Rect(bannerX, bannerY, 3, bannerH), accent, false);
            var iconStyle = new GUIStyle(GameUI.Heading) { alignment = TextAnchor.MiddleCenter, fontSize = 16 };
            iconStyle.normal.textColor = accent;
            GUI.Label(new Rect(bannerX, bannerY, 30, bannerH), TypeIcon(CurrentType), iconStyle);
            bool inReach = TargetDistance < ArenaGameplay.Reach + 0.2f;
            string distTag = inReach ? "IN REACH" : $"{Mathf.RoundToInt(TargetDistance)}m";
            var distStyle = new GUIStyle(GameUI.BoldLabel) { alignment = TextAnchor.MiddleRight };
            distStyle.normal.textColor = inReach ? GameUI.Mint : GameUI.Cream;
            GUI.Label(new Rect(bannerX + 38, bannerY + 6, bannerW - 120, 22), PrimaryText, GameUI.Heading);
            GUI.Label(new Rect(bannerX + bannerW - 86, bannerY + 6, 76, 22), distTag, distStyle);

            if (playerCamera == null) return;
            Vector2 gui = HudMath.ToGui(playerCamera, TargetWorldPosition + Vector3.up * 1.2f, out bool behind);
            bool off = HudMath.EdgeClamp(gui, behind, new Vector2(GameUI.Width, GameUI.Height), 54, out Vector2 at, out float angle);
            // Fade as you arrive; the reticle and work bar take over within reach.
            float fade = Mathf.Clamp01(Mathf.InverseLerp(ArenaGameplay.Reach, ArenaGameplay.Reach + 5f, TargetDistance));
            if (off)
            {
                float a = Mathf.Max(0.45f, fade);
                Vector2 dir = new(Mathf.Sin(angle * Mathf.Deg2Rad), -Mathf.Cos(angle * Mathf.Deg2Rad));
                Vector2 tip = at + dir * 26;
                var ac = accent; ac.a = a;
                HudTextures.DrawRotated(new Rect(tip.x - 14, tip.y - 14, 28, 28), HudTextures.Arrow, ac, angle);
                DrawBadge(at, 34, accent, a);
                var dl = new GUIStyle(GameUI.BoldLabel) { alignment = TextAnchor.MiddleCenter, fontSize = 12 };
                GameUI.OutlinedLabel(new Rect(at.x - 40, at.y + 18, 80, 18), $"{Mathf.RoundToInt(TargetDistance)}m", dl, new Color(1, 1, 1, a), new Color(0, 0, 0, a), 1.5f);
            }
            else if (fade > 0.01f)
            {
                // On-screen pin: icon + verb + distance, scaled with distance
                float sc = Mathf.Clamp(1.2f - TargetDistance / 45f, 0.75f, 1.15f);
                float pw = 120 * sc, ph = 26 * sc;
                Vector2 top = new(at.x, at.y - 30 * sc);
                var bg = new Color(0.04f, 0.08f, 0.12f, 0.85f * fade);
                GameUI.Fill(new Rect(top.x - pw * 0.5f, top.y - ph, pw, ph), bg, false);
                GameUI.Fill(new Rect(top.x - pw * 0.5f, top.y - ph, pw, 2), new Color(accent.r, accent.g, accent.b, fade), false);
                var ps = new GUIStyle(GameUI.BoldLabel) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(13 * sc) };
                ps.normal.textColor = new Color(1, 1, 1, fade);
                GUI.Label(new Rect(top.x - pw * 0.5f, top.y - ph, pw, ph), $"{TypeVerb(CurrentType)}  ·  {Mathf.RoundToInt(TargetDistance)}m", ps);
                DrawBadge(new Vector2(top.x, top.y + 12 * sc), 26 * sc, accent, fade);
            }
        }

        static void DrawBadge(Vector2 c, float size, Color accent, float alpha)
        {
            HudTextures.DrawTinted(new Rect(c.x - size * 0.5f, c.y - size * 0.5f, size, size), HudTextures.Dot, new Color(0.03f, 0.06f, 0.1f, 0.9f * alpha));
            var ring = accent; ring.a = alpha;
            HudTextures.DrawTinted(new Rect(c.x - size * 0.5f, c.y - size * 0.5f, size, size), HudTextures.Ring, ring);
            var st = new GUIStyle(GameUI.Heading) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(size * 0.5f) };
            st.normal.textColor = new Color(accent.r, accent.g, accent.b, alpha);
            var oi = Instance;
            GUI.Label(new Rect(c.x - size * 0.5f, c.y - size * 0.5f - 1, size, size), oi ? TypeIcon(oi.CurrentType) : "◆", st);
        }

        // Crate icons, station progress rings, sabotage alert, locked crown.
        void DrawWorldMarkers(Camera cam, ArenaGameplay arena, TeamLobby lobby, NetworkPlayer local)
        {
            TeamId team = local.Team.Value;
            Color teamColor = lobby.Color(team);
            Vector2 size = new(GameUI.Width, GameUI.Height);
            Vector3 me = local.transform.position;

            // Own-team crates you could pick up
            if (arena.Carrying(local) < 0)
                for (int i = 0; i < arena.Crates.Count; i++)
                {
                    var crate = arena.Crates[i];
                    if (!crate.Eligible(team) || !crate.Available) continue;
                    Vector3 w = arena.Crates[i].Position + Vector3.up * 0.95f;
                    float d = Vector3.Distance(me, w);
                    if (d > 30f || d < (arena.RandomSupply ? .4f : 1.6f)) continue;
                    Vector2 g = HudMath.ToGui(cam, w, out bool behind);
                    if (behind || g.x < 0 || g.x > size.x || g.y < 0 || g.y > size.y) continue;
                    float s = Mathf.Lerp(24, 15, d / 30f);
                    HudTextures.DrawTinted(new Rect(g.x - s * 0.5f, g.y - s * 0.5f, s, s), HudTextures.Dot, new Color(0.03f, 0.06f, 0.1f, 0.8f));
                    var st = new GUIStyle(GameUI.BoldLabel) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(s * 0.62f) };
                    st.normal.textColor = arena.FiniteSupply ? GameUI.Gold : GameUI.Cream;
                    GUI.Label(new Rect(g.x - s * 0.5f, g.y - s * 0.5f - 1, s, s), arena.FiniteSupply ? crate.Points.ToString() : "F", st);
                    if (arena.RandomSupply && crate.ExpiresAt > 0 && d <= 18)
                    {
                        double now = arena.NetworkManager.ServerTime.Time;
                        Color ink = crate.ExpiresAt - now <= 10 ? GameUI.Coral : GameUI.Cream;
                        GameUI.OutlinedLabel(new Rect(g.x - 32, g.y + s * .5f, 64, 20),
                            MatchHud.Lifetime(crate, now), GameUI.Center, ink, Color.black, 1.5f);
                    }
                }

            // Work progress rings: teammates building, enemies sabotaging your stations
            var session = NetworkGameManager.Instance;
            for (int i = 0; i < arena.Checkpoints.Length; i++)
            {
                if (!arena.Checkpoints[i]) continue;
                float mine = 0, theirs = 0;
                foreach (var p in session.Gaze.Players)
                {
                    if (!p || !p.IsSpawned || !p.Working.Value) continue;
                    if (arena.RandomSupply)
                    {
                        int slot = arena.Carrying(p);
                        if (slot < 0 || arena.Crates[slot].LockedZone != i) continue;
                    }
                    else if (NearestCheckpoint(arena, p.transform.position, ArenaGameplay.Reach + 1.2f) != i) continue;
                    if (p.Team.Value == team) mine = Mathf.Max(mine, p.WorkProgress.Value);
                    else theirs = Mathf.Max(theirs, p.WorkProgress.Value);
                }
                bool underAttack = theirs > 0 && arena.Teams[i] == team && arena.Completed[i];
                if (mine <= 0 && !underAttack) continue;
                Vector3 w = arena.Checkpoints[i].position + Vector3.up * 1.9f;
                Vector2 g = HudMath.ToGui(cam, w, out bool behind);
                bool off = HudMath.EdgeClamp(g, behind, size, 70, out Vector2 at, out float angle);
                if (underAttack)
                {
                    Color red = GazeScreenFX.EnemyColor;
                    float pulse = 0.65f + 0.35f * Mathf.Sin(Time.time * 9f);
                    if (off)
                    {
                        Vector2 dir = new(Mathf.Sin(angle * Mathf.Deg2Rad), -Mathf.Cos(angle * Mathf.Deg2Rad));
                        HudTextures.DrawRotated(new Rect(at.x + dir.x * 24 - 13, at.y + dir.y * 24 - 13, 26, 26), HudTextures.Arrow, red, angle);
                    }
                    DrawProgressRing(at, 26, theirs, new Color(red.r, red.g, red.b, pulse));
                    var st = new GUIStyle(GameUI.BoldLabel) { alignment = TextAnchor.MiddleCenter, fontSize = 13 };
                    GameUI.OutlinedLabel(new Rect(at.x - 90, at.y + 30, 180, 20), "UNDER SABOTAGE!", st, red, new Color(0, 0, 0, 0.9f), 1.5f);
                }
                else if (!off) DrawProgressRing(at, 24, mine, teamColor);
            }

            // Locked crown hint
            int f = arena.FinalCheckpoint;
            if (!arena.RandomSupply && f >= 0 && f < arena.Checkpoints.Length && arena.Checkpoints[f] && !arena.FinalUnlocked(team))
            {
                Vector3 w = arena.Checkpoints[f].position + Vector3.up * 1.6f;
                float d = Vector3.Distance(me, w);
                Vector2 g = HudMath.ToGui(cam, w, out bool behind);
                if (!behind && d < 40f && g.x > 0 && g.x < size.x && g.y > 0 && g.y < size.y)
                {
                    var st = new GUIStyle(GameUI.BoldLabel) { alignment = TextAnchor.MiddleCenter, fontSize = 12 };
                    GameUI.OutlinedLabel(new Rect(g.x - 110, g.y - 10, 220, 20), "♛ LOCKED · build both stations", st,
                        new Color(GameUI.Muted.r, GameUI.Muted.g, GameUI.Muted.b, 0.9f), new Color(0, 0, 0, 0.8f), 1.5f);
                }
            }
        }

        // Ring of dots filled clockwise from the top.
        static void DrawProgressRing(Vector2 c, float radius, float progress, Color color)
        {
            const int N = 28;
            int lit = Mathf.Clamp(Mathf.RoundToInt(progress * N), 0, N);
            var dim = new Color(0, 0, 0, 0.55f * color.a);
            for (int k = 0; k < N; k++)
            {
                float a = (k / (float)N) * Mathf.PI * 2f;
                Vector2 p = c + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * radius;
                HudTextures.DrawTinted(new Rect(p.x - 3, p.y - 3, 6, 6), HudTextures.Dot, k < lit ? color : dim);
            }
            var st = new GUIStyle(GameUI.BoldLabel) { alignment = TextAnchor.MiddleCenter, fontSize = 12 };
            GameUI.OutlinedLabel(new Rect(c.x - 30, c.y - 10, 60, 20), $"{Mathf.RoundToInt(progress * 100)}%", st, Color.white, new Color(0, 0, 0, 0.85f), 1.5f);
        }
    }
}
