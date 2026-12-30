# WHO'S WATCHING? --- Technical Implementation Plan

**Project:** Who's Watching?\
**Engine:** Unity\
**Document purpose:** Explain how the requested gameplay improvements
should be implemented and integrated into the existing game.\
**Implementation principle:** Extend the current project; do not rebuild
or duplicate systems without first auditing what already exists.

------------------------------------------------------------------------

## 1. Goals and existing gameplay to preserve

The current game foundation includes: - Red and Blue teams. - Players
collecting and stacking crates in their designated areas. - Crate pickup
and delivery/stacking behaviour. - Punching opponents and knocking them
off the platform. - Respawning players at their team base. - A
visibility mechanic: being seen applies a disadvantage to the observed
player while the observer receives an advantage.

The expansion adds: - Crate lifetime timers. - Random crate spawn
locations. - Random submission locations. - Crate snatching. - Shared
neutral/common crates. - Two distinct game modes. - 2v2 and 3v3 team
configurations. - New maps. - Match HUD, scoring, and results
integration.

Do not remove the existing visibility mechanic or combat identity to
make room for the new features.

## 2. Core game mode specifications

### 2.1 Color Rush

**Objective:** Collect and submit team-coloured crates to earn points.

-   Red crates and Blue crates are spawned through the shared crate
    spawner.
-   A team initially collects crates matching its colour.
-   Submission points rotate between configured map locations.
-   Players can contest opponents through the existing punch system and
    the new snatching mechanic.
-   If an enemy steals a coloured crate, ownership transfers to the
    stealing team. The crate's visual/team identity must be updated to
    match the new ownership so that it cannot remain logically Red while
    being scored as Blue.
-   Each valid submission scores according to the configured Color Rush
    scoring rule.
-   The team with the highest score at match end wins.

**Recommended initial scoring:** one point per submitted crate. Keep the
scoring rule configurable.

### 2.2 Crate Wars

**Objective:** Contest a finite supply of neutral crates and submit them
for points.

-   All common crates spawn neutral.
-   Either team can collect any available common crate.
-   The total number of crates available in the match/round is capped.
-   Common crates may have different point values.
-   Players can snatch carried crates from opponents.
-   A successful submission awards that crate's point value exactly
    once.
-   A submitted crate is removed from the active supply.
-   When the supply is exhausted, no extra crates should appear unless a
    new supply round is explicitly configured.
-   The team with the highest total submission points at match end wins.

**Important distinction:** Snatching changes the carrier, not the total
number of crates in the supply.

## 3. Shared technical architecture

Use shared systems configured by the selected game mode. Do not build
two independent crate implementations.

### 3.1 Logical systems

The following are proposed responsibilities. During Phase 0, map these
to existing classes and reuse/extend them where appropriate.

  System                Responsibility
  --------------------- --------------------------------------------------
  Game/match manager    Match lifecycle, start/end/reset
  Match configuration   Selected mode, map, team size, timer, rules
  Game mode manager     Initializes the chosen mode's rules
  Team manager          Team assignment, team identity, team spawn
  Map manager           Registers map spawn points and submission points
  Crate manager         Tracks active crates and their lifecycle
  Crate spawner         Chooses and validates spawn locations
  Crate controller      Individual crate behaviour and presentation
  Crate ownership       Tracks current carrier and ownership
  Snatching system      Validates and executes crate transfer
  Submission manager    Chooses and rotates active submission zones
  Submission zone       Detects and validates submission interactions
  Scoring manager       Awards and records team points
  Timer service         Match, crate, and zone timers
  UI/HUD controller     Displays current match information
  Results controller    Displays final score and winner

Avoid creating a new manager if the current project already has an
equivalent manager with suitable responsibilities.

### 3.2 Configuration-driven design

Store tuneable values in ScriptableObjects or the project's existing
configuration pattern.

Suggested configuration groups: - `MatchConfig`: mode, map, team size,
match duration. - `CrateConfig`: crate type, point value, lifetime,
carry settings. - `SpawnConfig`: active crate cap, minimum spacing,
allowed spawn groups. - `SubmissionConfig`: zone duration, transition
behaviour, eligible crate/team rules. - `SnatchConfig`: range,
interaction duration, cooldown, interruption rules. - `TeamConfig`: team
IDs, colours, spawn assignments. - `MapConfig`: spawn points, submission
points, boundaries, supported team sizes.

Do not scatter balancing values across unrelated scripts.

## 4. Crate lifecycle and ownership

### 4.1 Required states

A crate should have one authoritative state at a time:

1.  **Spawned** --- exists in the world and can be collected.
2.  **Carried** --- attached to one valid carrier.
3.  **Dropped** --- in the world and available for pickup, subject to
    rules.
4.  **Submitting** --- a valid submission interaction is in progress.
5.  **Submitted** --- successfully scored and no longer available.
6.  **Expired** --- lifetime ended and crate is removed/returned
    according to mode rules.

### 4.2 State transitions

-   Spawned → Carried: successful pickup.
-   Carried → Dropped: manual drop, punch, fall, or configured
    interruption.
-   Dropped → Carried: successful pickup.
-   Carried → Carried: successful snatch; carrier changes atomically.
-   Carried → Submitting: valid submission starts.
-   Submitting → Submitted: submission completes and score is awarded.
-   Spawned/Dropped → Expired: applicable lifetime ends.

Submitted and Expired crates must not return to an active state unless
an explicit new round creates a new crate instance/identity.

### 4.3 Ownership invariants

-   One crate can have no more than one carrier.
-   A player can carry no more than the configured carry limit;
    recommended initial limit is one.
-   Pickup and snatch must validate the current crate state before
    changing ownership.
-   A crate can be scored only once.
-   A crate cannot be picked up while submitting or after submission.
-   On carrier death, fall, disconnect, or respawn, resolve the crate
    using one documented rule.
-   Clear parent/attachment references when ownership ends.
-   Avoid relying only on visual parenting to represent ownership; keep
    explicit logical ownership data.

### 4.4 Recommended lifecycle handling

When a player is punched or falls: 1. Ask the crate ownership system
whether the player is carrying a crate. 2. Resolve the crate according
to the selected rule (normally drop at a safe valid position). 3. Clear
the carrier reference. 4. Update crate state and presentation. 5.
Continue the existing player knockback/respawn flow.

Do not let the player respawn while retaining a stale crate reference.

## 5. Random crate spawning

### 5.1 Spawn-point setup

Each map should expose a configured collection of crate spawn points.
Avoid finding spawn positions through hardcoded scene object names at
runtime.

### 5.2 Selection and validation

For each spawn request: 1. Build the eligible spawn-point set. 2.
Exclude disabled or occupied points. 3. Exclude points inside protected
team spawn areas. 4. Exclude points inside submission zones. 5. Exclude
points blocked by geometry or outside valid navigation/playable
boundaries. 6. Enforce minimum spacing from other active crates. 7.
Select randomly from the remaining eligible points. 8. Spawn and
register the crate. 9. Mark the point unavailable until the crate is no
longer occupying it.

If no valid point exists, do not force a bad spawn. Retry later or
report that no valid location is currently available.

### 5.3 Mode-specific spawn policy

**Color Rush** - Spawn configured team-coloured crate types. - Maintain
configurable per-team and total active crate limits. - Keep access
reasonably balanced between teams.

**Crate Wars** - Spawn neutral common crates. - Enforce a strict finite
supply cap. - Track remaining supply separately from currently active
crates and submitted crates. - Do not accidentally replenish submitted
crates.

### 5.4 Crate lifetime

Use a configurable lifetime for uncollected crates.

Recommended initial design: - Uncollected crate: lifetime countdown
begins at spawn. - Carried crate: original world-spawn lifetime pauses
or is disabled. - Dropped crate: use a separately configurable
dropped-crate lifetime. - Submitting crate: protected from expiration
while a valid submission is locked. - Submitted/expired crate: removed
from active tracking.

The actual durations should be tuned during playtesting, not embedded as
fixed assumptions.

## 6. Random submission locations

### 6.1 Map setup

Each map should provide multiple submission points. Every point needs: -
Unique identifier. - Valid trigger/interaction volume. - Active/inactive
presentation. - Eligibility settings if mode-specific. - Reference to
the map configuration.

### 6.2 Zone selection

At match start: 1. Load valid submission points for the selected map. 2.
Select one eligible point. 3. Activate it and notify the UI. 4. Start
the configured zone timer. 5. When the timer expires, deactivate the old
point and select another eligible point. 6. Avoid selecting the same
point consecutively where possible.

### 6.3 Transition safety

A submission already validated and locked when the zone timer expires
should follow one consistent rule. Recommended initial rule: allow that
locked submission to complete, while preventing new submissions at the
old zone. Do not allow a crate to score twice or submit at two zones.

Both teams should have a fair opportunity to use active submission
points. If a mode uses team-specific zones, that policy must be
explicitly configured and shown in the HUD.

## 7. Crate snatching

### 7.1 Proposed interaction

A player approaches an opponent carrying a crate and performs the snatch
action.

Suggested initial tuning values for playtesting: - Interaction range:
approximately 2 Unity units. - Interaction duration: approximately 0.8
seconds. - Successful snatch cooldown: approximately 3 seconds. - Failed
attempt cooldown: approximately 1 second. - Carry limit: one crate per
player.

These are starting values only and must be validated against the
existing movement scale and combat timing.

### 7.2 Eligibility checks

A snatch should validate: - Target is a valid opposing player. - Target
is carrying a crate. - Snatcher is not already carrying a crate. -
Snatcher is alive and not respawning/stunned. - Distance is within
configured range. - Snatch is not on cooldown. - Crate is in the Carried
state. - Crate is not submitting or submitted. - Any required
line-of-sight or facing rule is satisfied, if selected.

Teammate snatching should be disabled initially unless playtesting
establishes a reason to enable it.

### 7.3 Successful transfer

A successful transfer must be atomic: 1. Revalidate target and crate. 2.
Lock the transfer so another interaction cannot claim the same crate. 3.
Detach crate from the previous carrier. 4. Clear the previous carrier
reference. 5. Assign the new carrier. 6. Update mode-specific
ownership/team identity. 7. Attach the crate to the new carrier. 8.
Update visuals and feedback. 9. Release the transfer lock.

If any validation fails, no ownership change should occur.

### 7.4 Interruptions

Define and consistently implement interruption conditions, such as: -
Snatcher moves out of range. - Snatcher is punched/stunned. - Target no
longer carries the crate. - Target or snatcher becomes invalid. - Match
ends or scene resets.

## 8. Punching, visibility, and respawn integration

The existing mechanics must remain compatible.

### Punching

-   If a carried-crate player is punched, apply the agreed crate drop
    rule.
-   A punch must not duplicate or destroy a crate unintentionally.
-   A snatch in progress should be interrupted if the relevant player is
    stunned by a punch.

### Visibility mechanic

-   Preserve existing spotted-player disadvantage and observer
    advantage.
-   Do not make being spotted automatically cancel snatching unless
    explicitly designed.
-   Ensure carry and snatch actions do not bypass or disable the
    existing visibility effects.
-   Test the mechanic with both teams, all supported player counts, and
    new maps.

### Respawn

-   Resolve carried crate before player object is reset or teleported.
-   Clear all interaction and ownership references.
-   Restore player state through the existing respawn flow.
-   Confirm the crate is in a valid world state after respawn.

## 9. Scoring and victory conditions

### Color Rush

Recommended default: - One point per valid submitted crate. - Score is
credited to the submitting team's score. - Stolen crate ownership must
be resolved before submission. - Highest score at match end wins.

### Crate Wars

-   Each common crate has a configured point value.
-   Successful submission awards that value once.
-   Score is credited to the submitting team.
-   Highest total submission points at match end wins.

### Shared scoring safeguards

-   Use a unique crate ID and submission state to prevent duplicate
    scoring.
-   Score changes should be processed by the authoritative game logic.
-   UI should display the result of the scoring system rather than
    independently calculate score.
-   Define tie behaviour. Recommended initial behaviour: a draw, with
    overtime considered as a later option.

## 10. Match and team configuration

A single match configuration should define: - Game mode. - Map. - Team
size (2v2 or 3v3). - Match duration. - Active crate limits. - Crate
lifetimes. - Submission zone duration. - Snatch tuning. - Scoring
rules. - Common crate supply and point values, where applicable.

Team management should handle: - Team assignment and balancing. - Team
identity/colour. - Player spawn points. - Respawn routing. - Supported
player count validation.

Avoid writing separate gameplay scripts for 2v2 and 3v3. The same
systems should work from configuration.

## 11. Map implementation requirements

### The Crossfire --- 2v2

-   Compact, symmetrical layout.
-   Central contest area.
-   Multiple bridges/routes.
-   Balanced team access.
-   Multiple valid crate and submission locations.

### Skybreak --- 3v3

-   Multiple floating islands.
-   Elevation differences.
-   Narrow connections and alternate routes.
-   Enough space for six players to contest crates.
-   Safe and clearly defined fall boundaries.

### The Factory --- 2v2 and 3v3

-   Industrial platform layout.
-   Ramps, obstacles, and alternate paths.
-   Multiple contest areas.
-   Enough spawn and submission locations for both team sizes.

Every map must expose the same logical references: player spawns, crate
spawns, submission points, boundaries, and respawn destinations.
Gameplay systems should not depend on map-specific object names or
hierarchy paths.

## 12. UI/UX requirements

The in-match HUD should show: - Red and Blue team scores. - Match
countdown. - Active submission location. - Submission-zone countdown. -
Crate lifetime feedback where useful. - Remaining common-crate supply in
Crate Wars. - Snatch prompt/cooldown feedback. - Mode identity.

The results screen should show: - Winning team or draw. - Final
scores. - Submitted crate count. - Total points where applicable. -
Selected map and mode. - Rematch/return flow using the project's
existing menu architecture.

Keep the HUD readable and consistent with the existing visual direction.

## 13. Multiplayer and authority considerations

First identify whether the current project is: - Local multiplayer. -
Host-authoritative networking. - Dedicated-server networking. - Another
architecture.

Do not introduce or migrate networking frameworks as part of this work
without explicit approval.

If the project is networked: - Crate spawn/despawn must be
authoritative. - Pickup and snatching must be validated by the
authority. - Carrier ownership must be synchronized. - Submission and
score awards must be authoritative. - Match timer and zone rotation must
have one source of truth. - Clients must not independently award points
or create authoritative crates.

If the project is local-only, keep the architecture compatible with the
existing local input/player setup and do not add unnecessary networking
infrastructure.

## 14. Integration and regression requirements

Before changing a system, record: - Existing script/class. - Existing
prefab(s). - Existing scene(s). - Current responsibility. - Proposed
change. - Dependencies. - Regression tests.

For every new feature, decide whether to reuse, extend, or create.
Avoid: - Duplicate GameManagers or TeamManagers. - Multiple competing
crate ownership sources. - Multiple independent score counters. - Timers
that destroy crates without checking lifecycle state. - Scene-specific
hardcoded references that break on map changes. - UI code that
independently changes gameplay state.

After each phase, test the existing movement, visibility, punching,
respawning, and crate stacking loop.

## 15. Required edge-case tests

-   Two players attempt to pick up the same crate simultaneously.
-   Two players attempt to snatch the same crate simultaneously.
-   A player is punched during a snatch.
-   A carrier falls or respawns.
-   A carrier disconnects, if supported.
-   A crate expires near a submission zone.
-   A zone rotates while a crate is being submitted.
-   A crate is submitted twice.
-   A submitted crate is targeted by pickup/snatch.
-   Common crate supply reaches zero.
-   A map has no currently eligible spawn point.
-   Match ends while a player carries a crate.
-   Match resets while a submission is in progress.
-   Players join/leave during setup, where supported.
-   All supported modes/maps/team sizes are tested.

## 16. Suggested initial tuning values

These are test defaults, not final balance decisions:

  Setting                                   Initial test value
  ----------------------------- ------------------------------
  Match duration                                   300 seconds
  Uncollected crate lifetime                        60 seconds
  Submission zone duration                          45 seconds
  Snatch range                                   2 Unity units
  Snatch interaction duration                      0.8 seconds
  Snatch cooldown                                    3 seconds
  Carry limit                               1 crate per player
  Color Rush crate score                               1 point
  Crate Wars common supply        Start testing with 12 crates
  Common crate values                       1, 3, and 5 points

All values must be exposed through configuration and balanced through
testing.

## 17. Implementation acceptance criteria

The expansion is ready for release only when: - Both game modes can be
selected and completed. - Random spawning respects map and mode
constraints. - Crate timers cannot destroy carried or locked-submission
crates. - Submission zones rotate safely. - Snatching cannot duplicate
crate ownership. - Scoring is awarded exactly once. - Crate Wars supply
remains finite. - 2v2 and 3v3 work through configuration. - All three
maps expose valid spawn and submission points. - Existing visibility,
punching, respawning, and crate stacking remain functional. - The
supported configuration test matrix passes. - A clean final build runs
outside the Unity Editor.

------------------------------------------------------------------------

> ## Important working rule
>
> Start with the audit and report your findings before making broad code
> changes. Then implement the smallest safe vertical slice, test it, and
> continue phase by phase. Do not attempt to implement every feature in
> one large unverified code change.
>
> **The final result must be an upgraded version of the existing Who's
> Watching? Unity project, with all new features integrated into its
> existing builds and code---not a disconnected prototype.**