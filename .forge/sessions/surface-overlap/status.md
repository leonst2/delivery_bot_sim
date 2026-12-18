# Status — surface-overlap

- **Base branch**: forge/110-epic-docs
- **Session branch**: `forge/surface-overlap`

## Log

started: 2026-12-18, mode: B, base: forge/110-epic-docs
T1 done: see git log (not reviewed by a reviewer agent)
T2 blocked: the Unity Editor is in Play mode (not started by this run), so the Test Runner never starts and a re-import must not run in Play mode

## Manual checks

- [ ] T1 – EditMode Test Runner – run DeliveryBot.CityImport.Tests (6 new tests in SurfaceGeneratorTests, "overlaps between surfaces") – all pass
- [ ] T2 – Tools > City > Import OSM Map (augsburg), twice – second import gives no git diff; commit the first as T2
- [ ] T2 – Tools > City > Export Occupancy Map (chunked) before/after T2 – map.yaml, chunk images and zones identical
- [ ] T2 – CitySim Scene view at a sett/asphalt junction and at footway/street borders – no interleaved or flickering materials, no see-through hairlines
- [ ] T2 – Play in CitySim, drive over footway/street borders – robot stays level

## Drive-by observations

- Footway lines lie on top of streets by design (higher walkable level): a footway buffer that overhangs a street stays visible there.
- Chunk ground is deliberately not cut (backing, avoids void hairlines); it is 1 to 4 mm below everything.

## Completion

Open: T2 (re-import and checks) needs the Editor out of Play mode.
