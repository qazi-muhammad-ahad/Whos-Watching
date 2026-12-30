# Phase 1 · Crate lifecycle and ownership

## Authority and identity

ArenaGameplay owns the server-written NetworkList of ArenaCrate values. The list index is a presentation slot. The positive Id identifies the item for the lifetime of the session. ResetRound rebuilds the supply with new IDs. Sabotage occupies a consumed slot with a new item. Team, value, state, world position and carrier travel together in a single replicated entry. Visual transforms do not own gameplay state.

Arena starts with its serialized CrateHomes, CrateTeams and ArenaCratePoints. The existing six slots, one-item carry limit, sequential checkpoint placements, sabotage, crown and overtime remain. TeamLobby gates play. SessionRules now rejects peers using the previous network format. Rebuild all clients with protocol whos-watching/lan/11-crate-lifecycle.

## Transitions

| From | Event | To | Carrier |
| --- | --- | --- | --- |
| Spawned or Dropped | Server validates live player, input, range, facing, sight, team, free hands and availability | Carried | PlayerKey |
| Carried | Valid placement begins | Submitting | Unchanged |
| Submitting | Work interrupted without loss | Carried | Unchanged |
| Submitting | Work completed | Submitted | None |
| Carried or Submitting | Q, punch, fall, respawn, lost player, bot removal or round end | Dropped | None |
| Spawned or Dropped | Expiration request | Expired | None |

Only a world item can expire. Expiration scheduling belongs to Phase 2. Submitted and Expired are terminal. Network object ID zero is valid. The sentinel for no carrier is ulong.MaxValue. A default record with ID zero is inactive.

## Integration and tests

- Multiplayer/ArenaCrate.cs contains the replicated value and transition checks. ArenaGameplay.cs performs server validation, commits changes and resolves departed carriers. In Arena a drop always returns the same item to its authored home. The server stops checkpoint processing once a winner is declared.
- Multiplayer/Bots/BotBrain.cs, Multiplayer/ObjectiveGuidance.cs and Player/NetworkPlayer.cs use the current item position and availability. SessionRules.cs controls protocol compatibility.
- Gaze/GazeProbe.cs refreshes supply after moving its test station. Multiplayer/ArenaProbe.cs covers valid placement and sabotage, repeat pickup, returns, identities, interruption and carrier recovery. Tests/EditMode/CrateLifecycleTests.cs covers transition and terminal-state failures.
- Build Windows probes, then run Tools/ArenaSmoke.ps1 and Tools/ArenaSmoke.ps1 -Ownership separately. Use Tools/GazeSmoke.ps1 -Players 4, Tools/Smoke.ps1 -Players 4 and Tools/JumpSmoke.ps1 for movement, work, visibility, population and collision regressions. Test runs share the same local port.

## Acceptance evidence

Unity EditMode 111 passed, zero failed or skipped. ArenaSmoke passed 32 server checks and client replication. The separate -Ownership run passed 11 server checks plus a client confirmation before the actual disconnect. Both players met eligibility in the same server tick, only one won, and respawn, punch and disconnect released the same item. Four-player gaze, movement and admission smoke and the two-peer jump suite passed. The ownership run used a rebuild with the additional opt-in test case. No production logic changed between these two development builds.

The checkpoint is Builds/Phase1-57b7748. Preserve the earlier Phase0 player for rollback. Both ends of a current session must use the updated development build. This phase does not enable either new mode.
