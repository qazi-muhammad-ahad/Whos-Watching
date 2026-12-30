# WHO'S WATCHING? --- Development Phases & Milestones

**Project:** Who's Watching?\
**Document purpose:** Define the implementation sequence, phase
dependencies, milestone gates, and exit criteria for the gameplay
expansion.

## 1. Project objective

Upgrade the existing Unity game without replacing its foundation.
Preserve the existing Red-vs-Blue team identity, crate
collection/stacking, punching, respawning, movement, and
visibility-based slow/boost mechanic.

Add: - Timed crates and randomized crate spawning. - Randomized
submission locations. - A crate snatching mechanic. - Two distinct game
modes: Color Rush and Crate Wars. - A limited neutral/common-crate
supply in Crate Wars. - Submission-point scoring. - 2v2 and 3v3 team
configurations. - New maps designed for those configurations. -
Integrated HUD, match results, testing, and release processes.

## 2. Phase overview

  ------------------------------------------------------------------------------
  Phase             Name              Main result         Gate
  ----------------- ----------------- ------------------- ----------------------
  0                 Existing Project  Verified            Baseline build and
                    Audit             understanding of    integration map
                                      current Unity       approved
                                      project             

  1                 Shared Crate      Reliable crate      Pickup/drop/stacking
                    Foundation        lifecycle and       regression tests pass
                                      ownership           

  2                 Spawning and      Random crate spawn  Spawn validation and
                    Timers            and lifetime        timer tests pass
                                      behaviour           

  3                 Submission and    Rotating submission A crate scores once
                    Scoring           points and reliable and only once
                                      scoring             

  4                 Snatching and     Players can contest Ownership transfer and
                    Combat            carried crates      punch/respawn tests
                    Integration                           pass

  5                 Color Rush        Complete            Full match loop passes
                                      team-coloured crate 
                                      mode                

  6                 Crate Wars        Complete limited    Supply and point
                                      neutral-crate mode  scoring pass

  7                 Team              2v2 and 3v3 match   Correct team
                    Configurations    setup               assignment and
                                                          respawns

  8                 New Maps          Three integrated    Map references and
                                      maps                traversal tests pass

  9                 UI/UX and Polish  Clear match         Players can understand
                                      information and     match state
                                      feedback            

  10                Integration and   Regression-tested   Supported
                    QA                complete project    configuration matrix
                                                          passes

  11                Final Build       Reproducible        Release checklist
                                      release candidate   signed off
  ------------------------------------------------------------------------------

## 3. Detailed phases

### Phase 0 --- Existing Project Audit

**Purpose:** Establish how the current game works before changing it.

**Activities** - Inspect Unity version, packages, scenes, prefabs, and
project structure. - Identify current player controller, teams, crates,
pickup/stacking, punching, visibility, and respawn scripts. - Identify
existing managers and event flows. - Identify networking framework and
authority model, if any. - Record current behaviour and known bugs. -
Create a clean baseline build and backup.

**Deliverables** - Existing architecture and dependency map. -
Script/prefab/scene inventory. - Integration recommendations: reuse,
modify, create, or deprecate. - Baseline build and rollback point.

**Exit criteria:** The team can identify where every relevant existing
mechanic lives and how to integrate new functionality without
duplicating it.

### Phase 1 --- Shared Crate Foundation

**Purpose:** Create one reliable crate system shared by both modes.

**Activities** - Define crate states: Spawned, Carried, Dropped,
Submitting, Submitted, Expired. - Establish unique crate IDs. - Track
each active crate centrally. - Enforce one carrier per crate. -
Integrate pickup, carry, drop, and existing stacking. - Resolve crates
safely when a carrier is punched, falls, respawns, or disconnects.

**Deliverables** - Shared crate lifecycle. - Ownership tracking. -
Integrated pickup/drop behaviour.

**Exit criteria:** Crates cannot be duplicated, multiply carried, or
left attached to invalid player objects. Existing crate gameplay still
works.

### Phase 2 --- Crate Spawning and Timers

**Purpose:** Make crate availability dynamic and configurable.

**Activities** - Register spawn points per map. - Select random eligible
spawn points. - Reject points that are blocked, too close to other
crates, inside bases, or inside submission zones. - Configure crate
lifetime. - Define dropped-crate timer behaviour. - Enforce per-mode
supply limits.

**Deliverables** - Reusable spawn manager. - Configurable crate timer. -
Spawn validation and supply controls.

**Exit criteria:** Crates spawn at valid random locations, expire
safely, and never exceed the configured supply.

### Phase 3 --- Submission Zones and Scoring

**Purpose:** Make delivery routes change during a match and establish
reliable scoring.

**Activities** - Register multiple submission points per map. - Select
an active location according to mode rules. - Rotate zones on a
configurable timer. - Display the active location and countdown. -
Validate crate eligibility and submission state. - Lock a valid
submission during the zone transition according to the chosen transition
rule. - Award points exactly once.

**Deliverables** - Submission manager and zone components. - Zone timer
and transition rules. - Shared scoring service.

**Exit criteria:** Both modes can submit eligible crates and update
scores without duplicate awards or invalid zone states.

### Phase 4 --- Snatching and Combat Integration

**Purpose:** Add direct competition for crates already carried by
opponents.

**Activities** - Define range, interaction duration, cooldown, and
interruption rules. - Add snatch input and eligibility checks. -
Transfer carrier/ownership atomically. - Prevent simultaneous successful
transfers. - Integrate with punching, stun, fall, and respawn. - Add
player feedback.

**Deliverables** - Snatching system. - Configurable snatch rules. -
Integrated combat/crate interactions.

**Exit criteria:** A valid snatch transfers one crate to one new
carrier. Failed or interrupted attempts do not corrupt ownership.

### Phase 5 --- Game Mode 1: Color Rush

**Purpose:** Deliver the team-coloured collection and submission mode.

**Rules** - Red and Blue crates spawn through the shared spawn system. -
Each team initially collects its own colour. - Enemy snatching transfers
the crate to the stealing team; its team ownership/colour must update
consistently. - Submission permissions follow the configured team
rules. - Submitted crates award the mode's configured score. - The
highest-scoring team at match end wins.

**Deliverables** - Color Rush mode configuration. - Team-colour crate
rules. - Scoring and victory conditions.

**Exit criteria:** A complete Color Rush match can start, run, score,
end, and reset.

### Phase 6 --- Game Mode 2: Crate Wars

**Purpose:** Deliver a limited-supply, neutral-crate contest.

**Rules** - Crates are neutral at spawn. - Both teams can contest any
available common crate. - The total crate supply is capped by match
configuration. - Crates can have configurable point values. - Snatching
transfers the carried crate, not the supply count. - A successful
submission awards that crate's points once. - Submitted crates do not
return to the active supply unless a separately configured new supply
round is started. - The winner is determined by total valid submission
points.

**Deliverables** - Crate Wars mode configuration. - Finite common-crate
supply. - Point-value scoring and victory conditions.

**Exit criteria:** The supply cap is never exceeded, and every submitted
crate contributes the correct score exactly once.

### Phase 7 --- Team Configurations

**Purpose:** Support different team sizes through data-driven match
setup.

**Activities** - Centralize mode, map, team size, and rule settings. -
Support 2 players per team. - Support 3 players per team. - Validate
player counts and team assignment. - Configure team spawn and respawn
points. - Handle supported join/leave cases.

**Deliverables** - Match configuration. - 2v2 and 3v3 team setup. - Team
spawn/respawn integration.

**Exit criteria:** Both team sizes can play both modes without hardcoded
player-count assumptions in individual gameplay systems.

### Phase 8 --- New Maps

**Purpose:** Add arenas with different movement and contest dynamics.

**Map concepts** 1. **The Crossfire --- 2v2:** Symmetrical, compact
arena with central contest space and multiple bridges. 2. **Skybreak ---
3v3:** Floating islands, elevation changes, and narrow connections. 3.
**The Factory --- 2v2/3v3:** Industrial platforms, ramps, obstacles, and
alternate routes.

**Activities** - Build map geometry and boundaries. - Add player spawn
points. - Add crate spawn points. - Add submission points. - Configure
fall detection and respawn routing. - Test accessibility and team
fairness.

**Deliverables** - Three playable map scenes or map configurations. -
Map-specific spawn and zone data.

**Exit criteria:** Each map loads correctly and all required gameplay
points are valid and reachable.

### Phase 9 --- UI/UX and Polish

**Purpose:** Make the expanded gameplay readable and responsive.

**Activities** - Display match timer and team scores. - Display active
submission location and remaining time. - Display crate lifetime where
useful. - Display remaining common supply in Crate Wars. - Add snatching
prompts and cooldown feedback. - Add match-end results. - Connect
mode/map/team-size selection to match setup.

**Deliverables** - Updated HUD. - Match results UI. - Interaction
feedback and required menus.

**Exit criteria:** Players can understand the current objective, score,
time, and available supply without relying on external instructions.

### Phase 10 --- Integration and QA

**Purpose:** Verify all new systems work together and do not damage
existing gameplay.

**Activities** - Regression-test movement and visibility effects. -
Regression-test punching, respawning, and stacking. - Test simultaneous
pickup, snatching, and submission. - Test match reset and scene
reload. - Test supported maps, modes, and team sizes. - Test disconnects
if multiplayer architecture supports them. - Profile performance and fix
critical issues.

**Deliverables** - QA results. - Bug list and resolution record. -
Release candidate approval.

**Exit criteria:** All critical tests pass and no known blocker remains.

### Phase 11 --- Final Build

**Purpose:** Produce a stable, reproducible build.

**Activities** - Confirm target platform and build settings. - Verify
scenes included in build. - Verify configuration assets and prefabs. -
Create clean release build. - Test the build outside the Unity Editor. -
Record version, known limitations, and release notes. - Preserve source
and rollback checkpoint.

**Deliverables** - Final build. - Build notes. - Final test summary. -
Archived project checkpoint.

**Exit criteria:** The build launches and completes supported match
flows on the target platform.

## 4. Recommended dependency order

The intended dependency chain is:

1.  Audit existing systems.
2.  Establish shared crate lifecycle and ownership.
3.  Add spawning and timers.
4.  Add submission and scoring.
5.  Add snatching and combat integration.
6.  Configure Color Rush and Crate Wars on shared systems.
7.  Add team-size configuration.
8.  Build and configure maps.
9.  Finish UI and feedback.
10. Run full regression and compatibility testing.
11. Produce the final build.

Map blockouts and UI mockups may be prepared in parallel after their
requirements are known, but they must not bypass the shared gameplay
contracts.

## 5. Cross-phase milestone gates

A phase is not complete just because code compiles.

Each phase must pass: - Functional acceptance criteria. - Integration
with the existing project. - Relevant regression tests. - No critical
data/state corruption. - Documentation updates. - Backup/version-control
checkpoint.

## 6. Scope boundaries

**Included** - Two game modes. - 2v2 and 3v3. - Three map concepts. -
Random crate spawning and submission locations. - Timers, snatching,
common crates, scoring, UI, integration, and QA.

**Not automatically included** - New player classes or abilities. -
Ranked matchmaking. - Progression, cosmetics, or economy. - Additional
teams beyond Red and Blue. - Online services or networking migration. -
New monetization systems.

Any scope expansion should be separately estimated and approved.