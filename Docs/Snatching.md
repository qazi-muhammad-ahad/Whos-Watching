# Phase 4 | Snatching and combat

## Approved rules

The existing NetworkPlayer input RPC carries held R. Only a fresh server-accepted input can start or maintain an attempt. The server selects the nearest eligible enemy, remembers their crate ID and slot, and checks the same target until success or interruption. A team change, dropped item, submission lock, lost line of sight, stale input, leaving range, punch on the snatcher, knockback or respawn prevents completion. Gaze modifiers remain active. Match reset clears all attempts and cooldowns.

The initial test configuration uses two units of range, a 0.8 second hold, three seconds after success and one second after interruption. Server time drives progress and cooldown. The test player displays a prompt, progress and result, plays the pickup cue and updates the existing TeamTint. Classic Arena ignores R.

The project owner approved Facing and RebalanceOnSpawn. The Arena scene and component defaults use both. Hold R for 0.8 seconds within two units while facing the carrier with a clear line of sight. The six-crate ceiling survives a theft. A 4–2 split is allowed, and replacements favor the smaller color.

- SnatchSight.Facing requires the existing punch cone and unobstructed sight. AnyDirection uses unobstructed sight alone.
- TheftLimit.Strict refuses a transfer above the configured color limit. RebalanceOnSpawn allows 4–2 after a theft and favors the smaller color on refill. Neither option changes total supply.

## Integration

Created ArenaGameplay.Snatch.cs and metadata. Modified ArenaGameplay, ArenaCrate, NetworkPlayer, SessionRules, ArenaProbe, CrateLifecycleTests, Tools/ArenaSmoke.ps1 and TASKS.md. An accepted transfer mutates one slot without a world drop. Expected carrier, opposing teams, crate identity and carried state are checked before commit. Neutral items retain value and identity. The existing gaze registry supplies player references, and the original server punch and respawn code still handle drops.

## Checks

Unity EditMode passed 118 cases. The two new transfer cases exercise stale identities, friendly attempts, locked items, contention and preservation of value. Use Tools/ArenaSmoke.ps1 -Snatch for the Windows host and client checks.
## Phase 4 testing checkpoint

The Windows development build passed snatch (18 host checks plus client replication) and submission (16 plus replication). The snatch probe ran both color policies, facing rejection, wall obstruction with facing disabled, an unobstructed rear attempt, release, punch, range loss, cooldown, conversion, respawn and reset. The initial gameplay build also passed supply (13), ownership (11), classic Arena (32), four-player gaze and movement, admission, stale input and two-player jump. The final changes only affected the probe and HUD. ObjectiveGuidance and NetworkPlayer now suppress classic crown and inactive checkpoint hints for points play and recognize neutral crates. Headless checks do not validate final HUD appearance or audio. No new standalone release has been exported.

Builds/Phase4-Testing-57b7748 includes source, development player and results. This was the pre-approval snapshot. The final verification below supersedes it.

## Phase 4 approved checkpoint

SNC-01 through SNC-06 passed. The first production check found the scene did not load the component defaults. Saved explicit settings in Arena.unity, updated the component defaults and extended ArenaProbe. The rebuilt player verified Facing, RebalanceOnSpawn, 0.8 seconds and two units, a 4–2 split and a smaller-color refill at six. Unity passed 118 EditMode cases. Host/client passed snatching (22), scoring (16), timed supply (13), ownership (11), classic Arena (32), gaze, movement, admission, stale input and jump. Visual and audio quality remain for later review. Builds/Phase4-57b7748 has the verified development player, source and logs. Color Rush follows.
