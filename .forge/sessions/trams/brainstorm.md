# Brainstorm — trams

> Divergent options. No commitments. No code.

## Topic

Highlight the tram railway (3D city and zone map) and let the mission setup window switch simulated trams on, with a frequency.

## Context

User request (2026-12-21). The approved plan is in the user's plan file and is restated in `plan.md`. Current state:
- Augsburg has 45 `railway=tram` ways (`gauge=1000`) and 11 `tram_crossing` nodes.
- `CityClassifier` already returns `CityClass.Tram`, and `ZoneCode.Tram = 7` exists.
- `SurfaceGenerator` emits nothing for Tram, so the tracks are invisible and zone 7 never appears in the export.
- The only dynamic objects are cyclists (`CyclistAgent`, `DynamicObjectSpawner`, scenario-driven).

## Options

### Option A: Imported track beds + rails + tram network; runtime trams that brake; setup toggle with headway

**Approach.**
- **Import:** `SurfaceGenerator` adds a 3 m tram-bed piece (height 2.5 mm, pedestrian surfaces subtracted) and visual-only rails.
- **Network:** a pure `TramNetwork` derives smooth border-to-border routes and is written to `Generated/tram_network.json`.
- **Runtime:** `TramAgent` and `TramSpawner` run seeded departures, with a lookahead brake.
- **Setup:** the window gets a toggle and a headway dropdown. The zone map is re-exported and goes to core.

**Requires.** Importer, surface catalog, zone export, new runtime components, setup UI, result fields, a core map-data PR and a pin bump.

**Costs.** Large; it touches the importer and needs a re-import. Risk: the network derivation is wrong at switches (mitigated by the overrides).

**Enables.** Tram-crossing scenarios, evaluation against moving large obstacles, and a forbidden zone 7 for the planner.

**Indicator.** ✅

---

### Option B: Hand-authored tram routes in a per-city JSON; trams as scenario objects

**Approach.**
- **Routes:** listed by hand in `Assets/City/Osm/augsburg/trams.json` (way-id chains).
- **Trams:** become a scenario object type, loaded by `/sim/load_scenario` like the cyclists.
- **Setup:** the toggle picks a tram scenario.

**Requires.** Hand authoring for each city, a scenario schema extension, and still the import highlight.

**Costs.** Less derivation code, but manual upkeep. A toggle that is really a scenario mixes two concepts, and trams can't combine with other scenarios.

**Enables.** The core scenario runner can request trams.

**Indicator.** ⚠️

---

### Option C: Visual-only highlight (decal or minimap line), trams that ignore the robot

**Approach.**
- **Tracks:** a sim-side line overlay on the minimap and painted lines in 3D. The zone map is unchanged.
- **Trams:** drive like cyclists and ignore the robot.

**Requires.** Little.

**Costs.** No zone information for the stack. Collisions are unrealistic.

**Enables.** A quick demo.

**Indicator.** ❌ (contradicts the user's choices)

## Considered and rejected

- **Trams as physics-driven ArticulationBodies:** this is non-deterministic in practice and overkill.
- **Rails with colliders:** they would bump the robot's wheels and risk entering the obstacle band in the export.

## Recommendation

Option A. It matches all three of the user's answers (3D + zone map, braking trams, toggle + frequency) and keeps routes derived from OSM instead of hand authoring.

## Open questions

None. The user answered highlight = 3D + zone map, behaviour = brakes for obstacles, controls = on/off + frequency.

## Decision

Chosen: Option A — 2026-12-21 — approved plan via plan mode.
