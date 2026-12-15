# Status — 103-maps3d-city

- **Base branch**: main
- **Session branch**: `forge/103-maps3d-city`

## Log

started: 2026-12-15T15:58:01Z, mode: B, base: main
validation warnings (5 × BOUNDARY_NEW_PATH) acknowledged by the user

## Manual checks

- [ ] T10 – CitySim – Scene view over the section – streets, raised sidewalks, crosswalks, buildings, trees and water look right against the OSM map; no ground in water
- [ ] T10 – Tools > City > Import OSM Map twice – git shows no changes after the second run
- [ ] T11 – Tools > City > Export Occupancy Map (chunked) twice – identical files; coarse map rendered with `dbot-map render` matches the city
- [ ] T14 – CitySim Play (stack running core#73) – `/load_map augsburg` succeeds; `/map` is about 150 × 150 m and moves when the robot crosses chunk borders
- [ ] T14 – CitySim Play – mission from a spawn to a goal more than 100 m away reaches the goal; costmap update times near today's
- [ ] T14 – CitySim Play – robot drives up and down the 0.05 m curbs without getting stuck
- [ ] T14 – CityTest Play – an old scenario runs on the old map as before

## Drive-by observations

## Completion
