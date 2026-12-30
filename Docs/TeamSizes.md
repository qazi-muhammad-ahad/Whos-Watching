# Phase 7 | Team configurations

## Implemented

Arena is the default 2v2 capacity. The lobby size button toggles 2v2 and
3v3. Host selection is authoritative and clears human ready states.
Color Rush and Crate Wars require full, balanced teams before start.
Arena preserves its earlier 1v1 start at the default 2v2 maximum. Arena
3v3 requires six players. The lobby's team counts use the selected size.

Network admission reads the current lobby capacity. Arena remains capped
at four until the host selects 3v3. Relay reserves capacity for five
clients and a host. Bot filling, removal and team changes use the same
size and capacity checks. Each side has three server-assigned spawn
slots. Respawn reuses the same slot calculation.

GazeState serializes five outgoing target IDs, enough for the other five
players in a six-player lobby. Session protocol is
`whos-watching/lan/17-team-size`.

## Verification on 26 December 2026

The separate batch process failed to connect to Unity licensing. The open
Unity 6000.6.0f1 editor ran the project EditMode suite at 19:27 PKT.
All 121 passed with zero skips. The same editor built the Windows probes
at 19:28. Logs/EditMode.xml and the development player supersede the
earlier report and player.

| Mode | 2v2 host checks | 3v3 host checks | Remote result |
| --- | ---: | ---: | --- |
| Color Rush | 26 | 31 | Score and winner replicated |
| Crate Wars | 30 | 35 | Exhaustion and value replicated |

Tools/ArenaSmoke.ps1 used a host and a client with inactive bot brains
filling the remaining seats. Checks included invalid sizes, roster
changes, spawn separation and respawning. Tools/Smoke.ps1 -Players 6
separately passed with a host and five local client processes. All six
observed movement and stopped on stale input. The full lobby rejected
an extra connection. The invalid token probe also passed. These tests
do not measure Internet Relay performance.

Runtime changes span TeamLobby, SessionRules, NetworkGameManager,
ArenaGameplay, BotManager and gaze state. ArenaProbe and SmokeProbe
exercise the existing NGO player and lobby paths. The team, session
and gaze EditMode tests cover roster and serialization limits.

## Phase 7 checkpoint

All nine Tools/Baseline.ps1 runs passed. Two and four peers passed
admission, movement, stale input, gaze and screen gaze. Jump passed on
both peers. Appearance passed 14 stages with four peers. Classic Arena
passed 32 host checks including crate return on fall, punch knockback,
cooldown, placement, sabotage and overtime. The client saw the timeout.

TEAM-01 through TEAM-05 are complete for the existing Arena map.
No gameplay fix was required in this run. Builds/Phase7-57b7748 holds
the source, development build, current reports and logs. The runtime
assembly SHA-256 matched the tested player. New maps follow in Phase 8.
