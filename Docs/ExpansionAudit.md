# Who’s Watching? | Phase 0 audit

25 December 2026 • main at 57b7748 • Windows x64

## Decisions confirmed by the project owner

- Keep Arena selectable with checkpoint placement, sabotage, crown, overtime and current return rules. One held crate and successive placements are the existing stacking loop. No multi-crate player stack was found.
- Preserve incoming ally support and enemy disruption. Observers get feedback. No outgoing speed bonus.
- Color Rush locks A to Blue and B to Red. Preserve selectable palettes in Arena.
- Lost and expired Crate Wars crates consume supply permanently until reset. A recoverable drop and a theft preserve the same item.

## Source and dependencies

Unity 6000.6.0f1 (f7f8ed4d1e24). Packages/manifest.json and packages-lock.json govern Netcode for GameObjects 2.13.2, Transport 2.6.0, Services Core 1.18.0, Authentication 3.8.1, Relay 1.2.0, Input System 1.20.0, URP 17.6.0, uGUI 2.6.0 and Test Framework 1.8.0. Runtime, Editor and EditMode tests have separate WhosWatching assemblies. No migration or package additions.

Assets/_WhosWatching contains the game. Art, Animations, Materials, sounds and SkySeries Freebie supply presentation. Settings contains GazeConfig and NetworkPrefabs. Assets/Settings holds renderer, pipeline and volume settings. ProjectSettings/EditorBuildSettings.asset and Editor/ProjectSetup.Build both select Scenes/Arena.unity only. Round_2 and _Recovery/0 contain networking and gaze without the Arena objective components. Assets/Scenes/SampleScene is outside the build. Keep these out of gameplay routing.

| Location | Runtime responsibility | Integration and regression |
| --- | --- | --- |
| Arena scene, Networking | NetworkManager, UnityTransport, NetworkGameManager, GazeSystem. LAN, Relay and solo host with bots. Connection approval uses SessionRules. | Keep server authority. Bump the protocol with serialized changes. Reject incompatible clients and late joins. |
| Arena scene, TeamLobby and ArenaGameplay | NetworkObject, ready/team/color rules, match start and return, replicated objectives, clock, winner and roster. ArenaDeathbox and height check drive recovery. ArenaAudio supplies event playback. | Extend these owners. Exercise start, deadline, simultaneous completion, overtime, lobby return and restart. |
| Prefabs/Player/NetworkPlayer.prefab | NetworkObject, NetworkTransform and NetworkPlayer. Host processes validated input, CharacterController movement, jump, punch, knockback, work and respawn. PlayerKey is NetworkObjectId for bots and humans. | Keep RPCs, FreshInput, hit protection and server simulation. Test hit during work, disconnect, bot removal and falling with cargo. |
| Prefabs/Character and TeamReady | Devil and Ghost, 27 modular props plus TeamA and TeamB variants. Crate_Small is the scene crate visual. NetworkPrefabs registers the player. | Reuse models, TeamTint, CharacterPresentation and ArenaHands. Keep visual boxes separate from ownership. Test visibility and colors on both peers. |
| Scripts/Gaze | GazeSystem uses GazeVisibility, GazePairs and GazeRules with Settings/GazeConfig.asset. 20 Hz, 15 units, 0.15 s lock. Incoming allies add 35%, enemies subtract 25%, clamped to 0.5–1.5 for movement and work. PunchMultiplier uses the rule defaults. | Preserve line of sight, GazeScreenFX and target feedback. Verify obstruction, multiple observers, fresh input, movement, placement and punches. |
| Scripts/Multiplayer/Bots | BotManager adds BotBrain, BotNav provides navigation, BotPlanner chooses fixed crate/checkpoint goals. | Feed the same registered positions and eligibility as humans. Exercise solo and mixed teams on every route. |

## Implementation map in dependency order

1. CRT — extend ArenaCrate in Multiplayer/ArenaGameplay.cs and its existing server NetworkList. Replace Active as a writable flag with one lifecycle state. Include identity, carrier, team, value, position and deadlines. Keep Carrying as a query. Centralize Pickup, Release, completion and absent-player cleanup. Arena starts with six homes, three per side. Q, hit and respawn return to base. Sabotage must create a fresh identity when restoring supply. Test two claims, one carrier, disconnect during work and reset.
2. SPA — add reusable map anchors and validated selection over author-provided points. Exclude geometry, bases, zones, occupied and out-of-bounds locations. Retry an empty set. Keep world and drop deadlines on server time, paused for held and locked states. Test spacing and caps.
3. SUB — extend server workTargets, CanReach and WorkProgress with a locked zone and crate ID. Replicate active zone, deadline, submissions and points. Finish a valid lock across rotation. Test repeated delivery, cancellation, stale IDs and reset. Keep Completed for Arena only.
4. SNC — extend NetworkPlayer input and ServerPunch, route through the same crate transitions. Revalidate both players and expected ID at completion. Test contention, range, stun, cooldown and lost target. Preserve existing gaze modifiers.
5. CLR — apply fixed team colors, own pickup, atomic conversion on theft and team submission. Verify conversion reaches UI and remote visuals. Test full timed match and reset.
6. WAR — use neutral values with a finite ledger. Unissued + live + submitted + retired must equal initial supply. Test final item, exhaustion, theft and draw. No sabotage replenishment in this mode.
7. TEAM — configure match through TeamLobby and a shared settings asset. SessionRules caps at four, TeamLobby.HasTeamSpace at two, Relay requests three guests, SpawnPosition has two offsets and GazeState serializes only three targets. Update all together with bots, menu and protocol. Test exact 2v2 and 3v3 populations, fifth gaze target and distinct spawns.
8. MAP — reuse TeamReady platforms, ramps and cover with explicit bounds, spawn, recovery, crate and zone references. Test Crossfire 2v2, Skybreak 3v3 and Factory at both sizes for routes, occlusion, falls, bot navigation and fairness.
9. UI — adapt GameUI, HudArt, GameSettings, ObjectiveGuidance, Minimap, NetworkPlayer and ArenaGameplay.OnGUI/results. Read replicated scores, time, objective, cooldown and supply. Verify names, colors, readability, rematch and menu.
10. QA — run both new modes across the four map/size pairs, plus classic regression. Include all IMPLEMENTATION section 15 cases, multiplayer convergence, repeated resets and profiling.
11. Build — use development players for probes and a separate clean release player for launch and match verification. ProjectSetup.Build uses BuildOptions.None, which excludes development probes. Keep existing editor setup utilities out of runtime. Retire no existing mode or manager.

## Baseline risks

ArenaGameplay.FixedUpdate can keep processing players after a winner is set in the same tick. Verify final score immutability. A departed carrier returns its crate but workTargets cleanup needs checking. The legacy GazeProbe expects free work progression while NetworkPlayer only runs that harness without ArenaGameplay. Validate gaze using a real objective as well. These are source findings, not confirmed new gameplay regressions.

## Rollback and evidence

Builds/Audit57b7748 holds the pre-edit source, project settings, packages, tools, docs and archived Windows player. SHA-256 comparisons passed on 847 files. Restore to a fresh directory with the same Unity version. The snapshot includes six pre-existing dirty settings files that a checkout of HEAD alone would miss. Builds/Verification57b7748 is disposable verification space with separate Logs. Neither folder is tracked by Git.
