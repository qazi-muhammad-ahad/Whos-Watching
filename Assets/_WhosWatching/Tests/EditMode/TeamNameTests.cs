using NUnit.Framework;

namespace WhosWatching.Tests
{
    public class TeamNameTests
    {
        [TestCase("Spooky Squad", "Spooky Squad")]
        [TestCase("  Night   Owls  ", "Night Owls")]          // trims and collapses spaces
        [TestCase("Eye<Spies>!!", "EyeSpies")]               // strips illegal characters
        [TestCase("Peek-a_Crew", "Peek-a_Crew")]
        [TestCase("ABCDEFGHIJKLMNOPQRSTUV", "ABCDEFGHIJKLMNOP")] // 16 max
        [TestCase("   ", "")]
        [TestCase("!!!", "")]
        [TestCase(null, "")]
        public void CleanTeamName(string input, string expected) =>
            Assert.That(TeamLobby.CleanTeamName(input), Is.EqualTo(expected));

        [Test] public void CleanNameNeverEndsWithDanglingSpaceAtLimit()
        {
            string s = TeamLobby.CleanTeamName("ABCDEFGHIJKLMNO PQR");
            Assert.That(s.Length, Is.LessThanOrEqualTo(TeamLobby.MaxTeamName));
            Assert.That(s.EndsWith(" "), Is.False);
        }

        [Test] public void DefaultFollowsColour()
        {
            Assert.That(TeamLobby.TeamName("", TeamId.A, 0), Is.EqualTo(TeamPalette.Names[0] + " Team"));
            Assert.That(TeamLobby.TeamName("", TeamId.B, 4), Is.EqualTo(TeamPalette.Names[4] + " Team"));
            Assert.That(TeamLobby.TeamName("Ghost Gang", TeamId.B, 4), Is.EqualTo("Ghost Gang"));
            Assert.That(TeamLobby.TeamName("Anything", TeamId.None, 0), Is.EqualTo("Neutral"));
        }

        [Test] public void DuplicateOfOpponentRejected()
        {
            Assert.That(TeamLobby.NameAllowed("night owls", "Night Owls"), Is.False);
            Assert.That(TeamLobby.NameAllowed("Night Owls", "Azure Team"), Is.True);
        }

        [Test] public void BlockedWordsHook()
        {
            TeamLobby.BlockedWords.Add("badword");
            try { Assert.That(TeamLobby.NameAllowed("The Badword Crew", "Azure Team"), Is.False); }
            finally { TeamLobby.BlockedWords.Remove("badword"); }
        }

        [Test] public void RandomNamesAreValid()
        {
            foreach (var n in TeamLobby.RandomNames)
                Assert.That(TeamLobby.CleanTeamName(n), Is.EqualTo(n), n);
        }

        [Test] public void RosterRoundTrips()
        {
            var list = ArenaGameplay.ParseRoster("Nabeel\tDevil\t0\nBot Ember\tGhost\t1");
            Assert.That(list.Count, Is.EqualTo(2));
            Assert.That(list[0].Name, Is.EqualTo("Nabeel")); Assert.That(list[0].Bot, Is.False);
            Assert.That(list[1].Character, Is.EqualTo("Ghost")); Assert.That(list[1].Bot, Is.True);
            Assert.That(ArenaGameplay.ParseRoster("").Count, Is.EqualTo(0));
        }

        [Test] public void FitTruncatesWithEllipsis()
        {
            Assert.That(ArenaGameplay.Fit("Short", 14), Is.EqualTo("Short"));
            Assert.That(ArenaGameplay.Fit("ABCDEFGHIJKLMNOP", 10), Is.EqualTo("ABCDEFGHI…"));
        }
    }
}
