using System;
using Unity.Netcode;
using UnityEngine;

namespace WhosWatching
{
    public enum CrateState : byte { Spawned, Carried, Dropped, Submitting, Submitted, Expired }

    // Values are copied from ArenaGameplay.Crates. Only the server commits a changed value.
    public struct ArenaCrate : INetworkSerializable, IEquatable<ArenaCrate>
    {
        public const ulong Nobody = ulong.MaxValue;
        ulong id, carrier;
        TeamId team;
        CrateState state;
        Vector3 position;
        int points, lockedZone;
        public int LockedZone => state == CrateState.Submitting ? lockedZone : -1;
        public bool Eligible(TeamId side) => (side == TeamId.A || side == TeamId.B) &&
            (team == TeamId.None || team == side);
        double expiresAt;
        public double ExpiresAt => expiresAt;
        public bool Due(double now) => Available && expiresAt > 0 && now >= expiresAt;

        public ulong Id => id;
        public ulong Carrier => Held ? carrier : Nobody;
        public TeamId Team => team;
        public CrateState State => state;
        public Vector3 Position => position;
        public int Points => points;
        public bool Active => id != 0 && state != CrateState.Submitted && state != CrateState.Expired;
        public bool Available => Active && (state == CrateState.Spawned || state == CrateState.Dropped);
        public bool Held => Active && (state == CrateState.Carried || state == CrateState.Submitting);

        public static ArenaCrate Spawn(ulong identity, TeamId owner, Vector3 location, int value, double deadline = 0)
        {
            if (identity == 0 || value <= 0) throw new ArgumentOutOfRangeException();
            return new ArenaCrate { id = identity, carrier = Nobody, team = owner,
                position = location, points = value, expiresAt = deadline, state = CrateState.Spawned };
        }

        public bool TryClaim(ulong player, TeamId side)
        {
            if (!Available || player == Nobody || !Eligible(side)) return false;
            carrier = player;
            expiresAt = 0;
            state = CrateState.Carried;
            return true;
        }

        // The server re-reads this slot immediately before committing the transfer.
        public bool TryTransfer(ulong expectedId, ulong from, TeamId previous, ulong to, TeamId next)
        {
            if (id != expectedId || !Held || state != CrateState.Carried || carrier != from ||
                from == to || to == Nobody || !Eligible(previous) ||
                (next != TeamId.A && next != TeamId.B) || previous == next) return false;
            carrier = to;
            if (team != TeamId.None) team = next;
            return true;
        }

        public bool TryLock(ulong player, int zone = -1)
        {
            if (!Held || carrier != player || state != CrateState.Carried) return false;
            lockedZone = zone;
            state = CrateState.Submitting;
            return true;
        }

        public bool TryCancel(ulong player)
        {
            if (state != CrateState.Submitting || carrier != player) return false;
            state = CrateState.Carried;
            return true;
        }

        public bool TrySubmit(ulong player)
        {
            if (state != CrateState.Submitting || carrier != player) return false;
            carrier = Nobody;
            state = CrateState.Submitted;
            return true;
        }

        public bool TryDrop(ulong player, Vector3 location, double deadline = 0)
        {
            if (!Held || carrier != player) return false;
            carrier = Nobody;
            state = CrateState.Dropped;
            expiresAt = deadline;
            position = location;
            return true;
        }

        public bool TryExpire()
        {
            if (!Available) return false;
            state = CrateState.Expired;
            expiresAt = 0;
            return true;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref id);
            s.SerializeValue(ref carrier);
            s.SerializeValue(ref team);
            s.SerializeValue(ref state);
            s.SerializeValue(ref position);
            s.SerializeValue(ref points);
            s.SerializeValue(ref lockedZone);
            s.SerializeValue(ref expiresAt);
        }

        public bool Equals(ArenaCrate other) => id == other.id && state == other.state &&
            carrier == other.carrier && team == other.team && points == other.points && lockedZone == other.lockedZone &&
            expiresAt == other.expiresAt && position.Equals(other.position);
    }
}
