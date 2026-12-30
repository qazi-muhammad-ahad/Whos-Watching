using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace WhosWatching
{
    public sealed partial class ArenaGameplay
    {
        [Min(1)] public float ZoneSeconds = 45;
        public NetworkVariable<int> ActiveZone = new(-1);
        public NetworkVariable<double> ZoneEnds = new(0);
        public NetworkVariable<int> PointsA = new(), PointsB = new();
        public NetworkVariable<int> DeliveriesA = new(), DeliveriesB = new();
        readonly HashSet<ulong> scored = new();
        readonly List<int> candidates = new();

        void ResetScoring()
        {
            scored.Clear();
            PointsA.Value = PointsB.Value = DeliveriesA.Value = DeliveriesB.Value = 0;
            ActiveZone.Value = -1;
            ZoneEnds.Value = 0;
            if (RandomSupply) RotateZone(NetworkManager.ServerTime.Time);
        }

        public bool ValidZone(int index) => index >= 0 && index < Checkpoints.Length &&
            Checkpoints[index] && Checkpoints[index].gameObject.activeInHierarchy;

        void RotateZone(double now)
        {
            candidates.Clear();
            for (int i = 0; i < Checkpoints.Length; i++)
                if (ValidZone(i) && i != ActiveZone.Value) candidates.Add(i);
            if (candidates.Count > 0) ActiveZone.Value = candidates[supplyRandom.Next(candidates.Count)];
            else if (!ValidZone(ActiveZone.Value)) ActiveZone.Value = -1;
            ZoneEnds.Value = now + Mathf.Max(1, ZoneSeconds);
        }

        void WorkSubmission(NetworkPlayer player, int slot)
        {
            if (slot < 0) return;
            var item = Crates[slot];
            var key = player.PlayerKey;
            var team = player.Team.Value;
            bool locked = item.State == CrateState.Submitting;
            int zone = locked ? item.LockedZone : ActiveZone.Value;
            if (!TeamLobby.Instance.Playing.Value || !player.FreshInput || !player.HeldWork ||
                !ValidZone(zone) || !item.Eligible(team) ||
                !CanReach(player, Checkpoints[zone].position + Vector3.up * 0.6f, Checkpoints[zone]))
            {
                if (item.TryCancel(key)) Crates[slot] = item;
                player.Working.Value = false;
                player.WorkProgress.Value = 0;
                return;
            }
            if (!locked)
            {
                if (!item.TryLock(key, zone)) return;
                Crates[slot] = item;
                player.WorkProgress.Value = 0;
            }
            player.Working.Value = true;
            player.WorkProgress.Value += Time.fixedDeltaTime * player.Gaze.Value.Work / Mathf.Max(0.01f, WorkSeconds);
            if (player.WorkProgress.Value < 1 || !item.TrySubmit(key) || !scored.Add(item.Id)) return;

            Crates[slot] = item;
            safeGround.Remove(key);
            var points = team == TeamId.A ? PointsA : PointsB;
            var count = team == TeamId.A ? DeliveriesA : DeliveriesB;
            points.Value += item.Points;
            count.Value++;
            player.Working.Value = false;
            player.WorkProgress.Value = 0;
            player.WorkCycles.Value++;
            SoundRpc(ArenaSound.CheckpointComplete, Checkpoints[zone].position);
        }

        string ScoreUnit => RandomSupply ? "PTS" : "BUILT";
        string ZoneLabel => MatchHud.Zone(ActiveZone.Value, ZoneEnds.Value, NetworkManager.ServerTime.Time);
    }
}