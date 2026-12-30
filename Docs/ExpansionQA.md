# Integration checks | Who's Watching? | 26 December 2026

Tested the existing Windows x64 player with Unity 6000.6.0f1.
All 128 EditMode cases passed. The following counts are server
assertions. Every row also passed the separate remote result checks.

| Layout and size | Color Rush | Crate Wars |
| --- | ---: | ---: |
| Arena 2v2 | 26 | 30 |
| Arena 3v3 | 31 | 35 |
| The Crossfire 2v2 | 105 | 109 |
| Skybreak 3v3 | 142 | 146 |
| The Factory 2v2 | 105 | 109 |
| The Factory 3v3 | 142 | 146 |

Two local processes play the host and remote roles. Additional seats
use spawned bot players with their brains stopped to keep the scripted
paths clear. The tests teleport actors to controlled positions, exercise
real server interactions and accelerate round deadlines. The new-map
runs additionally check all required paths on the Unity navigation mesh,
all spawn floors and player recovery after a fall.

## Edge cases

| Probe | Host checks | Coverage |
| --- | ---: | --- |
| Ownership | 11 | Same-tick pickup contention, hit release, disconnect and recovery |
| Supply | 13 | Empty spawn set, cap, expiry, carried survival and dropped supply |
| Submission | 16 | Rotation during hold, interruption, scoring, locked destination, reset |
| Snatch | 22 | Sight, range, ownership, punch interruption and cooldown |
| Integration on The Factory | 102 | Concurrent theft attempts, simultaneous deliveries, duplicate actions, near-zone expiry, restart during lock, timeout, client replication and scene reload |

ArenaProbe.Integration.cs extends the development harness. The race
uses a server-owned teammate and the host producing overlapping inputs
against one remote carrier. Both attempts had positive progress before
one took possession. Two neutral items worth 1 and 3 then produced
exactly four points. Attempts to resubmit, claim or transfer the retired
item failed. Reload followed a network shutdown and checked fresh scene
state. Crate Wars tests include permanent retirement, exhaustion by expiry,
one remaining live crate, and a winning five-point delivery.

## Reproduction

Build Windows probes in the project menu. Run the PowerShell tools from
the repository root. Use separate runs for timing-sensitive tests.

~~~powershell
./Tools/Baseline.ps1
./Tools/Smoke.ps1 -Players 6
./Tools/ArenaSmoke.ps1 -Integration -Map Factory
./Tools/ArenaSmoke.ps1 -Ownership
./Tools/ArenaSmoke.ps1 -Supply
./Tools/ArenaSmoke.ps1 -Submission
./Tools/ArenaSmoke.ps1 -Snatch
foreach ($size in 2,3) {
    ./Tools/ArenaSmoke.ps1 -ColorRush -TeamSize $size
    ./Tools/ArenaSmoke.ps1 -CrateWars -TeamSize $size
}
./Tools/MapSmoke.ps1 -Mode ColorRush
./Tools/MapSmoke.ps1 -Mode CrateWars
~~~

## Baseline and performance

All nine baseline runs passed. Two and four peers passed movement,
stale input, gaze, and screen gaze (18 stages). Jump passed both peers.
Four peers passed 14 appearance and team stages. Classic Arena passed
32 server checks plus replicated timeout. Six local processes passed
movement and stale input. The seventh connection and a malformed token
were rejected. No failed probe markers or exception lines were found
in the final integration logs.

The -ProfileRound -CaptureHud switches sample 10 seconds of rendered
host frame intervals after initial spawn. A second local process was
headless. Both 3v3 games completed and the clients confirmed results.

| Windows development player, 800 x 600 | Frames | Mean ms | p95 ms | Max ms | Unity allocated MiB |
| --- | ---: | ---: | ---: | ---: | ---: |
| Skybreak Color Rush | 1848 | 5.43 | 9.08 | 36.77 | 304 |
| The Factory Crate Wars | 1875 | 5.36 | 8.18 | 38.73 | 302 |

Measured on the local RTX 5060 with four stationary bot seats. Unity
allocated memory is a single reading at the end. Both p95 values fit
a reference 60 Hz frame budget, with isolated longer frames. No agreed
minimum hardware or numerical performance target was supplied. These
samples do not predict high-resolution performance, full bot AI costs,
Internet Relay behavior or sustained load. The earlier concurrent gaze
failure recorded in Maps.md did not repeat in the final baseline.

Checkpoint Builds/Phase10-57b7748 includes the probes, source, developer
player and logs. The [Windows release notes](WindowsRelease.md) record
the subsequent standalone matches, packaging checks and limitations.
