using System.Collections.Generic;
using UnityEngine;

namespace WhosWatching
{
    public enum SnatchSight { Unset, Facing, AnyDirection }
    public enum TheftLimit { Unset, RebalanceOnSpawn, Strict }

    public sealed partial class ArenaGameplay
    {
        [Min(0.1f)] public float SnatchRange = 2, SnatchSeconds = 0.8f;
        [Min(0)] public float SuccessCooldown = 3, FailureCooldown = 1;
        public SnatchSight Sight = SnatchSight.Facing;
        public TheftLimit Theft = TheftLimit.RebalanceOnSpawn;
        struct Attempt
        {
            public NetworkPlayer Target;
            public ulong Id;
            public int Slot;
            public uint Hit, Respawn;
            public double Started;
        }
        readonly Dictionary<ulong, Attempt> attempts = new();

        public void ForgetSnatcher(ulong key) => attempts.Remove(key);

        void ResetSnatches()
        {
            attempts.Clear();
            foreach (var player in NetworkGameManager.Instance.Gaze.Players)
            {
                if (!player || !player.IsSpawned) continue;
                player.SnatchProgress.Value = 0;
                player.SnatchReadyAt.Value = 0;
                player.SnatchSucceeded.Value = false;
            }
        }

        bool CanSteal(NetworkPlayer actor, NetworkPlayer target, int slot, ulong id)
            => actor.FreshInput && actor.HeldSnatch && !actor.InKnockback &&
                StealTarget(actor, target, slot, id, actor.AcceptedRotation * Vector3.forward);

        public bool HasSnatchTarget(NetworkPlayer actor)
        {
            if (!RandomSupply || !actor.IsLocalHuman || Carrying(actor) >= 0) return false;
            foreach (var target in NetworkGameManager.Instance.Gaze.Players)
            {
                if (!target || target == actor || target.Team.Value == actor.Team.Value) continue;
                int slot = Carrying(target);
                if (slot >= 0 && StealTarget(actor, target, slot, Crates[slot].Id, actor.View.transform.forward))
                    return true;
            }
            return false;
        }

        bool StealTarget(NetworkPlayer actor, NetworkPlayer target, int slot, ulong id, Vector3 facing)
        {
            if (!target || !target.IsSpawned || target == actor || actor.transform.position.y < DeathHeight ||
                target.transform.position.y < DeathHeight || actor.Team.Value == target.Team.Value ||
                actor.Team.Value == TeamId.None || Carrying(actor) >= 0 || slot < 0 || slot >= Crates.Count)
                return false;
            var item = Crates[slot];
            if (item.Id != id || item.State != CrateState.Carried || item.Carrier != target.PlayerKey ||
                !item.Eligible(target.Team.Value) || Sight == SnatchSight.Unset) return false;
            if (item.Team != TeamId.None && Theft != TheftLimit.RebalanceOnSpawn)
            {
                if (Theft == TheftLimit.Unset) return false;
                int count = 0;
                foreach (var other in Crates)
                    if (other.Active && other.Team == actor.Team.Value) count++;
                if (count >= Supply.PerTeamLimit) return false;
            }
            var delta = target.Chest.position - actor.Eye.position;
            if (Vector3.Distance(target.transform.position, actor.transform.position) > SnatchRange) return false;
            if (Sight == SnatchSight.Facing && Vector3.Dot(facing, delta.normalized) < 0.5f)
                return false;
            return !Physics.Raycast(actor.Eye.position, delta.normalized, delta.magnitude,
                ~((1 << 8) | (1 << 9)), QueryTriggerInteraction.Ignore);
        }

        void TickSnatches(double now)
        {
            var players = NetworkGameManager.Instance.Gaze.Players;
            foreach (var actor in players)
            {
                if (!actor || !actor.IsSpawned || now < actor.SnatchReadyAt.Value) continue;
                ulong key = actor.PlayerKey;
                if (!attempts.TryGetValue(key, out var action))
                {
                    if (!actor.HeldSnatch || !actor.FreshInput) continue;
                    float best = float.PositiveInfinity;
                    foreach (var target in players)
                    {
                        if (!target || !target.IsSpawned) continue;
                        int slot = Carrying(target);
                        if (slot < 0 || !CanSteal(actor, target, slot, Crates[slot].Id)) continue;
                        float distance = (target.transform.position - actor.transform.position).sqrMagnitude;
                        if (distance >= best) continue;
                        best = distance;
                        action = new Attempt { Target = target, Slot = slot, Id = Crates[slot].Id,
                            Hit = actor.HitSequence.Value, Respawn = actor.RespawnSequence.Value, Started = now };
                    }
                    if (!action.Target) continue;
                    attempts[key] = action;
                }

                bool success = false;
                if (action.Hit == actor.HitSequence.Value && action.Respawn == actor.RespawnSequence.Value &&
                    CanSteal(actor, action.Target, action.Slot, action.Id))
                {
                    float fraction = (float)(now - action.Started) / Mathf.Max(0.1f, SnatchSeconds);
                    if (fraction < 1) { actor.SnatchProgress.Value = fraction; continue; }
                    var item = Crates[action.Slot];
                    ulong old = action.Target.PlayerKey;
                    success = item.TryTransfer(action.Id, old, action.Target.Team.Value, key, actor.Team.Value);
                    if (success)
                    {
                        Crates[action.Slot] = item;
                        safeGround.Remove(old);
                        RememberGround(actor);
                        SoundRpc(ArenaSound.CratePickup, actor.transform.position);
                    }
                }
                attempts.Remove(key);
                actor.SnatchProgress.Value = 0;
                actor.SnatchSucceeded.Value = success;
                actor.SnatchReadyAt.Value = now + (success ? SuccessCooldown : FailureCooldown);
            }
        }
    }
}