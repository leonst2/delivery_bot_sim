# Status — osm-bridges-tunnels

- **Base branch**: main
- **Session branch**: `forge/osm-bridges-tunnels`

## Log

started: 2026-12-21T23:20:00+01:00, mode: B, base: main
note: untracked leftover Assets/City/Osm/augsburg_big/ (not part of the session, left untouched)
T1 reviewed: approved
T2 review round 1: changes requested (underground ways, override number parsing, bounds order) -> fix dce855f6
T2 reviewed (round 2): approved
T14 reviewed: approved
B1 done (T1, T2, T14)
T3 reviewed: approved (CityImport tests 365/365)
T4 reviewed: approved (CityImport tests 367/367)
B2 done (T3, T4)
T5 review round 1: changes requested (tram deck rail strips lowered) -> fix e6a58cc1
T5 reviewed (round 2): approved; B3 done (T5)
- [ ] Augsburg_largeSim (after T16), Scene view at Gögginger: 1 m parapet along both open trench sides and in the slits between decks at the fan ends, none on the decks; walls across Localbahnstraße and footpath 664194091 at the outline (T7)
- [ ] After the T18 re-export: the cutting edge is a continuous Occupied line in the occupancy map (T7)
- [ ] Augsburg_largeSim (after T16), Play/Scene: the service deck 29323572 and the tram deck 343289691 are passable end to end; railings only on the outer edges of the deck group and along the trench; short unrailed slits (<= 0.2 m) at the fan ends near map (-552,-266), (-501,-219), (-540,-221) and the east tip (-488,-213) are expected (T7a)
T6 reviewed: approved (read-only review; tests rerun with T8)
T7 reviewed: approved (CityImport 378/378); B4 done (T6, T7)
core pin: delivery_bot_core#94 merged; pin bump committed on local branch chore/core-large-map-planning (4e7018e, not pushed); container rebuilt, planner logs "checker in ~1.1 s" on augsburg_large. The submodule working copy is at 4e7018e, so this branch shows it modified: never stage it here.
plan amended (orchestrator, needs user ack): T7a "Keep cutting railings off neighbouring decks" added as B5a after T8, from the T7 review
T8 reviewed: approved (read-only; nits: AugsburgDump test is a consistency guard only since augsburg has no cutting, unused test params); B5 done (T8)
T9 reviewed: approved (CityImport 398/398, rerun by the reviewer); B6 done (T9)
T7a reviewed: approved (read-only; real-data mimic: inner decks 29323572/343289691 reachable end to end, railings only on the group's outer edges and along the trench); B5a done (T7a)
T10 reviewed: approved (CityImport 398/398 rerun by the reviewer; every default-path gate checked, no bridges section exists in any overrides.json today); B7 done (T10)
T11 reviewed: approved (CityImport 413/413 rerun by the reviewer, console clean); B8 done (T11)
T12 reviewed: changes requested (static review; sloped branch freed capsule apexes, flat branch accepted roofs and min_height parts) -> fixed in 0178c06d -> re-review approved CONDITIONALLY: compile and EditMode suite not verified, Unity Editor unresponsive to the CLI since the cancelled full-suite run at 01:06; B9 done pending that re-run (T12)
T13 reviewed: changes requested (static; no compile errors found, outcomes traced by hand; confirmed T12 bug: a sloped ramp hit at or below 0.08 m fell back to the absolute band, so about half of the ramp feet got a one-cell wall; the ramp test dodged it) -> T12 fix 4e3597eb (sloped mesh surfaces qualify above Y = 0) and T13 foot-phase sweep 44160c8d, checked by the orchestrator against the requested change; T13 stays in_progress until the MapExport tests have run (T12, T13)
T15 started before T13 is done: T12/T13 behaviour is settled and the docs need no Unity; the Editor is still unresponsive (T15)
T15 reviewed: changes requested (4 README wording errors: footbridges, cutting railings are colliders, raised limits, ground.min_height) -> fixed in fb7a00fe, checked by the orchestrator against the requested wording; B11 done (T15)
Editor restarted by the user: compile clean; DeliveryBot.MapExport.Tests 32/32 and DeliveryBot.CityImport.Tests 413/413 pass, so T12 (9118d1ed, 0178c06d, 4e3597eb) and T13 (267c5700, 44160c8d) are verified; T12 approval no longer conditional; B9 and B10 done (T12, T13)
Full EditMode suite run per assembly after the restart: 1226/1226 pass (MapExport 32, CityImport 413, CitySurfaces 106, Minimap 35, Mission 467, Imu 9, Locations 19, Trams 43, Drive 37, CameraFollow 6, Hud 35, Performance 24). Run it per assembly: the single 15-minute full run timed out and left the Editor's CLI bridge hung
T16 reviewed: approved (the 4 deleted chunk assets held long tram/street pieces now split at the cutting outline and regrouped by position, no geometry lost; no dangling GUIDs; prefab GUID stable; augsburg and augsburg_koe re-import without diff; 8 assets added, not 12); B12 done (T16)

## Manual checks

<!-- Copied from plan.md, extended by the reviewer. The user ticks them off before the PR. -->
- [ ] DriveTest, Play: the robot at the origin touches no ramp; the three ramps stand at x = 3.5 / 6 / 8.5 inside the walls (T1)
- [ ] DriveTest, Play: drive up, over the crest and down the 3 / 6 / 10 % ramps: no jolt at the joints, brake on the slope, the parking brake holds at standstill (T1)
- [ ] DriveTest, Play: from standstill on a slope the 5 deg steering hold works; note the grade where the drive stalls or slips (feeds the 6 % limit) (T1)
- [ ] Augsburg_largeSim (after T16), Play: mission with a map-pick start on a raised deck: the robot lands on the deck, no fall or clipping, the spawn ring sits on it (T14)
- [ ] CitySim, Play: mission with a map-pick start on flat ground behaves as before (y about 0, ring on the ground) (T14)
- [ ] Augsburg_largeSim (after T16), Scene view at Gögginger: deck at street level over a trench with rails, Localbahnstraße and the footpath at the bottom; no hole between approach street and deck at either end; the tram deck shows its rails at deck level (T5)

- [ ] Scratch copy of a map, overrides.json `"bridges": {"<way id>": {"mode": "raised", "height": 2.0}}` on a canal/footbridge, Import OSM Map, Scene view: deck about 2 m up, ramps of about 33 m at both ends, smooth shading, railings along the deck at deck height (T10)
- [ ] Same with a deck whose approach is shorter than 33 m before a junction: the bridge stays flat, the import summary shows one "bridge stays flat" line (T10)

- [x] Unity Editor: restart or unblock it (CLI unresponsive since the cancelled full test run at 01:06), then check the compile is clean and run `unity command run_tests --mode editor --filter DeliveryBot.MapExport.Tests --filter_type assembly` and the CityImport tests; T12 (9118d1ed, 0178c06d, 4e3597eb) and T13 (267c5700, 44160c8d) have never been compiled; mark T13 done if green (T12, T13)
- [ ] Chunked export of unchanged augsburg and augsburg_koe: pgm bytes identical to the pre-T12 export (T12)
- [ ] Export of an area with a raised-deck override: deck and ramp Free, parapets Occupied, no occupied band across the ramp foot (T12)

- [ ] Augsburg_largeSim, Scene view at Unity (227, -527): deck continuous, no holes at the old tied-surface seams (the r07_c04 BridgeDeck mesh shrank 898 -> 134 vertices); tram bed and rails continue at y 0 on the deck and at -5.25 in the trench; no tram segment missing west of the cutting (T16)

## Drive-by observations

- T14 review: a map pick under a `building:part` with `min_height` or under a deck over an allowed zone gets the top of that slab; mention in the T15 docs.

- T5 review: lowered run is cut perpendicular to the line, not along the oblique outline edge: small wedges of bed under/over the hole edge (visual only).
- T5 review: the lowered footpath 664194091 (allowed zone) has 17 m2 in the pit outside the deck: T7 needs a wall at the outline edge there, T12 should warn.
- T5 review: SurfaceGenerator builds the bridge model without overrides; T10/T12/T16 must pass the bridges section so overrides and scene agree.
- T6 review: under the deck footprint the lowered pieces and the cutting floor are cut away (deck wins), so there is no floor or collider directly under the deck; visible only from inside the trench.
- T7 review: ObstacleGenerator.cs:153/156 docs of ObstaclePiece.Kind/OsmKey don't name "cutting-wall" yet (fold into T15).

- T10 review: BuildStrips skips sidewalk strips on the whole approach way, also on the grade remainder past the ramp end (mention in T15 or follow-up).
- T10 review: a side street joining a raised deck at an interior deck node gets no ramp and no Problems line (unreported height step); follow-up.
- T10 review: footway ramps end at Street (0.002) while the flat footway remainder tops at SlabTop (0.004): 2 mm step.
- T10 review: a ramp piece's TopHeight is its highest point; T12's top-surface export logic must use Slope.HeightAt for ramp pieces.
- T10 review: CutByOutranking removes the street mesh under a raised deck (chunk ground stays); a height-gap cutoff would keep it visible: user decision, follow-up.
- DECIDED by the user: keep footbridges as they are (mode from what lies underneath). Was (T15 review): research answer 3 says footbridges stay flat, but BridgeModel picks the mode only from what lies underneath, so a footbridge over a street or rail becomes a cutting (street lowered under it). The docs describe the code as it is. Options: keep it, or make footway/path decks Flat unless overridden (small BridgeModel change + test).
- T15 review: ObstacleGenerator.cs:153/156 still don't list "cutting-wall" in the ObstaclePiece.Kind/OsmKey docs (outside T15's files; follow-up).

- T16 review: import-summary triangle totals rose only slightly (obstacles +122) while the Barrier chunk meshes grew from 162 to 10404 indices (0.5 m sampled walls); the summary counts piece meshes. Not traced.

- DECIDED by the user: leave the SW points as they are (T17 no change). Was (T17): Spawn_SouthWest and Goal_SouthWest were never in the main allowed component (already split off in the pre-T16 export, probably by the marked-crosswalks-only rule); they share the second component (about 15.6k m2, west-side footpaths), so SW to SW routes exist. Moving them into the main component would mean 72 m / 160 m relocations. Options: leave them (T17 = no change), relocate them, or connect the components with a crossing/zone override.

## Completion
- T1 done: slope ramps (3/6/10 %) added to DriveTest scene
- T2 done: bridge model, clearance table, bridge overrides (393eec1b)
- T14 done: SimLocations map picks take the surface height via injectable HeightLookup (default downward probe, 0 on no hit); 19 Locations tests pass.
- T3 done: 46 bridge model/override tests (BridgeModelTests, BridgeOverridesTests); CityImport assembly 365/365 pass
- T4 done: ParseOverrides skips the bridges section; 367/367 CityImport tests pass (0a0a1eae)
- T5 done: SurfaceGenerator builds cuttings (outline ground hole, cutting-floor, lowered line pieces, cutting railings); 367/367 CityImport tests pass (485dd75e)
- T6 done: 11 cutting tests (SurfaceGeneratorTests 8, ZoneRasterizerTests 3); CityImport assembly 378/378 pass
- T7 done: ObstacleGenerator builds "cutting-wall" parapets (1 m, 0.2 m thick, floor to +1 m) on cutting outline edges no deck covers; 378/378 pass
- T8 done: 9 tests (7 ObstacleGeneratorTests: cutting walls, heights, railings, no-cutting; 2 ImportDeterminismTests: cutting dump identical, augsburg counts); CityImport assembly 387/387 pass
- T7a done: railing samples of cutting decks that lie on another cutting deck piece are dropped (cutting decks only, water bridges unchanged); tests 391/391 (forge: osm-bridges-tunnels/T7a)
- T9 done: ZoneRasterizer.FindHiddenAllowed (UnderDeck + Lowered reasons), 7 tests, CityImport suite 398/398 (forge: osm-bridges-tunnels/T9)
- T10 done: raised decks (override only): SlopeProfile on SurfacePiece, ramps via PlanRamp from each bridge end (junction nodes at grade, short approach keeps the bridge flat + Problems line), BridgeOverrides wired into SurfaceGenerator/OsmCityImporter, sloped top/walls in the writer; CityImport suite 398/398 (forge: osm-bridges-tunnels/T10)
- T11 done: 14 SurfaceGenerator tests (slope limit, continuity at deck end and split, flat-on-failure cases, multi-way ramp, reversed way, junction rule, deck cuts street below and wins zone raster, determinism, null == empty overrides) + 1 dump determinism test; CityImport suite 413/413 (forge: osm-bridges-tunnels/T11)
- T12 done: relative obstacle band (reference surface per cell: top walkable ramp/deck, absolute band otherwise) + ZoneSource reads the bridges section and warns about hidden allowed pieces; compiles clean, but the full editor suite hung/timed out in the Editor so tests are NOT verified (forge: osm-bridges-tunnels/T12)
- T12 review fix: sloped reference surfaces must be MeshColliders, flat ones must sit on a "BridgeDeck" GameObject (local constant, MapExport asmdef does not reference CitySurfaces); bridge override problems logged as warnings; compile unverified (Editor unresponsive), tests not run (forge: osm-bridges-tunnels/T12)
- T13 in progress: 15 tests added to OccupancyMapExportTests (deck/rail/water, roof, fill slab, mesh ramp vs tilted box, capsule, trench, 40 stacked, determinism, chunked deck, FormatHidden culture, WarnHiddenAllowed); tests not run (Editor unresponsive), compile unverified (forge: osm-bridges-tunnels/T13)
- T12/T13 review fixes: sloped mesh surfaces qualify from Y > 0 (MinSlopedSurfaceHeight, fixes one-cell wall at ramp feet); ramp test sweeps the foot phase in 5 mm steps; both uncompiled and tests not run (Editor unresponsive) (forge: osm-bridges-tunnels/T12, T13)
- T15 done: README (bridge modes, overrides section, clearance table, relative band, hidden-allowed warning, map-pick height), CLAUDE.md (static map export, OSM city); LICENSES.md unchanged (forge: osm-bridges-tunnels/T15)
- T16 done: default rules already make the Gögginger bridge a cutting (cutting-floor 1, cutting-wall 12), no override added; augsburg_large re-imported (railings 33 to 47, GUIDs stable); augsburg and augsburg_koe re-import without diff (6 railings); all 12 EditMode assemblies green (forge: osm-bridges-tunnels/T16)
- T17 done, no scene change: in the new in-memory zone raster (0.2 m, 4-connected, allowed 3/4/6/10) Spawn_SouthWest and Goal_SouthWest are both in the same second component (391k cells, 15.6k m2) next to the 92k m2 main one; the OLD export has them in the same second component too (279k cells at 0.25 m), so the cutting did not split them off. Nearest main cell is 72 m (goal) / 160 m (spawn) away; census test (allowed-zone check on the new raster) passes; MapExport 32/32, Locations 19/19, CityImport 413/413 (forge: osm-bridges-tunnels/T17)
- T18 (lead, in_progress: core PR pending user): augsburg_large chunked export with zones into Build/maps/augsburg_large (720/720 chunks, 1997 s; map.yaml/coarse.yaml headers identical to the pre-T16 export). Warnings: 7 `hidden allowed zone` lines, all for way/664194091 around the Gögginger cutting (r07_c04 Lowered 6.87 m2 + UnderDeck 68.29 m2 at (-500, -222); r07_c05 UnderDeck 5.42 m2, Lowered 3.59 m2; r08_c04 Lowered 6.5 m2 + UnderDeck 2.22 m2 at (-517, -200)); no `bridges override` lines; nothing elsewhere (a way/71 warning in the log comes from the OccupancyMapExport unit test). Diff vs the pre-T16 export: 7 of 720 chunks (r06_c03, r06_c04, r07_c03, r07_c04, r07_c05, r08_c04, r08_c05) plus coarse.pgm and 7 zone files differ; changed cells all inside x -575.5..-485, y -274.5..-184: free -> unknown 235214, free -> occupied 42710 (nothing else); coarse 13520 cells; zone cells mostly tram 7 -> street 2 / ground 1, sidewalk 3 -> street 2 / tram 7. Nothing far from the cutting. Core: branch feat/augsburg-large-gogginger-cutting 155de2f (from origin/main 4e7018e, local, not pushed); colcon build of the whole clone OK, map_server + planner + stereo tests: only the known flaky test_stereo.cpp:258 (0.23 s vs 0.2 s) fails.
