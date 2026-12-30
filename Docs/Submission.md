# Phase 3 | Submission zones and scoring

The server selects one active checkpoint by map array index. The Arena has five positions including the crown. Both teams can use every enabled position. The arena's existing reach test uses 2.8 units, camera direction and collision checks. Each rotation excludes the previous position when another is available. The default duration is 45 seconds. No valid point disables submissions until a retry.

A fresh hold requires an eligible carried crate and the active zone. The server stores the zone in the crate for the duration of the lock. Continuous work uses WorkSeconds (3) and the player's original gaze multiplier. Releasing E, stale input, loss of reach or zone deactivation cancels work. The previous pad can finish existing locks after a rotation. A cancelled lock cannot restart there. Punch, fall and departure use the same crate release path. The server consumes the crate and records its identity before awarding points and incrementing the team's delivery count. Reset clears scores, locks, deadlines and awarded identities.

Classic Arena retains the checkpoint counters, sabotage, crown and overtime. Points matches use the documented draw default. The active pad, glow, beacon, score units and countdown follow replicated state. The carrier's beacon follows the locked location during rotation. Rebuild all peers together because the protocol now includes zone locks.

## Changes and verification

- Created ArenaGameplay.Submission.cs and its Unity metadata. Extended ArenaGameplay, ArenaCrate, ObjectiveGuidance and SessionRules. Extended CrateLifecycleTests, ArenaProbe and Tools/ArenaSmoke.ps1. Updated TASKS.md.
- Unity EditMode passed 116 cases with no skips. The added cases check both teams, wrong carrier, lock replacement, cancellation and repeat submission.
- Tools/ArenaSmoke.ps1 -Submission passed 16 host checks and client replication. The fixture uses the actual team pickup and a controlled neutral carried item worth five points. It verifies the shared submission path before the mode selectors and finite supply are installed. The server rotated during a hold, refused a new hold on the old pad, cancelled on release, awarded 3 + 5 once each, chose the winner and reset.
- The tests run headless. Visual legibility and the complete mode/map matrix remain for UI and integration testing.
- Phase 4 uses facing and a clear line of sight. A stolen crate may exceed the initial color target while the global cap remains in force.
## Phase 3 checkpoint

SUB-01 through SUB-07 passed the shared implementation checks on Arena. Supply (13 host checks), ownership (11), Arena (32), four-player gaze, movement, stale input and admission passed. JumpProbe initially timed out on the client after all seven checks because the host closed first. Only the test harness changed. Two consecutive host/client runs passed after waiting for client exit. EditMode and submission also passed again. Builds/Phase3-57b7748 contains the verified source, test player, results and initial failure log. Remaining work starts with snatching.
