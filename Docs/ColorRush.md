# Phase 5 | Color Rush

In the connected ready room the host uses the match mode button above the roster. Clients see the selected mode. A change clears human readiness. The server refuses changes during play. Arena remains the default. Returning to Arena restores the original team palettes.

Color Rush uses fixed Blue for A and Red for B. Tune RushBlue and RushRed on TeamLobby, and ColorRushPoints (default 1), Supply, ZoneSeconds and the snatch settings on ArenaGameplay. The mode selects the shared server crate list, clocks, zone locks, work and scoring. F picks up a matching crate. R held while facing an opponent steals and recolors their crate. Hold E at the lit pad to score. The five-minute timer awards victory on points or a draw on equal totals. The original crown and overtime rules apply only in Arena.

## Integration and verification

Updated TeamLobby, NetworkGameManager, ArenaGameplay and its Supply and Submission parts, NetworkPlayer, ObjectiveGuidance, BotBrain, SessionRules, ArenaProbe, Tools/ArenaSmoke.ps1 and TASKS.md. TeamLobby.Mode is the replicated source for mode-specific behavior. Existing TeamTint components read the lobby palette. Bots use the shared pickup eligibility and follow the locked or active zone. Rebuild both ends of the connection. The development Arena probes use separate loopback ports so regression sessions can run independently.

Unity EditMode passed 118 cases. Tools/ArenaSmoke.ps1 -ColorRush passed 14 host checks and a replicated client win. The probe changes the palette and mode, verifies ready state, tests both pickup outcomes and real timed work, advances the deadline, verifies a winner, resets, checks a draw and restores the Arena palette. The probe shortens the wait for the deadline. It does not simulate five minutes of human play. Bot route quality, HUD appearance, and larger rosters remain for later testing.
## Phase 5 checkpoint

CLR-01 through CLR-06 passed. Regressions passed for Arena (32), snatch (22), supply (13), ownership (11), submission (16), four-player gaze, admission and movement, and two-peer jump. A concurrent submission run missed the initial player-name check. The identical player passed on an isolated rerun. Retained the original failure in the backup. Builds/Phase5-57b7748 contains the verified source, player and logs. Next is Crate Wars.
