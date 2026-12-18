using NUnit.Framework;
using UnityEngine;

namespace WhosWatching.Tests
{
    public class BotTests
    {
        static BotSnapshot Base() => new BotSnapshot
        {
            OwnOpenCheckpoint = -1, OwnCrate = -1, EnemyCompleted = -1, SabotageRoll = 1, EscortRoll = 1
        };
        static readonly BotTuning Normal = BotTuning.For(BotDifficulty.Normal);

        [Test] public void CarryingWithFinalUnlockedGoesForCrown()
        {
            var s = Base(); s.Carrying = true; s.FinalUnlocked = true; s.OwnOpenCheckpoint = 2;
            Assert.That(BotPlanner.Choose(s, Normal), Is.EqualTo(BotGoal.CaptureFinal));
        }
        [Test] public void CarryingDeliversToOpenCheckpoint()
        {
            var s = Base(); s.Carrying = true; s.OwnOpenCheckpoint = 1; s.EnemyCompleted = 3; s.Overtime = true;
            Assert.That(BotPlanner.Choose(s, Normal), Is.EqualTo(BotGoal.Deliver));
        }
        [Test] public void OvertimeSabotageBeatsSupplyRun()
        {
            var s = Base(); s.Overtime = true; s.EnemyCompleted = 2; s.OwnCrate = 0; s.OwnOpenCheckpoint = 1;
            Assert.That(BotPlanner.Choose(s, Normal), Is.EqualTo(BotGoal.Sabotage));
        }
        [Test] public void FetchesCrateWhenStationsNeedSupply()
        {
            var s = Base(); s.OwnCrate = 4; s.OwnOpenCheckpoint = 0;
            Assert.That(BotPlanner.Choose(s, Normal), Is.EqualTo(BotGoal.PickupCrate));
        }
        [Test] public void NoCrateRunWhenNothingToBuild()
        {
            var s = Base(); s.OwnCrate = 4;
            Assert.That(BotPlanner.Choose(s, Normal), Is.EqualTo(BotGoal.Defend));
        }
        [Test] public void CoveredTeammateFreesBotToSabotageOrEscort()
        {
            var s = Base(); s.OwnCrate = 4; s.OwnOpenCheckpoint = 0; s.TeammateCovering = true;
            s.EnemyCompleted = 2; s.SabotageRoll = 0f;
            Assert.That(BotPlanner.Choose(s, Normal), Is.EqualTo(BotGoal.Sabotage));
            s.EnemyCompleted = -1; s.HasHumanTeammate = true; s.EscortRoll = 0f;
            Assert.That(BotPlanner.Choose(s, Normal), Is.EqualTo(BotGoal.Escort));
        }
        [Test] public void DifficultyIsMonotonic()
        {
            var e = BotTuning.For(BotDifficulty.Easy); var n = BotTuning.For(BotDifficulty.Normal); var h = BotTuning.For(BotDifficulty.Hard);
            Assert.That(e.ReactionSeconds, Is.GreaterThan(n.ReactionSeconds)); Assert.That(n.ReactionSeconds, Is.GreaterThan(h.ReactionSeconds));
            Assert.That(e.MoveScale, Is.LessThanOrEqualTo(n.MoveScale)); Assert.That(n.MoveScale, Is.LessThanOrEqualTo(h.MoveScale));
            Assert.That(e.PunchChance, Is.LessThan(h.PunchChance));
            foreach (var t in new[] { e, n, h })
            {
                Assert.That(t.MoveScale, Is.InRange(0.1f, 1f));
                Assert.That(t.ReactionSeconds, Is.GreaterThan(0f));
                Assert.That(SessionRules.ValidInput(Vector2.one * t.MoveScale, 0, 0), Is.True);
            }
        }
        [Test] public void LookAnglesMatchPlayerConvention()
        {
            var a = BotPlanner.LookAngles(Vector3.zero, new Vector3(0, -1, 1)); // ahead and below
            Assert.That(a.x, Is.EqualTo(0).Within(0.01f));
            Assert.That(a.y, Is.EqualTo(45).Within(0.01f)); // positive pitch looks down
            Vector3 fwd = Quaternion.Euler(a.y, a.x, 0) * Vector3.forward;
            Assert.That(Vector3.Dot(fwd, new Vector3(0, -1, 1).normalized), Is.GreaterThan(0.999f));
        }
        [Test] public void LocalMoveIsRelativeToFacing()
        {
            // Facing east (yaw 90), walking east = straight forward on the stick.
            var m = BotPlanner.LocalMove(Vector3.right, 90);
            Assert.That(m.x, Is.EqualTo(0).Within(0.001f)); Assert.That(m.y, Is.EqualTo(1).Within(0.001f));
            // Same world direction while facing north = strafe right.
            m = BotPlanner.LocalMove(Vector3.right, 0);
            Assert.That(m.x, Is.EqualTo(1).Within(0.001f)); Assert.That(m.y, Is.EqualTo(0).Within(0.001f));
        }
        [TestCase(2, true, true, 1, 1, true)]   // 1v1 human + bot
        [TestCase(4, true, true, 1, 1, true)]   // 2v2 solo
        [TestCase(2, true, true, 0, 0, false)]  // bots only never start
        [TestCase(3, true, true, 2, 1, false)]  // a human not ready
        [TestCase(1, true, false, 1, 1, false)] // one side empty
        public void LobbyStartRule(int players, bool a, bool b, int humans, int ready, bool ok) =>
            Assert.That(TeamLobby.CanStartWith(players, a, b, humans, ready), Is.EqualTo(ok));
    }
}
