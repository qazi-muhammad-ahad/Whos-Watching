using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;

namespace WhosWatching
{
    public sealed partial class ArenaGameplay
    {
        public CrateSpawnLayout Supply = new();
        public bool RandomSupply => TeamLobby.Instance && TeamLobby.Instance.Mode.Value != MatchMode.Arena;
        [Min(1)] public int ColorRushPoints = 1;
        [Min(1)] public int CommonSupply = 12;
        public int[] CommonValues = { 1, 3, 5 };
        public NetworkVariable<int> RoundSupply = new();
        public bool FiniteSupply => TeamLobby.Instance && TeamLobby.Instance.FiniteSupply;
        // In Crate Wars each issued item keeps its slot, including retired and submitted items.
        public int Unissued => Mathf.Max(0, RoundSupply.Value - Crates.Count);
        public int LiveSupply
        {
            get
            {
                int count = 0;
                foreach (var item in Crates) if (item.Active) count++;
                return count;
            }
        }
        public int CommonValue(int index) => CommonValues == null || CommonValues.Length == 0
            ? 1 : Mathf.Max(1, CommonValues[index % CommonValues.Length]);
        readonly Dictionary<ulong, Vector3> safeGround = new();
        readonly List<Vector3> occupied = new();
        readonly System.Random supplyRandom = new();
        double nextSupplyAttempt;

        void CollectOccupied()
        {
            occupied.Clear();
            foreach (var crate in Crates)
                if (crate.Available) occupied.Add(crate.Position);
            foreach (var p in NetworkGameManager.Instance.Gaze.Players)
                if (p && p.IsSpawned) occupied.Add(p.transform.position - Vector3.up);
        }

        bool SelectLocation(out Vector3 location) =>
            Supply.TrySelect(SpawnA.position, SpawnB.position, Checkpoints, occupied, supplyRandom, out location);

        void RestoreSupply(int slot)
        {
            var crate = Crates[slot];
            ulong key = crate.Carrier;
            if (!crate.Held) return;
            workTargets.Remove(key);
            if (!RandomSupply) crate.TryDrop(key, CrateHomes[slot]);
            else
            {
                CollectOccupied();
                Vector3 location = default;
                bool valid = safeGround.TryGetValue(key, out var last) &&
                    Supply.TryFloor(last, SpawnA.position, SpawnB.position, Checkpoints, out location, true);
                if (valid)
                    foreach (var other in Crates)
                        if (other.Available && Vector3.Distance(other.Position, location) < Supply.Separation)
                        { valid = false; break; }
                if (!valid) valid = SelectLocation(out location);
                crate.TryDrop(key, location, NetworkManager.ServerTime.Time + Supply.DroppedSeconds);
                // No supported ground exists. Never publish an unsafe drop or invent a replacement ID.
                if (!valid) crate.TryExpire();
            }
            safeGround.Remove(key);
            Crates[slot] = crate;
        }

        void RememberGround(NetworkPlayer player)
        {
            if (!player.Grounded) return;
            Vector3 feet = player.transform.position - Vector3.up;
            if (Supply.TryFloor(feet, SpawnA.position, SpawnB.position, Checkpoints, out var point, true))
                safeGround[player.PlayerKey] = point;
        }

        void TickSupply(double now)
        {
            for (int i = 0; i < Crates.Count; i++)
            {
                var crate = Crates[i];
                if (crate.Due(now) && crate.TryExpire()) Crates[i] = crate;
            }
            if (now < nextSupplyAttempt) return;
            nextSupplyAttempt = now + Supply.RetrySeconds;
            int active = 0, blue = 0, red = 0;
            foreach (var crate in Crates)
            {
                if (!crate.Active) continue;
                active++;
                if (crate.Team == TeamId.A) blue++;
                if (crate.Team == TeamId.B) red++;
            }
            if (active >= Supply.ActiveLimit) return;
            CollectOccupied();
            while (active < Supply.ActiveLimit)
            {
                if (FiniteSupply ? Unissued == 0 : Mathf.Min(blue,red) >= Supply.PerTeamLimit) break;
                if (!SelectLocation(out var point)) break;
                var team = FiniteSupply ? TeamId.None : blue <= red ? TeamId.A : TeamId.B;
                int value = FiniteSupply ? CommonValue(Crates.Count) : Mathf.Max(1, ColorRushPoints);
                var item = ArenaCrate.Spawn(checked(++lastIdentity), team, point, value, now + Supply.WorldSeconds);
                int slot = FiniteSupply ? Crates.Count : 0;
                while (slot < Crates.Count && Crates[slot].Active) slot++;
                if (slot == Crates.Count) Crates.Add(item);
                else Crates[slot] = item;
                occupied.Add(point);
                active++;
                if (team == TeamId.A) blue++; else if (team == TeamId.B) red++;
            }
        }
    }
}
