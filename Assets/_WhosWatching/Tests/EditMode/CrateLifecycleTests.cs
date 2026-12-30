using NUnit.Framework;
using UnityEngine;

namespace WhosWatching.Tests
{
    public class CrateLifecycleTests
    {
        static ArenaCrate NewCrate() => ArenaCrate.Spawn(42, TeamId.A, Vector3.zero, 1);

        [TestCase(TeamId.A)]
        [TestCase(TeamId.B)]
        public void NeutralSubmissionKeepsOnlyItsOriginalLock(TeamId team)
        {
            var item = ArenaCrate.Spawn(9, TeamId.None, Vector3.zero, 5);
            Assert.False(item.Eligible(TeamId.None));
            Assert.True(item.TryClaim(7, team));
            Assert.True(item.TryLock(7, 0));
            Assert.False(item.TryLock(7, 1));
            Assert.False(item.TrySubmit(8));
            Assert.AreEqual(0, item.LockedZone);
            Assert.True(item.TryCancel(7));
            Assert.AreEqual(-1, item.LockedZone);
            Assert.False(item.TrySubmit(7));
            Assert.True(item.TryLock(7, 2));
            Assert.True(item.TrySubmit(7));
            Assert.AreEqual(-1, item.LockedZone);
            Assert.False(item.TrySubmit(7));
        }

        [Test]
        public void OnlyFirstEligibleClaimWins()
        {
            var c = NewCrate();
            Assert.False(c.TryClaim(1, TeamId.B));
            Assert.False(c.TryClaim(ArenaCrate.Nobody, TeamId.A));
            Assert.True(c.TryClaim(0, TeamId.A));
            Assert.False(c.TryClaim(1, TeamId.A));
            Assert.False(c.TryDrop(1, Vector3.one));
            Assert.False(c.TryExpire());
            Assert.AreEqual(0ul, c.Carrier);
        }

        [Test]
        public void SubmissionLockCanCancelButCompletedSubmissionIsFinal()
        {
            var c = NewCrate();
            Assert.True(c.TryClaim(5, TeamId.A));
            Assert.False(c.TrySubmit(5));
            Assert.True(c.TryLock(5));
            Assert.False(c.TryExpire());
            Assert.False(c.TryClaim(0, TeamId.A));
            Assert.False(c.TrySubmit(6));
            Assert.True(c.TryCancel(5));
            Assert.True(c.TryLock(5));
            Assert.True(c.TrySubmit(5));
            Assert.False(c.TrySubmit(5));
            Assert.False(c.TryClaim(7, TeamId.A));
            Assert.False(c.TryExpire());
            Assert.False(c.Active);
            Assert.AreEqual(ArenaCrate.Nobody, c.Carrier);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void InvalidCarrierReleasesEvenDuringSubmission(bool locked)
        {
            var c = NewCrate();
            Assert.True(c.TryClaim(3, TeamId.A));
            if (locked) Assert.True(c.TryLock(3));
            Assert.True(c.TryDrop(3, Vector3.up));
            Assert.AreEqual(ArenaCrate.Nobody, c.Carrier);
            Assert.AreEqual(Vector3.up, c.Position);
            Assert.True(c.TryClaim(0, TeamId.A));
            Assert.AreEqual(42ul, c.Id);
            Assert.True(c.TryDrop(0, Vector3.zero));
            Assert.True(c.TryExpire());
            Assert.False(c.TryClaim(7, TeamId.A));
            Assert.False(c.TryExpire());
        }

        [TestCase(TeamId.None)]
        [TestCase(TeamId.B)]
        public void OnlyFirstEligibleThiefCanTakeTheSameCrate(TeamId color)
        {
            var item = ArenaCrate.Spawn(17, color, Vector3.zero, 5);
            Assert.True(item.TryClaim(9, TeamId.B));
            Assert.False(item.TryTransfer(16, 9, TeamId.B, 2, TeamId.A));
            Assert.False(item.TryTransfer(17, 9, TeamId.B, 2, TeamId.B));
            Assert.True(item.TryLock(9, 0));
            Assert.False(item.TryTransfer(17, 9, TeamId.B, 2, TeamId.A));
            Assert.True(item.TryCancel(9));
            Assert.True(item.TryTransfer(17, 9, TeamId.B, 2, TeamId.A));
            Assert.False(item.TryTransfer(17, 9, TeamId.B, 3, TeamId.A));
            Assert.AreEqual(2ul, item.Carrier);
            Assert.AreEqual(color == TeamId.None ? TeamId.None : TeamId.A, item.Team);
            Assert.AreEqual(17ul, item.Id);
            Assert.AreEqual(5, item.Points);
        }

        [Test]
        public void NeutralPickupRetainsValueAndIdentity()
        {
            var c = ArenaCrate.Spawn(1, TeamId.None, Vector3.one, 5);
            Assert.True(c.TryClaim(2, TeamId.B));
            Assert.True(c.TryDrop(2, Vector3.zero));
            Assert.True(c.TryClaim(3, TeamId.A));
            Assert.AreEqual(TeamId.None, c.Team);
            Assert.AreEqual(5, c.Points);
            Assert.AreEqual(1ul, c.Id);
        }
    }
}
