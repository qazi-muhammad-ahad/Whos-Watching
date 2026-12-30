# Phase 2 · Timed supply

## Configuration and authority

Classic Arena retains its authored homes, return rules, sabotage replenishment and untimed crates. The new modes share the server-side supply path in ArenaGameplay.Supply.cs. ArenaGameplay.RandomSupply gates the path while the mode selectors are developed. Only the development supply probe activates it at this phase.

The Arena scene's Supply field contains 18 world-space candidates and a playable Bounds volume. Each map supplies its own points and bounds. CrateSpawnLayout accepts points with collision-free volume and a supporting floor beneath the center and four corners. It excludes disabled points, protected bases, all submission locations, occupied points and nearby players. Random selection samples uniformly from eligible candidates. No eligible candidate means no spawn until the next retry.

The scene's initial values are a six-item cap, three per team, two units of separation, four units from each base, three units from all zones, and a one-second retry. The 60-second world clock and independent 60-second drop clock are provisional and separately editable. Server time controls both. ArenaCrate serializes its expiry deadline. Claims reject a due item, cancel the deadline on pickup and leave it disabled through submission. Inactive slots can only be reused with a fresh identity. The count includes held and locked items. SessionRules distinguishes the new wire format.

## Confirmed rules for new modes

- Drop at the last safe grounded position. Revalidate the floor, play area, spacing and hazards before releasing. Fall back to a valid spawn location. A crate with no recoverable ground is treated as lost. Lost or expired Crate Wars items retire permanently.
- Hold E for three seconds at neutral gaze. Maintain the original zone for an already locked interaction after rotation.
- End Crate Wars immediately when both live and unissued counts reach zero.

## Integration and acceptance

- ArenaGameplay, ArenaCrate, CrateSpawnLayout, SessionRules, BotBrain and ObjectiveGuidance read the live replicated slot data. Classic Arena uses the same visual list.
- CrateSpawnTests exercises the real map, 20 random full supplies, disabled points, obstructions, bounds, missing floor, base and zone exclusion, spacing, retry and ownership-safe clocks. The first geometry check found just four eligible points. The revised scene uses supported locations measured in the Editor.
- Build Windows probes and run Tools/ArenaSmoke.ps1 -Supply for the short-deadline network case. It temporarily configures four total items, two per team, two seconds in the world and one second dropped. The client confirms replicated supply and expiry. These test values are not saved to the scene.

## Phase 2 results

Unity 6000.6.0f1 passed 114 EditMode cases with no skips. The supply probe passed 13 host checks and client replication. Ownership passed 11 host checks and client disconnect. Arena passed 32 host checks and the client result. Four-player gaze, movement, admission and stale-input checks and two-peer jump passed. A development build, logs and source snapshot are preserved in Builds/Phase2-57b7748. All 134 selected source, scene, tool, documentation and runtime hashes matched. Later mode and map integration still require end-to-end tests.
