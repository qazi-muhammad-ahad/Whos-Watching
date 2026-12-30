# Phase 6 | Crate Wars

Select Crate Wars above the connected lobby roster. Both teams use F to pick up any neutral crate. R transfers the existing item without changing its value or color. Hold E to submit for the indicated points. The highest score wins at the time limit or once no live or unissued items remain. Equal scores draw.

ArenaGameplay.CommonSupply defaults to 12. CommonValues cycles through 1, 3 and 5 in issue order at random eligible positions. This deterministic sequence gives four of each value with the default supply. The scene's six-active cap includes held and locked crates. The shared server list retains one entry per issued identity. An invalid position consumes no supply. Dropping and stealing preserve the slot. World expiry, drop expiry and unrecoverable loss permanently retire it. Reset clears the ledger. The HUD reports live plus unissued, and crate markers show value.

## Integration

Updated TeamLobby, NetworkGameManager, ArenaGameplay, ArenaGameplay.Supply, ObjectiveGuidance, SessionRules, ArenaProbe, Tools/ArenaSmoke.ps1 and TASKS.md. Reused shared pickup, drop, snatching, zone validation, scoring and result logic. ArenaProbe waits up to eight seconds for both names and readiness instead of assuming a connection is ready after one second. The original assertions remain.

## Tests

Unity passed 118 EditMode cases. Tools/ArenaSmoke.ps1 -CrateWars passed 18 host checks and replicated client outcome. The two-peer case tested both teams, neutral theft, an unrecoverable fall-back location, permanent retirement, the last wave of a twelve-item round, an expiry draw, fresh IDs on replay, a five-point last crate, immediate victory and a lobby reset. The test forces first-wave retirement and shortens second-wave deadlines. It does not change scene tuning.
## Phase 6 checkpoint

WAR-01 through WAR-07 passed. Color Rush (14), Arena (32), snatch (22), supply (13), ownership (11), submission (16), gaze, admission, stale input, movement and jump passed. Builds/Phase6-57b7748 contains source, player and logs. Team configuration and six-player verification follow.
