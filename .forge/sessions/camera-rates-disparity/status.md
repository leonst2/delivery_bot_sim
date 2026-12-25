# Status — camera-rates-disparity

- **Base branch**: forge/osm-polygon-area (stacked; main after its merge)
- **Session branch**: `forge/camera-rates-disparity`

## Log

started: 2026-12-25T00:26:30Z, mode: B, base: forge/osm-polygon-area
T1 done: 28b0da1c
T2 done: e8600093

## Manual checks

- [ ] T1 – Tools > Delivery Bot > Setup – run Configure – `DeliveryBot.prefab` diff shows only the two `rateHz` values (5, 2)
- [ ] T1 – Augsburg_oldtownSim, Play – mission across the old town – no repeated watchdog stops (compare with 178)
- [ ] T2 – any sim scene, Play – camera panel Disparity view (`V`) – false-colour disparity visible
- [ ] T2 – any sim scene, Play – Side view – side detection markers appear

## Drive-by observations

## Completion
