# Phase 9 | Match interface

The host chooses mode, layout and team size in the ready room. The
map button cycles through compatible layouts for the selected size.
Changing the format clears readiness. Team letters match the bot buttons.
Color Rush fixes A to Blue and B to Red. Crate Wars uses neutral supply.

## In play

The center clock and zone countdown use server time. The gold diamond
on the radar shows the active zone. A mint diamond keeps an already
locked delivery visible if the zone rotates. A free crate within 18 m
shows its remaining seconds and turns the text coral in the last 10 s.
A held crate has no expiry. In Crate Wars, points on a crate and the
number of crates left are separate. The latter counts live and unissued
items. Hold E at the target to submit or press Q to drop.

The R prompt checks team, range, facing, eligibility, ownership and
line of sight. The client uses the local camera to suggest a target.
The server validates input, knockback and the accepted view before
changing ownership. Progress, interruption, success and cooldown come
from NetworkPlayer. Teammate gaze still boosts work and enemy gaze
still slows it.

Results show mode, map, team format, teams, rosters, scores and delivery
counts. The host can replay with a valid roster, refill via the lobby
or end the session. Clients can leave or wait for the host.

## Integration

Added MatchHud.cs and MatchHudTests.cs. Updated ArenaGameplay,
ArenaGameplay.Submission, ArenaGameplay.Snatch, NetworkPlayer,
ObjectiveGuidance, Minimap, NetworkGameManager and TeamLobby. The
existing Arena scene, player prefab and GameUI styles are reused.
ArenaProbe and Tools/ArenaSmoke.ps1 support -CaptureHud for development
hosts, writing lobby, play, delivery and result frames under Logs.
The probe suppresses the pause overlay while scripted input is active.

## Verification

Unity ran 128 EditMode tests including seven HUD cases. The two-peer
snatch probe passed 22 host checks and remote transfer. Rotating
submission passed 16 checks and replicated points and deliveries.
Ownership passed 11 checks including client disconnect recovery.
The first render pass exposed low score contrast and clipped lobby
labels. A forced window resize yielded blank captures. The probe now
uses the active resolution and fails on an empty RGB frame.

Final Windows checks passed on both peers for The Factory 3v3 Crate
Wars (146 host assertions), The Crossfire 2v2 Color Rush (105), and
classic Arena (32, including checkpoint placement, punch, knockback,
fall and crate return). Two-peer movement and four-peer gaze passed.
Reviewed 800x600 rendered frames. Forced 1280x720 capture remains
unverified. No interactive button clicks were automated. The tests
exercise the underlying session calls. The LAN labels and bot buttons
were shortened after the initial pass. Snatch, submission and ownership
were run before those final label edits. UI-01 through UI-06 passed.
Checkpoint Builds/Phase9-57b7748 includes source, player, logs and frames.
