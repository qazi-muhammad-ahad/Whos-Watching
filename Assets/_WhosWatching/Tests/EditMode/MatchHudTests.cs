using NUnit.Framework;
using UnityEngine;

namespace WhosWatching.Tests
{
    public class MatchHudTests
    {
        [TestCase(60.01, "01:01")]
        [TestCase(60, "01:00")]
        [TestCase(-1, "00:00")]
        public void ClockRoundsUpAndStopsAtZero(double left, string expected) =>
            Assert.AreEqual(expected, MatchHud.Clock(MatchHud.Seconds(100 + left, 100)));

        [Test] public void ZoneUsesOneBasedIndexAndServerTime()
        {
            Assert.AreEqual("ZONE 5   /   3s", MatchHud.Zone(4, 14.1, 12));
            Assert.AreEqual("WAITING FOR ZONE", MatchHud.Zone(-1, 0, 12));
        }

        [Test] public void OnlyFreeTimedCratesShowExpiry()
        {
            var crate = ArenaCrate.Spawn(1, TeamId.None, Vector3.zero, 5, 60);
            Assert.AreEqual("2s", MatchHud.Lifetime(crate, 58.5));
            Assert.IsTrue(crate.TryClaim(2, TeamId.A));
            Assert.IsEmpty(MatchHud.Lifetime(crate, 59));
            Assert.IsTrue(crate.TryDrop(2, Vector3.zero, 95));
            Assert.AreEqual("35s", MatchHud.Lifetime(crate, 60));
        }

        [Test] public void SnatchFeedbackRespectsEligibilityAndCooldown()
        {
            Assert.IsEmpty(MatchHud.Snatch(0, false, 0, false));
            StringAssert.Contains("[R]", MatchHud.Snatch(0, false, 0, true));
            StringAssert.Contains("50%", MatchHud.Snatch(0, false, .5f, true));
            StringAssert.StartsWith("STOLEN", MatchHud.Snatch(.5, true, 0, false));
            StringAssert.StartsWith("INTERRUPTED", MatchHud.Snatch(.5, false, 0, true));
        }

        [Test] public void DeliveryCountsAreIndependentOfCrateValues()
        {
            Assert.AreEqual("1 crate delivered", MatchHud.Deliveries(1));
            Assert.AreEqual("3 crates delivered", MatchHud.Deliveries(3));
        }
    }
}
