# Phase 8 map specification

## Revision on 27 December 2026

Arena.unity now assigns five existing TeamReady prefabs to ArenaGameplay.
ArenaLayout fits Floor_Plate_Square and Floor_Plate_Rectangular to decks
and crossings. Wall_Freestanding_Panel, Cover_Standard and Cover_Tall_Narrow
provide cover. TeamTint applies the lobby colors. The generated cubes,
edge strips, decorative blocks and layout material were removed. No new
art files or packages are required. The original Arena remains in place.

Each tiled run has one collider. BotNav uses those surfaces to build
the server NavMesh, excluding cover and decorative colliders. BotBrain
requires a complete path, uses walkable sight lines to skip corners,
smooths direction changes and checks lateral clearance before sidestepping.
Minimap projects the same top faces in world X/Z, with north up, lighter
high ground and outlined cover. A layout revision invalidates the cached
image. Classic Arena keeps its overhead camera. Headless players skip it.

NetworkGameManager presents the modes after Solo, LAN or Online. A host
chooses the mode before room setup. Join a Friend uses the host's rules.
TeamLobby applies the host selection at spawn. BotManager fills the
chosen solo format. Arena alone offers 1v1. LAN joining accepts one
address including an optional port. Intentional stops ignore transport
disconnect notices.

The pre-change snapshot is in Builds/BeforeMapFixes. All 128 EditMode
tests passed. Both modes passed on The Crossfire 2v2, Skybreak 3v3 and
The Factory at both sizes, including 600 complete navigation paths,
floor checks, fall recovery and remote results. These scripted runs
held bots still. A rendered Skybreak frame showed the tiled slopes,
radar lanes, central pad and cover. The release Solo menu showed all
three mode cards on step two. The subsequent development build adds
an independent live-bot check to ArenaProbe and Tools/ArenaSmoke.ps1.

The shared Arena scene hosts one active layout for Color Rush or Crate Wars.
Classic Arena keeps its own checkpoints and supply. Host choices must
replicate, reset readiness and reject incompatible sizes.

* The Crossfire (2v2) has three parallel approaches and a wide central court.
* Skybreak (3v3) raises the central island above two narrow flank paths.
* The Factory (both sizes) has raised loading bays, ramps and machinery cover.

Each side mirrors the other across the middle. Each player slot must
have clear headroom and floor support. All six possible slots must be
able to reach every supply point and station via complete walking routes.
Mirrored objectives must have equal geometric access from opposite bases.
Each layout must allow at least six valid crates, include alternative
paths and have a marked edge with an unobstructed fall to the respawn
threshold. Test both modes at every supported size and check restoration
of the original layout on return to classic play.

## Implementation and verification, 26 December 2026

Select Color Rush or Crate Wars in the lobby. Choose team size and
cycle the map button. Incompatible changes restore Arena and clear
human readiness. Classic play always uses Arena. All peers need the
18-maps protocol. No new packages or extra scenes are needed.

ArenaLayout.cs builds one local layout from the replicated TeamLobby
map ID. It uses a separate space 512 units east of the original court
to keep the original scene intact. Both bases use the same slot offsets
and face inward. The mirrored side lanes lead to four flank stations
and a fifth station sits in the middle. Crossfire is flat, Skybreak
climbs three metres and Factory climbs two metres to the loading bays.
Fall thresholds are -8, -12 and -8 respectively.

ArenaGameplay switches anchors, supply bounds, markers and lights.
BotNav invalidates cached paths on map change and restricts baking to
the new terrain. NetworkGameManager exposes selection. SessionRules
prevents older players joining. ArenaProbe and Tools/ArenaSmoke.ps1
accept the map choice. Run Tools/MapSmoke.ps1 once with -Mode ColorRush
and once with -Mode CrateWars after building Windows probes.

| Layout | Players | Color Rush checks | Crate Wars checks |
| --- | --- | ---: | ---: |
| The Crossfire | 2v2 | 105 | 109 |
| Skybreak | 3v3 | 142 | 146 |
| The Factory | 2v2 | 105 | 109 |
| The Factory | 3v3 | 142 | 146 |

All eight host runs and remote results passed. Each used two local
network processes plus stationary bot seats. The 600 complete NavMesh
paths cover every occupied slot to every station and crate candidate
in each run. Ten floor checks per run used production clearance rules.
Each run tested a fall outside the perimeter and verified team respawn.
Fairness is based on mirrored geometry and route access. Human balance,
visual readability and live bot tactics still need playtesting.

Unity passed 121 EditMode tests. Movement and stale input passed.
During simultaneous map tests the gaze clients missed stage zero
(1022/1023 mask). The isolated rerun passed all stages on all four
peers. The cause is unconfirmed. Both runs are archived.

Classic Arena passed 32 server checks including punch knockback,
placement, sabotage, fall recovery and overtime. Ownership passed
11 checks including client disconnect recovery. MAP-01 through MAP-06
passed the Phase 8 gate. Builds/Phase8-57b7748 contains the source,
reports, logs and hash-verified development runtime. Phase 9 follows.
