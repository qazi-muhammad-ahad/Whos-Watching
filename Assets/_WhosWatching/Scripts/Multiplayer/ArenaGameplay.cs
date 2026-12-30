using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace WhosWatching
{
    // Scene-authored locations, server-owned state. Visual replicas never run gameplay physics.
    public sealed partial class ArenaGameplay : NetworkBehaviour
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
        ulong lastIdentity;
        [Min(1)] public int ArenaCratePoints = 1;
        ArenaCrate CreateSupply(int slot) =>
            ArenaCrate.Spawn(checked(++lastIdentity), CrateTeams[slot], CrateHomes[slot], ArenaCratePoints);
        readonly Dictionary<ulong, int> workTargets = new();
        readonly List<Transform> boxes = new(), markers = new();
        Material visualMaterial, glowMaterial;
        // Station highlighting: glowing floor pad + light beam + point light per checkpoint
        readonly List<Renderer> stationPads = new(), stationBeams = new();
        readonly List<Light> stationLights = new();
        readonly List<float> stationSizes = new();
        public const float Reach = 2.8f;
        public GameObject FloorTile, BridgeTile, CoverPanel, FactoryPress, FactoryTower;
        ArenaLayout original, terrain;
        internal Transform LayoutRoot => terrain?.Root;
        internal bool IsCover(Collider collider) => terrain != null && terrain.Obstacles.Contains(collider);
        internal int LayoutRevision { get; private set; }
        public ArenaMapId CurrentMap { get; private set; }
        void Awake() { Instance = this; Completed = new(); Crates = new(); }
        internal void ApplyLayout(ArenaMapId id)
        {
            if (CurrentMap == id) return;
            original ??= new ArenaLayout(this);
            BotNav.Release();
            terrain?.Remove();
            terrain = id == ArenaMapId.Arena ? original : new ArenaLayout(id, this);
            LayoutRevision++;
            CurrentMap = id;
            SpawnA = terrain.A;
            SpawnB = terrain.B;
            Checkpoints = terrain.Zones;
            Supply.Points = terrain.Points;
            Supply.PlayArea = terrain.Bounds;
            DeathHeight = terrain.Fall;
            for (int i = 0; i < markers.Count; i++)
            {
                var point = Checkpoints[i].position;
                markers[i].position = point + Vector3.up * (i == FinalCheckpoint ? .52f : .12f);
                stationPads[i].transform.position = point + Vector3.up * (i == FinalCheckpoint ? .48f : .06f);
                stationLights[i].transform.position = point + Vector3.up * 1.6f;
            }
            Physics.SyncTransforms();
        }
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }
        public override void OnNetworkSpawn()
        {
            if (TeamLobby.Instance) ApplyLayout(TeamLobby.Instance.Map.Value);
            if (IsServer) SpawnEveryone();
            MakeVisuals();
        }
        public override void OnNetworkDespawn()
        {
            ApplyLayout(ArenaMapId.Arena);
            foreach (var t in boxes) if (t) Destroy(t.gameObject);
            foreach (var t in markers) if (t) Destroy(t.gameObject);
            foreach (var r in stationPads) if (r) Destroy(r.gameObject);
            foreach (var r in stationBeams) if (r) Destroy(r.gameObject);
            foreach (var l in stationLights) if (l) Destroy(l.gameObject);
            boxes.Clear(); boxTeams.Clear(); markers.Clear();
            stationPads.Clear(); stationBeams.Clear(); stationLights.Clear(); stationSizes.Clear();
            if (visualMaterial) Destroy(visualMaterial);
            if (glowMaterial) Destroy(glowMaterial);
        }
        public void ResetRound()
        {
            if (!IsServer) return;
            Completed.Clear(); Crates.Clear(); workTargets.Clear();
            safeGround.Clear();
            RoundSupply.Value = FiniteSupply ? Mathf.Clamp(CommonSupply, 1, ushort.MaxValue) : 0;
            ResetScoring();
            ResetSnatches();
            nextSupplyAttempt = 0;
            Finished.Value = false; Overtime.Value = false; Winner.Value = TeamId.None;
            RosterA.Value = default; RosterB.Value = default; ResultNameA.Value = default; ResultNameB.Value = default;
            rosterTaken = false;
            EndsAt.Value = NetworkManager.ServerTime.Time + RoundSeconds;
            for (int i = 0; i < Checkpoints.Length; i++)
                Completed.Add(false);
            if (!RandomSupply)
                for (int i = 0; i < CrateHomes.Length; i++) Crates.Add(CreateSupply(i));
            foreach (var p in NetworkGameManager.Instance.Gaze.Players) { p.WorkProgress.Value = 0; p.Working.Value = false; }
        }
        public int Carrying(NetworkPlayer p)
        {
            for (int i = 0; i < Crates.Count; i++)
                if (Crates[i].Held && Crates[i].Carrier == p.PlayerKey) return i;
            return -1;
        }
        public void Release(NetworkPlayer p)
        {
            if (!IsServer) return;
            int i = Carrying(p);
            if (i >= 0) {
                RestoreSupply(i);
                SoundRpc(ArenaSound.CrateReturn, p.transform.position);
            }
            workTargets.Remove(p.PlayerKey); p.WorkProgress.Value = 0; p.Working.Value = false;
        }
        public static Vector3 TeamSpawnOffset(int slot, Vector3 right, Vector3 forward) => slot switch
        {
            0 => -right * 0.7f,
            1 => right * 0.7f,
            _ => forward * 1.4f
        };
        public Vector3 SpawnPosition(NetworkPlayer p)
        {
            var anchor = p.Team.Value == TeamId.B ? SpawnB : SpawnA;
            int slot = 0;
            foreach (var other in NetworkGameManager.Instance.Gaze.Players)
                if (other.Team.Value == p.Team.Value && other.PlayerKey < p.PlayerKey) slot++;
            return anchor.position + TeamSpawnOffset(slot, anchor.right, anchor.forward);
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
            if (!IsServer || !IsSpawned || !p || !p.IsSpawned || Finished.Value ||
                !p.FreshInput || Carrying(p) >= 0 || p.transform.position.y < DeathHeight) return;
            int best = -1; float distance = float.MaxValue;
            for (int i = 0; i < Crates.Count; i++)
            {
                var crate = Crates[i];
                if (!crate.Available || crate.Due(NetworkManager.ServerTime.Time) ||
                    (crate.Team != TeamId.None && crate.Team != p.Team.Value) ||
                    !CanReach(p, crate.Position + Vector3.up * 0.35f)) continue;
                float d = (crate.Position - p.transform.position).sqrMagnitude;
                if (d < distance) { best = i; distance = d; }
            }
            if (best >= 0) {
                var crate = Crates[best];
                if (!crate.TryClaim(p.PlayerKey, p.Team.Value)) return;
                Crates[best] = crate;
                if (RandomSupply) RememberGround(p);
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
                if (RandomSupply)
                {
                    Winner.Value = RegulationWinner(PointsA.Value, PointsB.Value);
                    Finished.Value = true;
                }
                else if (Overtime.Value) { Winner.Value = TeamId.None; Finished.Value = true; }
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
                    RestoreSupply(i);
            if (RandomSupply && TeamLobby.Instance.Playing.Value && !Finished.Value)
            {
                double now = NetworkManager.ServerTime.Time;
                if (now >= ZoneEnds.Value || (ActiveZone.Value >= 0 && !ValidZone(ActiveZone.Value))) RotateZone(now);
                TickSupply(now);
            }
            foreach (var p in NetworkGameManager.Instance.Gaze.Players)
            {
                if (Finished.Value) break;
                if (!p || !p.IsSpawned) continue;
                if (p.transform.position.y < DeathHeight) { Respawn(p); continue; }
                int target = -1, carried = Carrying(p);
                if (RandomSupply)
                {
                    if (carried >= 0) RememberGround(p);
                    WorkSubmission(p, carried);
                    continue;
                }
                if (p.FreshInput && p.HeldWork)
                    for (int i = 0; i < Completed.Count; i++)
                    {
                        bool own = Teams[i] == p.Team.Value || i == FinalCheckpoint;
                        if (i == FinalCheckpoint && !FinalUnlocked(p.Team.Value)) continue;
                        if ((own ? !Completed[i] && carried >= 0 : Completed[i]) && CanReach(p, Checkpoints[i].position + Vector3.up * 0.6f, Checkpoints[i]))
                        { target = i; break; }
                    }
                p.Working.Value = target >= 0;
                bool placing = target >= 0 && (Teams[target] == p.Team.Value || target == FinalCheckpoint);
                if (carried >= 0)
                {
                    var crate = Crates[carried];
                    if (placing ? crate.TryLock(p.PlayerKey) : crate.TryCancel(p.PlayerKey))
                        Crates[carried] = crate;
                }
                if (target < 0) { p.WorkProgress.Value = 0; workTargets.Remove(p.PlayerKey); continue; }
                if (!workTargets.TryGetValue(p.PlayerKey, out int previous) || previous != target) p.WorkProgress.Value = 0;
                workTargets[p.PlayerKey] = target;
                p.WorkProgress.Value += Time.fixedDeltaTime * p.Gaze.Value.Work / (placing ? WorkSeconds : SabotageSeconds);
                if (p.WorkProgress.Value < 1) continue;
                if (placing)
                {
                    var crate = Crates[carried];
                    if (!crate.TrySubmit(p.PlayerKey)) continue;
                    Crates[carried] = crate;
                    Completed[target] = true;
                    SoundRpc(ArenaSound.CheckpointComplete, Checkpoints[target].position);
                    if (target == FinalCheckpoint) { Winner.Value = p.Team.Value; Finished.Value = true; }
                }
                else
                {
                    Completed[target] = false;
                    SoundRpc(ArenaSound.CheckpointSabotage, Checkpoints[target].position);
                    for (int j = 0; j < Crates.Count; j++)
                        if (Crates[j].Team == Teams[target] && Crates[j].State == CrateState.Submitted)
                        { Crates[j] = CreateSupply(j); break; }
                    if (Overtime.Value) { Winner.Value = p.Team.Value; Finished.Value = true; }
                }
                p.WorkProgress.Value = 0; p.WorkCycles.Value++; workTargets.Remove(p.PlayerKey);
            }
            if (RandomSupply && TeamLobby.Instance.Playing.Value && !Finished.Value)
                TickSnatches(NetworkManager.ServerTime.Time);
            if (FiniteSupply && TeamLobby.Instance.Playing.Value && !Finished.Value && Unissued == 0 && LiveSupply == 0)
            {
                Winner.Value = RegulationWinner(PointsA.Value, PointsB.Value);
                Finished.Value = true;
            }
            if (Finished.Value && !rosterTaken)
            {
                foreach (var p in NetworkGameManager.Instance.Gaze.Players)
                    if (p && p.IsSpawned) Release(p);
                ResetSnatches();
                TakeRosterSnapshot();
            }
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
        readonly List<TeamId> boxTeams = new();
        void SyncBoxes()
        {
            while (boxes.Count > Crates.Count)
            {
                int last = boxes.Count - 1;
                Destroy(boxes[last].gameObject);
                boxes.RemoveAt(last);
                boxTeams.RemoveAt(last);
            }
            for (int i = boxes.Count; i < Crates.Count; i++)
            {
                var box = Instantiate(CratePrefab, transform); box.name = "Supply crate " + i;
                foreach (var c in box.GetComponentsInChildren<Collider>()) { c.enabled = false; Destroy(c); }
                boxTeams.Add((TeamId)255);
                // Normalize imported props to a readable, carryable size.
                var b = new Bounds(box.transform.position, Vector3.zero);
                foreach (var r in box.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                box.transform.localScale *= 0.7f / Mathf.Max(b.size.x, b.size.y, b.size.z, 0.01f);
                boxes.Add(box.transform);
            }
        }
        void MakeVisuals()
        {
            visualMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            SyncBoxes();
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
                bool visible = !RandomSupply || ActiveZone.Value == i;
                stationPads[i].enabled = stationBeams[i].enabled = visible;
                if (!visible) { stationLights[i].enabled = false; continue; }
                bool final = RandomSupply || i == FinalCheckpoint;
                Color color = final ? new Color(1f, 0.78f, 0.18f) : TeamLobby.Instance.Color(Teams[i]);

                // 1 = "go here": own-team station still needing a crate, or the unlocked crown
                // 0.5 = visible but not your job right now; 0.25 = done / locked
                float level;
                if (RandomSupply) level = 1;
                else if (final) level = hasTeam && FinalUnlocked(local.Team.Value) ? 1f : 0.25f;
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
            if (!IsSpawned) return;
            if (Crates.Count != boxes.Count) SyncBoxes();
            var block = new MaterialPropertyBlock();
            for (int i = 0; i < boxes.Count; i++)
            {
                var state = Crates[i]; var box = boxes[i];
                if (boxTeams[i] != state.Team)
                {
                    boxTeams[i] = state.Team;
                    foreach (var tint in box.GetComponentsInChildren<TeamTint>(true))
                    { tint.Team = state.Team; tint.Apply(); }
                }
                box.gameObject.SetActive(state.Active && TeamLobby.GameplayAllowed);
                Vector3 position = state.Position; Quaternion rotation = Quaternion.Euler(0, Time.time * 25, 0);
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
                markers[i].gameObject.SetActive(!RandomSupply || ActiveZone.Value == i);
                Color color = RandomSupply || i == FinalCheckpoint ? new Color(1,0.75f,0.15f) : TeamLobby.Instance.Color(Teams[i]);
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
            GUI.color = lost ? new Color(1, 1, 1, 0.85f) : Color.white;
            GUI.Label(new Rect(r.x + 18, r.y + 8, r.width - 36, 22), Fit(name.ToUpperInvariant(), 16), GameUI.BoldLabel);
            string delivered = RandomSupply ? MatchHud.Deliveries(team == TeamId.A ? DeliveriesA.Value : DeliveriesB.Value) : "";
            GUI.Label(new Rect(r.x + 18, r.y + 30, r.width - 32, 22),
                $"{Score(team)} {ScoreUnit}    {delivered}", GameUI.BoldLabel);
            if (winner == team) GUI.Label(new Rect(r.xMax - 78, r.y + 8, 70, 22), "WINNER", GameUI.Overline);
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
            if (RandomSupply) return (team == TeamId.A ? PointsA.Value : PointsB.Value).ToString();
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
                    int remaining = MatchHud.Seconds(EndsAt.Value, NetworkManager.ServerTime.Time);
                    bool isUrgent = remaining < 60 || Overtime.Value;

                    // Modern cartoon floating scoreboard
                    GameUI.Card(new Rect(x, 16, w, h));
                    GameUI.Fill(new Rect(x, 16, w, 3), isUrgent ? GameUI.Coral : GameUI.Mint, false);

                    // Team A capsule
                    Color colA = TeamLobby.Instance.Color(TeamId.A);
                    GameUI.Card(new Rect(x + 10, 22, 160, 48), Color.Lerp(colA, GameUI.Ink, 0.4f));
                    GameUI.Fill(new Rect(x + 10, 22, 6, 48), colA, false);
                    GUI.Label(new Rect(x + 22, 26, 144, 22), Fit(TeamLobby.Instance.Name(TeamId.A).ToUpperInvariant(), 14), GameUI.BoldLabel);
                    GUI.Label(new Rect(x + 22, 46, 140, 20), $"{Score(TeamId.A)} {ScoreUnit}", GameUI.BoldLabel);

                    // Team B capsule
                    Color colB = TeamLobby.Instance.Color(TeamId.B);
                    GameUI.Card(new Rect(x + w - 170, 22, 160, 48), Color.Lerp(colB, GameUI.Ink, 0.4f));
                    GameUI.Fill(new Rect(x + w - 170, 22, 6, 48), colB, false);
                    GUI.Label(new Rect(x + w - 158, 26, 144, 22), Fit(TeamLobby.Instance.Name(TeamId.B).ToUpperInvariant(), 14), GameUI.BoldLabel);
                    GUI.Label(new Rect(x + w - 158, 46, 140, 20), $"{Score(TeamId.B)} {ScoreUnit}", GameUI.BoldLabel);

                    // Center Round Timer & Subtitle
                    Color timeColor = isUrgent ? (Mathf.Sin(Time.time * 8f) > 0 ? GameUI.Coral : GameUI.Gold) : GameUI.Cream;
                    GUI.color = timeColor;
                    GUI.Label(new Rect(x + 180, 18, 260, 36), MatchHud.Clock(remaining), GameUI.Display);
                    GUI.color = Color.white;

                    string subtitle = RandomSupply ? ZoneLabel : Overtime.Value ? "SUDDEN-DEATH OVERTIME" : "RACE TO THE CROWN";
                    GUI.Label(new Rect(x + 180, 52, 260, 20), subtitle, GameUI.Center);
                    if (RandomSupply)
                    {
                        string identity = TeamLobby.Instance.ModeTitle;
                        if (FiniteSupply)
                        {
                            int left = LiveSupply + Unissued;
                            identity += left == 1 ? "    /    1 CRATE LEFT" : $"    /    {left} CRATES LEFT";
                        }
                        GameUI.Card(new Rect(x + 150, 80, 320, 24), GameUI.Ink);
                        GUI.Label(new Rect(x + 150, 80, 320, 24), identity, GameUI.Center);
                    }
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
                    string setup = $"{lobby.ModeTitle}    /    {ArenaLayout.Title(CurrentMap)}    /    {lobby.TeamSize.Value}v{lobby.TeamSize.Value}";
                    GUI.Label(new Rect(x + 30, y + 150, w - 60, 26), setup, GameUI.Center);

                    // Side-by-side team summary
                    float colW = (w - 60) * 0.5f, colY = y + 190, colH = 150;
                    DrawTeamResult(new Rect(x + 20, colY, colW, colH), TeamId.A, nameA, rosterA, win);
                    DrawTeamResult(new Rect(x + 40 + colW, colY, colW, colH), TeamId.B, nameB, rosterB, win);

                    float btnY = y + h - 72;
                    if (NetworkManager.IsServer)
                    {
                        if (lobby.CanRematch)
                        {
                            if (GameUI.Button(new Rect(x + 30, btnY, 200, 48), "PLAY AGAIN", GameUI.Mint))
                                lobby.RestartMatch();
                        }
                        else GUI.Label(new Rect(x + 30, btnY, 200, 48), "Refill teams in lobby", GameUI.Center);
                        if (GameUI.Button(new Rect(x + 240, btnY, 200, 48), "BACK TO LOBBY", GameUI.Gold))
                            TeamLobby.Instance.ReturnToLobby();
                        if (GameUI.Button(new Rect(x + 450, btnY, 200, 48), "END SESSION", GameUI.Cream))
                            NetworkGameManager.Instance.Stop();
                    }
                    else
                    {
                        GUI.Label(new Rect(x + 30, btnY - 32, w - 60, 24), "Waiting for the host to restart or return to the lobby", GameUI.Center);
                        if (GameUI.Button(new Rect(x + 210, btnY, 260, 48), "LEAVE MATCH", GameUI.Cream))
                            NetworkGameManager.Instance.Stop();
                    }
                }
            }
        }
    }
}
