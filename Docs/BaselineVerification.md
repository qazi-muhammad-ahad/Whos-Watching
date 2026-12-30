# Windows baseline verification • 25 December 2026

**Phase 0 passed after retesting.** The owner requires every baseline probe to pass before crate implementation. See [the audit](ExpansionAudit.md) for the integration map, risks, approved design choices and rollback point.

## Reproduction

Use Unity 6000.6.0f1 on Windows with the existing packages. Keep only Arena.unity enabled. In an open Editor, use Who's Watching → Build Windows probes. With the project closed, the equivalent command is below. Run from the repository root. The six suites share a transport port, so run them sequentially.

```powershell
$unity = 'C:\Program Files\Unity\Hub\Editor\6000.6.0f1\Editor\Unity.exe'
./Tools/Unity.ps1 -UnityEditor $unity -Action Test
./Tools/Unity.ps1 -UnityEditor $unity -Action BuildProbes
./Tools/Baseline.ps1
```

BuildProbes targets Builds/Development/WhosWatching.exe. The release command uses -Action Build and outputs Builds/Windows/WhosWatching.exe. Run the release executable normally for menu testing. The -batchmode switch requests a dedicated server outside a probe. Explicitly verify normal startup, dedicated startup, LAN and Relay separately. Do not ship a development player.

## Initial evidence

The archived Unity 6000.3.23f1 player passed Arena and two-player smoke. It failed jump, four-player gaze and two-player screen gaze. Its logs are in Builds/Verification57b7748/Logs. The old output directory was preserved as Builds/PreAuditWindows57b7748.

The original 6000.6.0f1 Windows build succeeded through ProjectSetup.Build. Its windowed process remained alive for 12 seconds without a logged exception. Graphics warnings included stripped post-processing shaders. A headless launch attempted dedicated startup in Awake and generated repeated Netcode null references. The release binary predates the startup repair. It is not a release candidate.

The first 6000.6.0f1 development build is in Builds/Probes. Raw results are preserved in Builds/Verification57b7748/InitialRun. These results predate the last gaze, appearance and loopback edits.

| Run | Result | Observations |
| --- | --- | --- |
| Smoke 2 | Pass | Movement, stale input, incompatible token |
| Smoke 4 | Pass | All four peers, capacity rejection, incompatible token |
| Jump | Pass | Both masks 127. Host peak 1.333, ceiling peak 0.620. Client peak 1.287, ceiling peak 0.501 |
| Arena | Pass | 24 host checks and replicated client timeout. Includes placement, sabotage, fall/release, knockback, crown, reset, regulation and overtime |
| Gaze 2 | Fail | Host mask 507 of 1023. Work and both movement checks passed |
| Gaze 4 | Fail | Host mask 123 of 1023. Work passed, movement mask 1 of 3 |
| Screen gaze 2 | Fail | Host mask 262131 of 262143. Stages 2 and 3 failed |
| Screen gaze 4 | Fail | Host mask 262129 of 262143. Stages 1–3 failed |
| Appearance | Fail | Null renderer in CheckVisuals. Host mask 5822 of 16383 |

## Changes under verification

- Editor/ProjectSetup.cs, Tools/Unity.ps1 and all six Tools/*Smoke.ps1 runners separate development and release output. Tools/Baseline.ps1 aggregates failures across nine runs.
- Multiplayer/NetworkGameManager.cs defers dedicated startup until Start and leaves opt-in development probe roles to their installers. Probe hosts bind to loopback. Normal LAN hosts retain their existing bind address.
- Multiplayer/JumpProbe.cs places both players under the ceiling after StartGame respawns them.
- Gaze/GazeProbe.cs uses an isolated pad and the actual Arena placement path. It and Gaze/ScreenGazeProbe.cs assign teams before teleporting because TeamChanged triggers a respawn.
- Multiplayer/AppearanceProbe.cs checks renderer slots owned by the active TeamTint and requires validated map tints for both sides. Removed or nested bindings follow the same ownership rule as TeamTint.ApplyCached.
- The supplied TASKS.md, PHASES.md and IMPLEMENTATION.md are tracked at the project root. Docs/ExpansionAudit.md and this report record the baseline. Gameplay feature work remains pending.

The latest development, release and Editor sources compiled with the installed Unity Roslyn compiler and project-generated response files. PowerShell parsing passed. These checks do not run Unity post-processing or replace player and EditMode tests. Before advancing, rebuild and run all nine cases, review logs for exceptions, verify dedicated startup and archive the passing build.

## Additional checks

- A reflection runner using the Unity-built EditMode assembly and bundled Mono executed 69 managed cases with zero failures. SessionRules 13, GazeRules 13, Arena 4, Bot 12, TeamName 15 and Hud 12. This subset excludes scene loading and native rotation calls. Runner and log are in Builds/Verification57b7748.
- A dedicated launch of the first development build after moving startup to Start accepted two local clients without the original exception. Both clients saw the population and reported no movement. Their smoke check failed because the ordinary dedicated server stayed in the lobby, with no host-side SmokeProbe or match start. This experiment only confirmed connection and startup. A full dedicated match remains unverified.
- The first isolated EditMode attempt failed during licensing and package cache access. A second run used a local UPM cache and the existing project package cache. See Builds/Verification57b7748/Logs/FirstTest.log and Test.log.
- Windows Security displayed a network access prompt over the live Editor. No firewall access was granted. The final probe-host code binds only to local loopback.

The second isolated run resolved the local package list but Unity could not reconnect to the licensing client and package dependency requests to packages.unity.com failed with EACCES. The batch process reported exit code 1 before any EditMode result. No packages or system network settings were changed. A working snapshot of source changes, tools and reports is under Builds/Verification57b7748/Phase0Progress. This is an interim checkpoint only.

## Retest from the open 6000.6.0f1 Editor

The Windows prompt cleared. The Editor completed both builds without requiring a package change. The clean Windows release ran for 14 seconds with no logged exception. The development build ran the probes using loopback.

Run the full project tests in the open Editor with Who's Watching → Run project EditMode tests. The new Tests/EditMode/ProjectTestRun.cs command saves Logs/EditMode.xml. The GameSettingsTests fixture preserves preferences instead of calling DeleteAll. All 106 project tests passed with zero failures or skips.

Tools/Baseline.ps1 passed Smoke, Gaze and ScreenGaze with two and four players each. Gaze reported 1023/1023 with work and movement checks passing. ScreenGaze reported 262143/262143 on all six peer runs. Jump passed both peers with mask 127.

Arena passed 24 server checks and client replication. The first appearance retest failed after stage 13 when shutdown raced client completion. After changing only AppearanceProbe to wait for the final peers to leave, the rebuilt appearance suite passed all four peers (16383, 127 on the intentionally departing client, 16383, 16383). All nine required baseline scenarios have passed across these two runs. The EditMode rerun remained at 106/106.

The verified source and release player, final development player and per-peer logs are under Builds/Phase0-57b7748. Initial comparison covered 1,147 files. The updated development directory was checked again across 357 files. The standalone server experiment above remains a separate limitation for dedicated play. Real LAN and Relay play on separate machines were not verified.
