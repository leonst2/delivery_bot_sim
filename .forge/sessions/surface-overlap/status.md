# Status — surface-overlap

- **Base branch**: forge/110-epic-docs
- **Session branch**: `forge/surface-overlap`

## Log

started: 2026-12-18, mode: B, base: forge/110-epic-docs
T1 done: d6a6949 + a32f47a (reviewed: approved; nit fixed: Polygon doc names the cut)
EditMode 721 passed, 0 failed (2026-12-18, the 6 new SurfaceGenerator tests included)
T2 done: b5884e9. Import 3.8 s (second 2.9 s); 7829.1 m2 of hidden surface removed, 611 mesh assets (Chunk_r04_c00_Grass fully covered), 10176 triangles. The second import gives no git diff. Chunked export (CitySim, zones on) byte-identical to the previous export level2 (341 files: occupancy chunks, coarse, zones, index), 87.8 s
B1-B2 done

## Manual checks

- [x] T1 – EditMode Test Runner – run DeliveryBot.CityImport.Tests (6 new tests in SurfaceGeneratorTests, "overlaps between surfaces") – all pass
- [x] T2 – Tools > City > Import OSM Map (augsburg), twice – second import gives no git diff; commit the first as T2
- [x] T2 – Tools > City > Export Occupancy Map (chunked) before/after T2 – map.yaml, chunk images and zones identical
- [ ] T2 – CitySim Scene view at a sett/asphalt junction and at footway/street borders – no interleaved or flickering materials, no see-through hairlines
- [ ] T2 – Play in CitySim, drive over footway/street borders – robot stays level

## Drive-by observations

- Footway lines lie on top of streets by design (higher walkable level): a footway buffer that overhangs a street stays visible there.
- Chunk ground is deliberately not cut (backing, avoids void hairlines); it is 1 to 4 mm below everything.

## Completion

All tasks done. Open: the Scene view and Play checks above.
