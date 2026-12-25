# Status — osm-polygon-area

- **Base branch**: main (built on `forge/osm-bridges-tunnels`, research answer 6)
- **Session branch**: `forge/osm-polygon-area`

## Log

started: 2026-12-22T09:54:17Z, mode: B, base: main via forge/osm-bridges-tunnels (2846f6ec)
working tree: known leftovers left untouched and never staged: ros2_ws/src/delivery_bot_core (container checkout), untracked Assets/City/Osm/augsburg_big*
T1 done: AreaMask added (413 CityImport tests green)
T1 review fixes: ClipPolygon unchanged fast path, IsOnMaskCut, doc and epsilon cleanup (411/413, 2 GeoJsonArea failures belong to T4)
T1 follow-up: ClipPolygon returns nothing for rings outside the mask, new ClipPolygon(ring, out clipped) (411/413, 2 GeoJsonArea failures belong to T4)
T3 done: GeoJsonArea keeps one polygon, ignores strays under 10 m; 411/413 CityImport tests green, 2 GeoJsonArea tests await T4
T3 follow-up: degenerate polygons (under 3 distinct corners or area under 1 m2) are rejected
T1 reviewed: changes requested (ClipPolygon splits rings inside the union along rect seams; no seam-aware wall helper; ClipPolyline margin pre-filter undocumented) -> back to the implementer
T3 reviewed: approved (CityImport 411/413, the 2 failures are T4's GeoJsonAreaTests); follow-up: reject polygons with fewer than 3 distinct vertices or zero area (reviewer finding 1), done as a small T3 fix after T1
T1 re-reviewed: approved (static review). Follow-up in AreaMask.cs: a ring that touches no included cell gives no piece; ClipPolygon reports whether it clipped (out flag), so callers apply IsOnMaskCut only to clipped rings
T3 follow-up committed b77806d9 (411/413)

T2 reviewed: changes requested (polyline seam merge untested) -> fixed in 0f0f43e8 -> approved; 7f9e7a68 (T1 follow-up) approved in the same review
B1 done (T1, T3); B2: T2 done

T4 reviewed: changes requested (merge-warning coverage lost, MultiPolygon fixture nested too deep) -> fixed in b40bf4f7 (463/463), re-review pending
T5 reviewed: approved; nit: OsmData.cs polygon range error formats lat/lon with the current culture -> small T5 fix before T6

T4 re-reviewed: approved (b40bf4f7). B2 done (T2, T4, T5)
T5 nit 8cd48b64 + T6 109bb0c7 reviewed: approved (nits: literal number text of the polygon not pinned; 20 bad-case rows)

T7 reviewed: approved. B3 done (T6, T7); B4: T8 done (9adf0158, 499/499), review pending

T8 reviewed: approved (nit: no partly-cut cell case in ChunkGridTests; covered by AreaMaskTests)

T9 reviewed: approved (dd525882). Accepted limitation: a hole of a mask-cut polygon that straddles a mask-rect seam is dropped (filled) with a problem line; check the augsburg_oldtown import log in T20 for dropped holes on water/park polygons
T11 done (13940672): obstacles clipped, mask-barrier 0.2 m x 0.5 m on the included side of every border edge (visible Barrier material + collider; kept visible on purpose so the edge shows in the Scene view), review pending

T10 reviewed: approved (a0de544b, 514/514)
T11 reviewed: changes requested (cutting walls across the trench on mask seams) -> fixed in d3fcf7de (514/514, MapExport 32/32), re-review pending

T11 re-reviewed: approved (13940672 + d3fcf7de); nit: cutting-wall seam test per 0.5 m sample can leave a <= 0.5 m gap where the border turns into a seam on the same grid line -> midpoint test, small T11 fix before T12
T13 done (2cc410d4, 514/514, Trams 43/43), review pending

T12 + T11 midpoint fix (c96d2de2, 2fe6901c) reviewed: approved (nits: inline 5e-4 probe constant; fill-area assert weak)
T13 reviewed: changes requested (CompareEdges lost the To comparison; Walk chained onto mid-segment spans) -> fixed in e4dbd781 -> approved
T14 done (b6a8bbc7, 551/551), review pending

T14 reviewed: changes requested (chord test did not guard the T0 skip; midpoint-only inside check) -> fixed in 7fde419d (552/552, fails without the skip) -> approved
T16 reviewed: approved (b3073bca); core map server treats missing chunk files as unknown / zone 0, no core change needed
T19 done (42a90675): old-town preview 821 of 1440 chunks (2.05 km2, 92 % of the polygon); the brainstorm estimate of 828 used a different grid origin. Review pending

T19 reviewed: approved (821 independently recomputed with the AreaMask rule; centre-only rule would give 891). plan.md 'about 828' corrected to 821
T15 done (b03b204a, 552/32/43): mask passed to TramNetwork, excluded chunks get no groups/assets, summary line 'Area mask: included chunks N, excluded M, cut K, polygon area X m2'. Review pending
B5 done (T10, T12, T14, T16, T19)

T17 reviewed: approved (c52ea6b8, MapExport 38/38)
T15 reviewed: changes requested (BuildGroups dropped unclipped pieces whose bounds centre lies in an excluded chunk, e.g. a street around a concave mask corner) -> fixed in fab9983d: such pieces are re-homed to an included chunk (first outline vertex in an included chunk, else nearest included chunk); ZoneRasterizer selects by bounds, so zones need no change. Re-review pending

T15 re-reviewed: approved (b03b204a + fab9983d)
T18 reviewed: approved (f6c06cb9, 560/560, assembly ~78 s). Evidence for 'rectangle areas unchanged': the pure Scripts/CityImport sources were built with dotnet at the session base 2846f6ec and at f6c06cb9 (GeoProjection's two UnityEngine methods stubbed); the augsburg, augsburg_koe and augsburg_large dumps were byte-identical. Unity's Mono and .NET differ in the last digits of a few intersections (augsburg_large beyond 1 cm in one place), so augsburg_large is pinned by counts only, the other two by a 1 cm-rounded SHA-256. The scratch harness was not kept.
B6 done (T15); B7 done (T17, T18)

T20 done (ad9cded2 + 0e72ebf5, run 12:05-13:46): 84756 OSM elements (base 2026-12-22T12:04:35Z); summary 'Area mask: included chunks 821, excluded 619, cut 148, re-homed pieces 0, unplaced pieces 0, polygon area 2229309.2 m2'; 821 chunk sets = 821 chunk_files in Build/maps/augsburg_oldtown (rows 36 x cols 40, origin [-1000, -900]); 9 hole-dropped lines on 5 building relations (no water/park); no cutting-floor/cutting-wall pieces (the Gögginger bridge way 1228077390 lies partly inside the polygon, its cutting part outside); no hidden-allowed warnings. Review pending

T20 reviewed: approved (mask rebuilt independently: exactly the 821 exported chunks; prefab root at the origin, 821 Chunk_* children)
T21 done (38a71ee0 + 11e260fa): scene copy of Augsburg_largeSim, old-town prefab at the origin, SimMapLoader augsburg_oldtown, 12 waypoints (6 re-projected from CitySim, 6 new; nearest to the barrier: Goal_FarEast 10 m), mission timeout 9000 s; the robot's scene start (map -105.5, 54.5) lies in included chunk r19_c17. The Unity CLI bridge stopped answering during T21; checks run through the Unity MCP. Review: APPROVED (scene diff vs Augsburg_largeSim limited to city instance, map name, timeout, waypoints; all 12 waypoints on zone 3 in existing chunks, Goal_FarEast exactly 10 m from no-data). Nit: the robot's scene start is on meadow (zone 8), same as large/CitySim; only the first Play frame

## Manual checks

<!-- Copied from plan.md, extended by the reviewer. The user ticks them off before the PR. -->
- [x] T19 – (also: a polygon too small for any 50 m chunk shows the red empty-mask message and a disabled button) – Tools > City > New Map from GeoJSON – load the old-town file – the window shows the included chunk count (821 of 1440), the stray-feature warning and no rejection; load a file with two real polygons – rejected with a message; load a plain rectangle – behaves as before.
- [x] T20 – (also: no Chunk_* asset for an excluded chunk; summary 're-homed pieces' > 0 is expected, 'unplaced pieces' must be 0; streets, sidewalks and rails along concave mask corners have no gaps) – Scene view of the generated city – the outline follows the staircase edge, no ground, buildings or rails outside it, no gaps inside, Gögginger bridge and rail yard absent.
- [x] T21 – Augsburg_oldtownSim, Scene view at the mask edge – the barrier is a low wall along the whole border, closed at corners; streets end at it.
- [x] T21 – Augsburg_oldtownSim, Play with the stack – drive a street into the edge: the robot stops at the barrier and cannot leave; trams appear and vanish at the edge without leaving the mask.
- [x] T21 – Augsburg_oldtownSim, Play – reset to every spawn and goal – robot sits on allowed ground inside the mask.
- [x] T21 – Augsburg_oldtownSim, Play with the stack (after T24 pin bump) – /load_map augsburg_oldtown returns ok; the minimap shows only the mask area.
- [x] T21 – Augsburg_oldtownSim, Play – mission Spawn_FarWest → Goal_FarEast finishes within the 9000 s timeout.
- [x] T21 – Augsburg_oldtownSim, Play – the first-frame robot start (map -105.5, 54.5, meadow) settles without falling through or tipping.
- [x] T24 – Augsburg_oldtownSim, Play with the new core pin – `/load_map augsburg_oldtown` ok, minimap shows only the mask area, a mission across the old town is planned and driven.

## Drive-by observations
- T3 review: self-intersecting (bow-tie) rings are not detected; AreaMask's even-odd fill gives a defined result. Document as a limitation (T23).
- T3 review: two or more tiny (< 10 m) polygons and nothing else are now rejected as separate polygons (before: merged with a warning).

- T1 re-review: OverlapsNonIncluded costs excluded cells × ring edges for big rings in an L-shaped mask; fine at the old-town size.
- T2 done: AreaMaskTests (31 tests) added, all pass; CityImport assembly 442/444 (the 2 known GeoJsonAreaTests failures belong to T4). No AreaMask bug found.
- T2 review fix: real polyline seam-merge test added, misnamed test renamed; AreaMaskTests 32/32, CityImport 443/445 (2 known T4 failures).
- T2 review: AreaMask.cs ClipPolygon `clipped` doc says false for an empty outside result; an off-grid ring or a notch ring whose bbox touches an included cell takes the clip path (clipped true, empty). Harmless; fix the wording on the next AreaMask touch.
- T4 review: a lone tiny polygon is accepted (old behaviour, now pinned), two or more tiny polygons alone are rejected; consistent (polygon count ignores size). GeoJsonArea SelectPoints doc could say so (next touch of GeoJsonArea.cs, T23 docs).
- T7 review: a hand-edited area.json polygon with 3 points but 2 distinct (closing duplicate) passes Parse and throws ArgumentException in AreaMask at import; acceptable (clear error), could become a Parse check later.
- T7 review: OsmAreaWizardWindow preview shows the bbox chunk count; T19 switches it to IncludedCount.
- T9 review: problem text 'a hole crosses the mask border' also fires for seams (SurfaceGenerator.cs:992, same in ObstacleGenerator); reword on the next touch.
- T9 review: a railing of a deck cut by the border can reach up to 2 m (RailingSampleStep) past the mask border, like at river banks.
- T9/T11: the ClipPolyline pre-filter is not used; lines outside the mask are buffered and then dropped (performance only).
- T10 review: ChunkGrid.FromArea adds a sliver row/col when a bbox edge lands within ~1e-9 above a multiple of 50 m after the lat/lon round trip (CeilIndex); effectively impossible for real areas; an epsilon in the grid constructor would remove it.
- T11 review: a deck or ramp crossing the mask border has no barrier at deck height; a cutting mouth at the border is closed by the cutting wall only. Document in T23.
- T18 review: the 1 cm-rounded dump hashes were only verified on this Mac (Apple Silicon, Unity Mono); a Windows/x64 Editor or a Unity upgrade could flip them. On a mismatch, re-verify with a dotnet byte-compare before touching the pin.
- T18 review: Masked_ClippedMeadow test's two grass rings overlap by 225 m2 (expected area double-counts); make them disjoint on the next touch.
- T18 review: optional [Category("Slow")] on the augsburg_large case; check the full-suite timeout (400 s) against the longer CityImport run.
- T21: the Unity CLI (unity command) hung after a long test run while the Editor stayed responsive; restart the CLI bridge or the Editor before relying on it again.

## Completion
- T4 done: GeoJsonArea tests updated and extended (forge: osm-polygon-area/T4)
- T5 done: area.json polygon key (after origin, Num precision) + AreaDefinition.Polygon/HasPolygon/ProjectPolygon (forge: osm-polygon-area/T5)
- T4 review fixes: merge warning test, MultiPolygon fixture, threshold and lone-tiny tests (forge: osm-polygon-area/T4)
- T5 review nit: area.json polygon errors culture-invariant, with 0-based point index (forge: osm-polygon-area/T5)
- T6 done: area.json polygon round trip, parse errors, projection, culture tests (forge: osm-polygon-area/T6)
- T7 done: ChunkGrid carries optional AreaMask (Mask, IsIncluded, IncludedChunks, IncludedCount); CityImport 493/493, MapExport 32/32
- T8 done: ChunkGrid mask tests (6 new), CityImport 499/499 green (forge: osm-polygon-area/T8)
- T9 done: SurfaceGenerator clips pieces to the area mask (AddPolygon -> AddMasked), no ground in excluded chunks, no curb walls on mask cuts (forge: osm-polygon-area/T9)
- T11 done: ObstacleGenerator clips obstacles to the mask (AddPolygon -> AddMasked -> AddPiece, no walls on mask cuts); mask-barrier 0.2 m x 0.5 m collider boxes along BorderEdges, concave corners extended; CityImport 499/499, MapExport 32/32 (forge: osm-polygon-area/T11)
- T10 done: 15 masked-surface tests in SurfaceGeneratorTests (ground, vertices in mask, border ends, seams, holes, ramp, railing, whole-bbox equality, determinism), CityImport 514/514 green (forge: osm-polygon-area/T10)
- T11 review fix: no cutting walls on mask seams (real mask border keeps its wall); CityImport 514/514, MapExport 32/32 (forge: osm-polygon-area/T11)
- T13 done: TramNetwork.Build takes optional AreaMask, routes cut at the mask edge (CityImport 514/514, Trams 43/43).
- T11 review nit: cutting-wall seam test now at the sample midpoint (ObstacleGenerator.OnMaskSeam), no border gap at a seam turn; CityImport + MapExport green.
- T12 done: masked obstacles and barrier tests (25 new, CityImport 539/539, MapExport 32/32); no bug found.
- T13 fix: CompareEdges order restored (From, To, WayId, T0); Walk skips edges with T0 > 0 as continuations (CityImport 539/539, Trams 43/43).
- T14 done: masked tram route tests (12 new, CityImport 551/551); no bug found.
- T16 done: ChunkedMapExport skips masked-out chunks before any collider query; progress/TotalChunks count included chunks (MapExport 32/32, CityImport 551/551).
- T14 review fix: inside-node chord test (fails without the T0 skip), strict 20-sample segment check (CityImport 552/552).
- T19 done: New Map window shows included chunks and polygon share, blocks an empty mask, summary lists the mask count (forge: osm-polygon-area/T19)
- T15 done: importer passes the mask to TramNetwork, BuildGroups skips excluded chunks, summary has an Area mask line for masked maps (CityImport 552, MapExport 32, Trams 43 pass).
- T17 done: 6 masked-export tests in OccupancyMapExportTests (MapExport assembly 38/38 green) (forge: osm-polygon-area/T17)
- T18 done: masked import determinism (L mask dumps identical, barrier/clipped pieces in included chunks, concave-corner street documented as re-homed, area sum kept) and rectangle pins for augsburg, augsburg_koe (dump hash vs session base) and augsburg_large (counts); CityImport 560/560 pass, about 65 s of it augsburg_large (forge: osm-polygon-area/T18)
- T20 done: augsburg_oldtown area + city created via OsmAreaWizardWindow.RunFromCli (about 1h40 run); 821 of 1440 chunks, cut 148, re-homed 0, unplaced 0; export 36x40, 821 chunk files (forge: osm-polygon-area/T20)
- T21 done: Augsburg_oldtownSim (copy of Augsburg_largeSim, oldtown city prefab at origin, map augsburg_oldtown, 12 waypoints on sidewalk in the main walkable component, min 10 m from the mask barrier, mission timeout 9000 s); Locations 19/19, MapExport 38 (one census case timed out once under load, passes alone) (forge: osm-polygon-area/T21)
- T22 done: census case for Augsburg_oldtownSim (waypoints in allowed zones and in the chunk mask), full MapExport run 38/39 (oldtown hit the first 600 s timeout at 717 s under load), oldtown case alone 130 s idle after the method-wide 30 min timeout; no full run since (forge: osm-polygon-area/T22). Review: APPROVED (mask checks strict and in the map frame; rectangle cases unchanged). Open: ZoneSource.Load is slow for oldtown (130–624 s).
- T23 done: README (polygon areas, scene), CLAUDE.md (scene, gotcha), LICENSES.md row for augsburg_oldtown. Open drive-by: problem text "a hole crosses the mask border" (ObstacleGenerator.cs:464, SurfaceGenerator.cs:992) also fires for seams; code text only, not changed (forge: osm-polygon-area/T23)
- T23 follow-up: README polygon ring wording corrected (closing point accepted and dropped, rectangle writes no key) (forge: osm-polygon-area/T23)
- T23 review: CHANGES_REQUESTED (polygon ring wording), fixed in c6341051, re-review APPROVED (forge: osm-polygon-area/T23)
- T24 prep: core branch feat/augsburg-oldtown-map (ede83b4, local, not pushed): maps/augsburg_oldtown, setup.py entry, test_chunked_map case; map tests 28/28; full colcon build ok, test 827 with 4 failures, all timing (stereo Performance.FiveHertzAt640By480 0.216 s vs 0.2 s under load; planner failure not reproducible on rerun). Waiting for the user's OK to push and open the PR (forge: osm-polygon-area/T24)
- T24 done: core PR #96 merged as c720bac, pin bumped (7873c485), image rebuilt, container restarted; augsburg_oldtown installed in the map server (forge: osm-polygon-area/T24)

### Summary

- Manual checks: reported passed by the user (2026-12-25), after the old-town runs with core#96 and core#97.
- Tasks completed: 24 of 24 (T1–T24), all reviewed.
- Files touched: 12 537 outside `.forge/` (most are the generated `Assets/City/Augsburg_oldtown/` city); code and docs 26, all in the plan (/forge-diff: no scope leaks).
- Commits: 73 (without merges); core pins: c720bac (core#96, augsburg_oldtown map), then 8d1634d (core#97, oldtown planning fix).
- Follow-up session stacked on this branch: `camera-rates-disparity`.
