- T1-T4 done (MapLocationId, ZoneGrid + EditMode tests; DeliveryBot.Mission.Tests 332/332 pass)
- T5, T8 done (SimLocations.TryResolve; map-pick rules in MissionSetupModel; Locations.Tests 14/14, Mission.Tests 338/338 pass)
- T6, T7 done (TryResolve in mission code, minimap Zones + spawn yaw); ZoneGrid infinity guard (T3 fix)
- T9 done: map column in MissionSetupPanelPrefabBuilder (wired by SerializedObject names; prefab not rebuilt, T11)
- T10 done: setup map picking in MissionSetupPanel (780 EditMode tests pass; Play mode check pending)
- T12 done: README map picks documented
- T11 done (2df5505, review approved): MissionSetupPanel and SimHUD prefabs rebuilt via the menus (Unity CLI; the MCP bridge was hung). Only MapArea, MapImage, Markers and the two pick buttons added; the five new fields are wired.
- Review follow-ups: 454b728, 03b56cb, adcbc85, 6753c90, 4451962, 545a532, 8a9d092 (all reviewer findings addressed)

## Manual checks

- [x] Full EditMode suite passes (788/788, 2026-12-20).
- [ ] CitySim, open setup (O). The map shows the zones.
  - Spawn toggle, click on a sidewalk and drag: the spawn marker appears with that heading, and the robot previews there.
  - Click on a street next to a sidewalk: snapped, with a message.
  - Click inside a building block: refused, with a message.
- [ ] Goal pick, then Start.
  - The robot starts at the picked pose and heading.
  - The goal appears on the minimap once, from "mission".
  - The mission runs to the goal.
- [ ] Result panel.
  - It shows "map (x, y)" for picked points, and the trace background is aligned.
  - Rerunning the same picks lists the history.
- [ ] Named spawns and goals still work. A named spawn with a map goal works.
- [ ] CityTest (no zones): picks are accepted with the "not checked" hint.
- [ ] With setup open, the drive keys and panel hotkeys are blocked. Esc still works.

