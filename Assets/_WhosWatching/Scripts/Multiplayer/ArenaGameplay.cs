using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace WhosWatching
{
    public struct ArenaCrate : INetworkSerializable, IEquatable<ArenaCrate>
    {
        public bool Active;
        public ulong Carrier; // NetworkPlayer.PlayerKey of the carrier, or Nobody
        public const ulong Nobody = ulong.MaxValue;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        { s.SerializeValue(ref Active); s.SerializeValue(ref Carrier); }
        public bool Equals(ArenaCrate other) => Active == other.Active && Carrier == other.Carrier;
    }

    // Scene-authored locations, server-owned state. Visual replicas never run gameplay physics.
    public sealed class ArenaGameplay : NetworkBehaviour
    {
        public static ArenaGameplay Instance { get; private set; }
        public Transform SpawnA, SpawnB;
        public Transform[] Checkpoints = Array.Empty<Transform>();
        public TeamId[] Teams = Array.Empty<TeamId>();
        public TeamId[] CrateTeams = Array.Empty<TeamId>();
        public int FinalCheckpoint = 4;
        public NetworkVariable<double> EndsAt = new(0);
        public NetworkVariable<bool> Finished = new(false);
        public NetworkVariable<bool> Overtime = new(false);
        public NetworkVariable<TeamId> Winner = new(TeamId.None);
        // Taken by the server the moment the match ends, so the results still show players who leave.
        // Roster lines are "name\tcharacter\tbot" separated by '\n'.
        public NetworkVariable<FixedString512Bytes> RosterA = new(default), RosterB = new(default);
        public NetworkVariable<FixedString64Bytes> ResultNameA = new(default), ResultNameB = new(default);
        bool rosterTaken;
        public const double RoundSeconds = 300;
        public const double OvertimeSeconds = 180;
        public Vector3[] CrateHomes = Array.Empty<Vector3>();
        public GameObject CratePrefab;
        public float DeathHeight = -8, WorkSeconds = 3, SabotageSeconds = 4;
        public NetworkList<bool> Completed;
        public NetworkList<ArenaCrate> Crates;
        readonly Dictionary<ulong, int> workTargets = new();
        readonly List<Transform> boxes = new(), markers = new();
        Material visualMaterial, glowMaterial;
        // Station highlighting: glowing floor pad + light beam + point light per checkpoint
        readonly List<Renderer> stationPads = new(), stationBeams = new();
        readonly List<Light> stationLights = new();
        readonly List<float> stationSizes = new();
        public const float Reach = 2.8f;
        void Awake() { Instance = this; Completed = new(); Crates = new(); }
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }
        public override void OnNetworkSpawn()
        {
            if (IsServer) SpawnEveryone();
            MakeVisuals();
        }
        public override void OnNetworkDespawn()
        {
            foreach (var t in boxes) if (t) Destroy(t.gameObject);
            foreach (var t in markers) if (t) Destroy(t.gameObject);
            foreach (var r in stationPads) if (r) Destroy(r.gameObject);
            foreach (var r in stationBeams) if (r) Destroy(r.gameObject);
            foreach (var l in stationLights) if (l) Destroy(l.gameObject);
            boxes.Clear(); markers.Clear();
            stationPads.Clear(); stationBeams.Clear(); stationLights.Clear(); stationSizes.Clear();
            if (visualMaterial) Destroy(visualMaterial);
            if (glowMaterial) Destroy(glowMaterial);
        }
        public void ResetRound()
        {
            if (!IsServer) return;
            Completed.Clear(); Crates.Clear(); workTargets.Clear();
            Finished.Value = false; Overtime.Value = false; Winner.Value = TeamId.None;
            RosterA.Value = default; RosterB.Value = default; ResultNameA.Value = default; ResultNameB.Value = default;
            rosterTaken = false;
            EndsAt.Value = NetworkManager.ServerTime.Time + RoundSeconds;
            for (int i = 0; i < Checkpoints.Length; i++)
                Completed.Add(false);
            for (int i = 0; i < CrateHomes.Length; i++)
                Crates.Add(new ArenaCrate { Active = true, Carrier = ArenaCrate.Nobody });
            foreach (var p in NetworkGameManager.Instance.Gaze.Players) { p.WorkProgress.Value = 0; p.Working.Value = false; }
        }
        public int Carrying(NetworkPlayer p)
        {
            for (int i = 0; i < Crates.Count; i++)
                if (Crates[i].Active && Crates[i].Carrier == p.PlayerKey) return i;
            return -1;
        }
        public void Release(NetworkPlayer p)
        {
            if (!IsServer) return;
            int i = Carrying(p);
            if (i >= 0) {
                Crates[i] = new ArenaCrate { Active = true, Carrier = ArenaCrate.Nobody };
                SoundRpc(ArenaSound.CrateReturn, p.transform.position);
            }
            workTargets.Remove(p.PlayerKey); p.WorkProgress.Value = 0; p.Working.Value = false;
        }
        public Vector3 SpawnPosition(NetworkPlayer p)
        {
            var anchor = p.Team.Value == TeamId.B ? SpawnB : SpawnA;
            int slot = 0;
            foreach (var other in NetworkGameManager.Instance.Gaze.Players)
                if (other.Team.Value == p.Team.Value && other.PlayerKey < p.PlayerKey) slot++;
            return anchor.position + anchor.right * (slot == 0 ? -0.7f : 0.7f);
        }
        public void Respawn(NetworkPlayer p)
        {
            if (!IsServer) return;
            Release(p);
            var anchor = p.Team.Value == TeamId.B ? SpawnB : SpawnA;
            p.ServerRespawn(SpawnPosition(p), anchor.eulerAngles.y);
        }
        public void SpawnEveryone()
        {
            if (!IsServer) return;
            ResetRound();
            foreach (var p in NetworkGameManager.Instance.Gaze.Players) Respawn(p);
        }
        public bool CanReach(NetworkPlayer p, Vector3 point, Transform target = null)
        {
            Vector3 eye = p.Eye.position, delta = point - eye;
            if (delta.sqrMagnitude > Reach * Reach) return false;
            // Require looking toward the interaction, but allow looking slightly above low crates.
            if (Vector3.Dot(p.AcceptedRotation * Vector3.forward, delta.normalized) < 0.25f) return false;
            foreach (var hit in Physics.RaycastAll(eye, delta.normalized, delta.magnitude, ~((1 << 8) | (1 << 9)), QueryTriggerInteraction.Ignore))
                if (!target || !hit.transform.IsChildOf(target)) return false;
            return true;
        }
        public void Pickup(NetworkPlayer p)
        {
            if (!IsServer || !p.FreshInput || Carrying(p) >= 0) return;
            int best = -1; float distance = float.MaxValue;
            for (int i = 0; i < Crates.Count; i++)
            {
                if (!Crates[i].Active || Crates[i].Carrier != ArenaCrate.Nobody || CrateTeams[i] != p.Team.Value || !CanReach(p, CrateHomes[i] + Vector3.up * 0.35f)) continue;
                float d = (CrateHomes[i] - p.transform.position).sqrMagnitude;
                if (d < distance) { best = i; distance = d; }
            }
            if (best >= 0) {
                Crates[best] = new ArenaCrate { Active = true, Carrier = p.PlayerKey };
                SoundRpc(ArenaSound.CratePickup, p.transform.position);
            }
        }
        [Rpc(SendTo.ClientsAndHost)]
        void SoundRpc(ArenaSound sound, Vector3 position)
        {
            if (ArenaAudio.Instance) ArenaAudio.Instance.PlayEvent(sound, position);
        }
        void FixedUpdate()
        {
            if (!IsSpawned || !IsServer) return;
            if (TeamLobby.Instance.Playing.Value && !Finished.Value && NetworkManager.ServerTime.Time >= EndsAt.Value)
            {
                if (Overtime.Value) { Winner.Value = TeamId.None; Finished.Value = true; }
                else
                {
                    Winner.Value = RegulationWinner(CompletedCount(TeamId.A), CompletedCount(TeamId.B));
                    if (Winner.Value != TeamId.None) Finished.Value = true;
                    else { Overtime.Value = true; EndsAt.Value += OvertimeSeconds; }
                }
            }
            // Returning a departed player's (or removed bot's) crate maintains supply without spawning duplicates.
            for (int i = 0; i < Crates.Count; i++)
                if (Crates[i].Carrier != ArenaCrate.Nobody && !PlayerPresent(Crates[i].Carrier))
                    Crates[i] = new ArenaCrate { Active = true, Carrier = ArenaCrate.Nobody };
            foreach (var p in NetworkGameManager.Instance.Gaze.Players)
            {
                if (!p || !p.IsSpawned) continue;
                if (p.transform.position.y < DeathHeight) { Respawn(p); continue; }
                int target = -1, carried = Carrying(p);
                if (p.FreshInput && p.HeldWork)
                    for (int i = 0; i < Completed.Count; i++)
                    {
                        bool own = Teams[i] == p.Team.Value || i == FinalCheckpoint;
                        if (i == FinalCheckpoint && !FinalUnlocked(p.Team.Value)) continue;
                        if ((own ? !Completed[i] && carried >= 0 : Completed[i]) && CanReach(p, Checkpoints[i].position + Vector3.up * 0.6f, Checkpoints[i]))
                        { target = i; break; }
                    }
                p.Working.Value = target >= 0;
                if (target < 0) { p.WorkProgress.Value = 0; workTargets.Remove(p.PlayerKey); continue; }
                if (!workTargets.TryGetValue(p.PlayerKey, out int previous) || previous != target) p.WorkProgress.Value = 0;
                workTargets[p.PlayerKey] = target;
                bool placing = Teams[target] == p.Team.Value || target == FinalCheckpoint;
                p.WorkProgress.Value += Time.fixedDeltaTime * p.Gaze.Value.Work / (placing ? WorkSeconds : SabotageSeconds);
                if (p.WorkProgress.Value < 1) continue;
                if (placing)
                {
                    Completed[target] = true;
                    SoundRpc(ArenaSound.CheckpointComplete, Checkpoints[target].position);
                    Crates[carried] = new ArenaCrate { Active = false, Carrier = ArenaCrate.Nobody };
                    if (target == FinalCheckpoint) { Winner.Value = p.Team.Value; Finished.Value = true; }
                }
                else
                {
                    Completed[target] = false;
                    SoundRpc(ArenaSound.CheckpointSabotage, Checkpoints[target].position);
                    for (int j = 0; j < Crates.Count; j++)
                        if (CrateTeams[j] == Teams[target] && !Crates[j].Active)
                        { Crates[j] = new ArenaCrate { Active = true, Carrier = ArenaCrate.Nobody }; break; }
                    if (Overtime.Value) { Winner.Value = p.Team.Value; Finished.Value = true; }
                }
                p.WorkProgress.Value = 0; p.WorkCycles.Value++; workTargets.Remove(p.PlayerKey);
            }
            if (Finished.Value && !rosterTaken) TakeRosterSnapshot();
        }
        void TakeRosterSnapshot()
        {
            rosterTaken = true;
            var lobby = TeamLobby.Instance;
            ResultNameA.Value = new FixedString64Bytes(lobby ? lobby.Name(TeamId.A) : "Team A");
            ResultNameB.Value = new FixedString64Bytes(lobby ? lobby.Name(TeamId.B) : "Team B");
            var a = new System.Text.StringBuilder(); var b = new System.Text.StringBuilder();
            foreach (var p in NetworkGameManager.Instance.Gaze.Players)
            {
                if (!p || !p.IsSpawned) continue;
                var sb = p.Team.Value == TeamId.A ? a : p.Team.Value == TeamId.B ? b : null;
                if (sb == null) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(p.DisplayName.Value.ToString()).Append('\t').Append(p.Character.Value == CharacterId.Ghost ? "Ghost" : "Devil").Append('\t').Append(p.Bot ? "1" : "0");
            }
            RosterA.Value = Fixed512(a.ToString()); RosterB.Value = Fixed512(b.ToString());
        }
        static FixedString512Bytes Fixed512(string s)
        {
            // Four 16-character names fit easily; clamp defensively instead of throwing on overflow.
            while (System.Text.Encoding.UTF8.GetByteCount(s) > FixedString512Bytes.UTF8MaxLengthInBytes) s = s.Substring(0, s.Length - 1);
            return new FixedString512Bytes(s);
        }
        public struct RosterEntry { public string Name, Character; public bool Bot; }
        public static List<RosterEntry> ParseRoster(string encoded)
        {
            var list = new List<RosterEntry>();
            if (string.IsNullOrEmpty(encoded)) return list;
            foreach (var line in encoded.Split('\n'))
            {
                var f = line.Split('\t');
                if (f.Length == 0 || f[0].Length == 0) continue;
                list.Add(new RosterEntry { Name = f[0], Character = f.Length > 1 ? f[1] : "", Bot = f.Length > 2 && f[2] == "1" });
            }
            return list;
        }
        public static string Fit(string s, int max) => string.IsNullOrEmpty(s) || s.Length <= max ? s : s.Substring(0, max - 1) + "…";
        static bool PlayerPresent(ulong key)
        {
            foreach (var p in NetworkGameManager.Instance.Gaze.Players)
                if (p && p.IsSpawned && p.PlayerKey == key) return true;
            return false;
        }
        public bool FinalUnlocked(TeamId team)
        {
            for (int i = 0; i < Completed.Count; i++) if (Teams[i] == team && !Completed[i]) return false;
            return team != TeamId.None;
        }
        public static TeamId RegulationWinner(int a, int b) => a > b ? TeamId.A : b > a ? TeamId.B : TeamId.None;
        public int CompletedCount(TeamId team)
        {
            int count = 0;
            for (int i = 0; i < Completed.Count; i++) if (Teams[i] == team && Completed[i]) count++;
            return count;
        }
        void MakeVisuals()
        {
            visualMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            for (int i = 0; i < CrateHomes.Length; i++)
            {
                var box = Instantiate(CratePrefab, transform); box.name = "Supply crate " + i;
                foreach (var c in box.GetComponentsInChildren<Collider>()) { c.enabled = false; Destroy(c); }
                foreach (var tint in box.GetComponentsInChildren<TeamTint>()) tint.Team = CrateTeams[i];
                // Normalize imported props to a readable, carryable size.
                var b = new Bounds(box.transform.position, Vector3.zero);
                foreach (var r in box.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                box.transform.localScale *= 0.7f / Mathf.Max(b.size.x, b.size.y, b.size.z, 0.01f);
                boxes.Add(box.transform);
            }
            for (int i = 0; i < Checkpoints.Length; i++)
            {
                var marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                marker.name = "Checkpoint status " + i; marker.transform.SetParent(transform);
                marker.GetComponent<Collider>().enabled = false; Destroy(marker.GetComponent<Collider>());
                marker.GetComponent<Renderer>().sharedMaterial = visualMaterial;
                marker.transform.position = Checkpoints[i].position + Vector3.up * (i == FinalCheckpoint ? 0.52f : 0.12f);
                markers.Add(marker.transform);
            }
            MakeStationHighlights();
        }

        // Transparent glow material (URP Unlit if available, Lit + emission otherwise).
        public static Material MakeGlowMaterial()
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Universal Render Pipeline/Lit");
            var m = new Material(shader) { renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent };
            m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0); m.SetFloat("_Cull", 0);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.EnableKeyword("_EMISSION");
            return m;
        }

        void MakeStationHighlights()
        {
            glowMaterial = MakeGlowMaterial();
            for (int i = 0; i < Checkpoints.Length; i++)
            {
                var cp = Checkpoints[i];
                // Size the glow to the authored platform (fallback 2.4m)
                float size = 0;
                foreach (var r in cp.GetComponentsInChildren<Renderer>())
                    size = Mathf.Max(size, Mathf.Min(r.bounds.size.x, r.bounds.size.z));
                if (size < 0.5f || size > 12f) size = 2.4f;
                stationSizes.Add(size);

                var pad = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pad.name = "Station glow pad " + i; pad.transform.SetParent(transform);
                Destroy(pad.GetComponent<Collider>());
                pad.transform.position = cp.position + Vector3.up * (i == FinalCheckpoint ? 0.48f : 0.06f);
                pad.transform.localScale = new Vector3(size * 1.05f, 0.02f, size * 1.05f);
                var padR = pad.GetComponent<Renderer>();
                padR.sharedMaterial = glowMaterial; padR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; padR.receiveShadows = false;
                stationPads.Add(padR);

                var beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                beam.name = "Station light beam " + i; beam.transform.SetParent(transform);
                Destroy(beam.GetComponent<Collider>());
                var beamR = beam.GetComponent<Renderer>();
                beamR.sharedMaterial = glowMaterial; beamR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; beamR.receiveShadows = false;
                stationBeams.Add(beamR);

                var lightGo = new GameObject("Station light " + i);
                lightGo.transform.SetParent(transform);
                lightGo.transform.position = cp.position + Vector3.up * 1.6f;
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Point; light.shadows = LightShadows.None;
                light.range = size * 2.6f;
                stationLights.Add(light);
            }
        }

        void UpdateStationHighlights()
        {
            if (stationPads.Count != Checkpoints.Length || Completed.Count != Checkpoints.Length) return;
            var session = NetworkGameManager.Instance;
            var local = session && session.Network.LocalClient?.PlayerObject
                ? session.Network.LocalClient.PlayerObject.GetComponent<NetworkPlayer>() : null;
            bool hasTeam = local && local.Team.Value != TeamId.None;
            bool carrying = local && Carrying(local) >= 0;
            var block = new MaterialPropertyBlock();
            float t = Time.time;

            for (int i = 0; i < stationPads.Count; i++)
            {
                bool final = i == FinalCheckpoint;
                Color color = final ? new Color(1f, 0.78f, 0.18f) : TeamLobby.Instance.Color(Teams[i]);

                // 1 = "go here": own-team station still needing a crate, or the unlocked crown
                // 0.5 = visible but not your job right now; 0.25 = done / locked
                float level;
                if (final) level = hasTeam && FinalUnlocked(local.Team.Value) ? 1f : 0.25f;
                else if (!hasTeam) level = Completed[i] ? 0.4f : 0.7f;
                else if (Teams[i] == local.Team.Value) level = Completed[i] ? 0.35f : 1f;
                else level = Completed[i] ? 0.6f : 0.3f; // completed enemy stations can be sabotaged

                float pulse = 0.5f + 0.5f * Mathf.Sin(t * (level >= 1f ? 4f : 2f) + i);
                bool strong = level >= 1f;
                float boost = strong && carrying ? 1.35f : 1f;

                // Glowing floor pad
                block.Clear();
                Color padCol = Color.Lerp(color, Color.white, 0.2f);
                padCol.a = Mathf.Clamp01((0.25f + 0.35f * level + (strong ? 0.15f * pulse : 0f)) * boost);
                block.SetColor("_BaseColor", padCol);
                block.SetColor("_EmissionColor", color * (1.5f * level));
                stationPads[i].SetPropertyBlock(block);

                // Low-profile hovering halo disc above the pad (replaces the tall vertical beam)
                float size = stationSizes[i];
                float haloRadius = size * (strong ? 0.92f + 0.08f * pulse : 0.72f);
                var beam = stationBeams[i];
                beam.gameObject.SetActive(level > 0.3f && TeamLobby.GameplayAllowed);
                beam.transform.localScale = new Vector3(haloRadius, 0.04f, haloRadius);
                float baseY = final ? 0.50f : 0.08f;
                beam.transform.position = Checkpoints[i].position + Vector3.up * (baseY + (strong ? 0.18f + 0.08f * pulse : 0.10f));
                block.Clear();
                Color beamCol = Color.Lerp(color, Color.white, 0.35f);
                beamCol.a = (strong ? 0.26f + 0.14f * pulse : 0.12f) * boost;
                block.SetColor("_BaseColor", beamCol);
                block.SetColor("_EmissionColor", color * (level * 1.4f));
                beam.SetPropertyBlock(block);

                // Real light so the platform and its surroundings are lit up
                var light = stationLights[i];
                light.color = color;
                light.intensity = (strong ? 3.5f + 1.5f * pulse : 1.2f * level) * boost;
                light.enabled = level > 0.3f;
            }
        }
        void Update()
        {
            if (!IsSpawned || Crates.Count != boxes.Count) return;
            var block = new MaterialPropertyBlock();
            for (int i = 0; i < boxes.Count; i++)
            {
                var state = Crates[i]; var box = boxes[i];
                box.gameObject.SetActive(state.Active && TeamLobby.GameplayAllowed);
                Vector3 position = CrateHomes[i]; Quaternion rotation = Quaternion.Euler(0, Time.time * 25, 0);
                if (state.Carrier != ArenaCrate.Nobody)
                {
                    foreach (var p in NetworkGameManager.Instance.Gaze.Players)
                        if (p && p.PlayerKey == state.Carrier)
                        { position = p.transform.position + p.transform.forward * 0.95f + Vector3.down * 0.15f; rotation = p.transform.rotation; break; }
                }
                else position += Vector3.up * (Mathf.Sin(Time.time * 2 + i) * 0.06f);
                box.SetPositionAndRotation(position, rotation);
            }
            for (int i = 0; i < markers.Count; i++)
            {
                Color color = i == FinalCheckpoint ? new Color(1,0.75f,0.15f) : TeamLobby.Instance.Color(Teams[i]);
                block.SetColor("_BaseColor", Completed[i] ? Color.Lerp(color, Color.white, 0.5f) : color * 0.55f);
                markers[i].GetComponent<Renderer>().SetPropertyBlock(block);
                float pulse = Completed[i] ? 1 : 0.94f + Mathf.Sin(Time.time * 3 + i) * 0.06f;
                markers[i].localScale = new Vector3(pulse, Completed[i] ? 0.24f : 0.035f, pulse);
            }
            UpdateStationHighlights();
        }
        void DrawTeamResult(Rect r, TeamId team, string name, List<RosterEntry> roster, TeamId winner)
        {
            bool lost = winner != TeamId.None && winner != team;
            Color c = TeamLobby.Instance.Color(team);
            GameUI.Card(r, lost ? new Color(0.03f, 0.04f, 0.07f, 0.9f) : GameUI.PanelLight);
            GameUI.Fill(new Rect(r.x, r.y, 6, r.height), lost ? Color.Lerp(c, Color.gray, 0.6f) : c, false);
            GUI.color = lost ? new Color(1, 1, 1, 0.55f) : Color.white;
            GUI.Label(new Rect(r.x + 18, r.y + 10, r.width - 110, 24), Fit(name.ToUpperInvariant(), 16), GameUI.Heading);
            GUI.Label(new Rect(r.xMax - 96, r.y + 12, 84, 22), $"{Score(team)} BUILT", GameUI.BoldLabel);
            if (winner == team) GUI.Label(new Rect(r.x + 18, r.y + 34, r.width - 30, 18), "★ WINNERS", GameUI.Small);
            float ly = r.y + 58;
            if (roster.Count == 0) GUI.Label(new Rect(r.x + 18, ly, r.width - 30, 20), "(nobody)", GameUI.Small);
            foreach (var e in roster)
            {
                GUI.Label(new Rect(r.x + 18, ly, r.width - 30, 22), $"{e.Name}  ·  {e.Character}{(e.Bot ? "  ·  BOT" : "")}", GameUI.BoldLabel);
                ly += 24;
            }
            GUI.color = Color.white;
        }
        public string Score(TeamId team)
        {
            int done = 0, total = 0;
            for (int i = 0; i < Completed.Count; i++) if (Teams[i] == team) { total++; if (Completed[i]) done++; }
            return $"{done}/{total}";
        }
        void OnGUI()
        {
            if (!IsSpawned || !TeamLobby.Instance.Playing.Value) return;
            using (GameUI.Begin())
            {
                if (!Finished.Value)
                {
                    float w = 620, h = 60;
                    float x = GameUI.Width * 0.5f - w * 0.5f;
                    int remaining = Mathf.Max(0, Mathf.CeilToInt((float)(EndsAt.Value - NetworkManager.ServerTime.Time)));
                    bool isUrgent = remaining < 60 || Overtime.Value;

                    // Modern cartoon floating scoreboard
                    GameUI.Card(new Rect(x, 16, w, h));
                    GameUI.Fill(new Rect(x, 16, w, 3), isUrgent ? GameUI.Coral : GameUI.Mint, false);

                    // Team A capsule
                    Color colA = TeamLobby.Instance.Color(TeamId.A);
                    GameUI.Card(new Rect(x + 10, 22, 160, 48), Color.Lerp(colA, GameUI.Ink, 0.4f));
                    GameUI.Fill(new Rect(x + 10, 22, 6, 48), colA, false);
                    GUI.Label(new Rect(x + 22, 26, 144, 22), Fit(TeamLobby.Instance.Name(TeamId.A).ToUpperInvariant(), 14), GameUI.BoldLabel);
                    GUI.Label(new Rect(x + 22, 46, 140, 20), $"{Score(TeamId.A)} BUILT", GameUI.Small);

                    // Team B capsule
                    Color colB = TeamLobby.Instance.Color(TeamId.B);
                    GameUI.Card(new Rect(x + w - 170, 22, 160, 48), Color.Lerp(colB, GameUI.Ink, 0.4f));
                    GameUI.Fill(new Rect(x + w - 170, 22, 6, 48), colB, false);
                    GUI.Label(new Rect(x + w - 158, 26, 144, 22), Fit(TeamLobby.Instance.Name(TeamId.B).ToUpperInvariant(), 14), GameUI.BoldLabel);
                    GUI.Label(new Rect(x + w - 158, 46, 140, 20), $"{Score(TeamId.B)} BUILT", GameUI.Small);

                    // Center Round Timer & Subtitle
                    Color timeColor = isUrgent ? (Mathf.Sin(Time.time * 8f) > 0 ? GameUI.Coral : GameUI.Gold) : GameUI.Cream;
                    GUI.color = timeColor;
                    GUI.Label(new Rect(x + 180, 18, 260, 36), $"{remaining / 60:00}:{remaining % 60:00}", GameUI.Display);
                    GUI.color = Color.white;

                    string modeTitle = Overtime.Value ? "★ SUDDEN-DEATH OVERTIME ★" : "RACE TO THE CROWN";
                    GUI.Label(new Rect(x + 180, 52, 260, 20), modeTitle, GameUI.Center);
                }

                if (Finished.Value)
                {
                    // Dark celebration vignette
                    GameUI.Fill(new Rect(0, 0, GameUI.Width, GameUI.Height), new Color(0.015f, 0.035f, 0.065f, 0.85f), false);
                    float w = 680, h = 470;
                    float x = GameUI.Width * 0.5f - w * 0.5f, y = GameUI.Height * 0.5f - h * 0.5f;
                    var lobby = TeamLobby.Instance;
                    TeamId win = Winner.Value;
                    string nameA = ResultNameA.Value.Length > 0 ? ResultNameA.Value.ToString() : lobby.Name(TeamId.A);
                    string nameB = ResultNameB.Value.Length > 0 ? ResultNameB.Value.ToString() : lobby.Name(TeamId.B);
                    Color winColor = win == TeamId.None ? GameUI.Mint : lobby.Color(win);

                    GameUI.Card(new Rect(x, y, w, h));
                    GameUI.Fill(new Rect(x, y, w, 4), win == TeamId.None ? GameUI.Mint : winColor, false);

                    // Draw Logo on top of result card
                    GameUI.DrawLogo(new Rect(x + w * 0.5f - 130, y + 12, 260, 58));

                    GUI.Label(new Rect(x + 20, y + 72, w - 40, 24), Overtime.Value ? "DECIDED IN OVERTIME" : "ROUND COMPLETE", GameUI.Overline);
                    string winText = win == TeamId.None ? "IT'S A DRAW!" : $"{(win == TeamId.A ? nameA : nameB).ToUpperInvariant()} WINS!";
                    GUI.color = win == TeamId.None ? Color.white : Color.Lerp(winColor, Color.white, 0.35f);
                    GUI.Label(new Rect(x + 20, y + 94, w - 40, 56), winText, GameUI.Display);
                    GUI.color = Color.white;

                    // Winning crew, by name
                    var rosterA = ParseRoster(RosterA.Value.ToString());
                    var rosterB = ParseRoster(RosterB.Value.ToString());
                    string crew = win == TeamId.None ? "Both sides equally mischievous!" :
                        string.Join("   •   ", (win == TeamId.A ? rosterA : rosterB).ConvertAll(e => e.Bot ? $"{e.Name} (bot)" : e.Name));
                    GUI.Label(new Rect(x + 30, y + 150, w - 60, 26), crew, GameUI.Heading);

                    // Side-by-side team summary
                    float colW = (w - 60) * 0.5f, colY = y + 190, colH = 150;
                    DrawTeamResult(new Rect(x + 20, colY, colW, colH), TeamId.A, nameA, rosterA, win);
                    DrawTeamResult(new Rect(x + 40 + colW, colY, colW, colH), TeamId.B, nameB, rosterB, win);

                    float btnY = y + h - 72;
                    bool solo = NetworkManager.IsServer && NetworkGameManager.Instance && NetworkGameManager.Instance.SoloMode;
                    if (solo)
                    {
                        if (GameUI.Button(new Rect(x + 30, btnY, 200, 48), "PLAY AGAIN", GameUI.Mint))
                            TeamLobby.Instance.RestartMatch();
                        if (GameUI.Button(new Rect(x + 240, btnY, 200, 48), "BACK TO LOBBY", GameUI.Gold))
                            TeamLobby.Instance.ReturnToLobby();
                        if (GameUI.Button(new Rect(x + 450, btnY, 200, 48), "QUIT", GameUI.Cream))
                            NetworkGameManager.Instance.Stop();
                    }
                    else
                    {
                        if (NetworkManager.IsServer && GameUI.Button(new Rect(x + 60, btnY, 260, 48), "BACK TO LOBBY", GameUI.Gold))
                            TeamLobby.Instance.ReturnToLobby();
                        if (GameUI.Button(new Rect(NetworkManager.IsServer ? x + 360 : x + 210, btnY, 260, 48), "LEAVE MATCH", GameUI.Cream))
                            NetworkGameManager.Instance.Stop();
                    }
                }
            }
        }
    }
}
