# Research — 110-epic-docs

> What exists. No proposals.

## Chosen direction

Option A from the brainstorm (fill the gaps in the README OSM section, one sentence in CLAUDE.md).

## Findings

- **README, "OSM city import and chunked map"** (README.md:519-574 on `forge/109-zone-violations`): fetch/import/surfaces/export steps,
  buildings, chunked map, zone layer with the code table, stack side, scenes, ODbL. `overrides.json` is named only (522).
- **Stale:** README.md:542-543 says core#73 / PR #74 is pending; PR #74 is merged and `forge/103-maps3d-city` pins core main 09c2edd.
  README.md:567-568: "long coarse routes ... exceed the executive's 1 s plan time limit, and ... no goal snapping yet". The route guide
  (core feat/65, pinned on 108/109 as 73b02c9) brought planning to 0.11-0.23 s live (`108-sidewalk-zones/status.md`); goal snapping
  and the step zone check are core#66 (PR leonst2/delivery_bot_core#76, not in the current pin).
- **Crosswalk rule** (`Assets/DeliveryBot/Scripts/CityImport/CityClassifier.cs:119-137`): crossing nodes (`highway=crossing`) and
  crossing ways (`footway=crossing`) are the first rules. Marked when `crossing:markings` is present and not `no`; without it, when
  `crossing` is `marked`, `zebra` or `traffic_signals`.
- **Crosswalk geometry** (`SurfaceGenerator.cs:20,35,1467-1503`): crossing ways are buffered to `CrosswalkWidth` 3.0 m; a crossing node
  on a street way gets a 3 m strip across that street; a node that is part of a crossing way is skipped (the way's strip covers it); a
  node on no street is skipped and reported. Top height 3 mm (above street 2 mm), so the crosswalk wins the zone raster.
- **Zones:** marked = code 4 (allowed), unmarked = code 5 (forbidden by default), README table 551-558.
- **Classifier:** one ordered rule table, first match wins, specific before general (`CityClassifier.cs:132`).
- **Overrides** (`Assets/City/Osm/augsburg/overrides.json` `_comment`): key `"type/id"` (node/way/relation), value a `CityClass` name
  (case-insensitive) or `crosswalk` (marked) / `crosswalk_unmarked`; keys starting with `_` are ignored. Applied after the tag rules.
- **Import summary** (`Assets/DeliveryBot/Editor/OsmCityImporter.cs:26,155-161`): `Assets/City/<Name>/import-summary.txt`, rewritten
  only when it changes, no import timestamp; lists unclassified elements and problems (override problems included).
- **Friction table** README.md:489-517 already lists the Augsburg surfaces.
- **CLAUDE.md** OSM gotcha ("OSM city (#103)"): workflow, re-import, chunk size, map names, ODbL, building fill slabs. No word on the
  classifier, overrides or the crosswalk rule.

## Constraints

- The README anchor `#osm-city-import-and-chunked-map` is linked from CLAUDE.md; keep the heading.
- Zone codes are append-only and documented in core too; only describe, don't change.
- Topic table unchanged.
