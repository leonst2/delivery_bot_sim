# Status — 109-zone-violations

- **Base branch**: main (stacked on `forge/108-sidewalk-zones`)
- **Session branch**: `forge/109-zone-violations`

## Log

started: 2026-12-18T00:00:00Z, mode: B, base: forge/108-sidewalk-zones (d59440b), validation ok
T1 done: 6fdad72 (reviewed: approved)
T2 done: 4111648 (reviewed: approved)
T3 done: d9edcf3 (reviewed: approved; a reload requested during an in-flight call sends /load_map twice, idempotent on the server)
T4 done: cc5ed51 (reviewed: approved)
T5 done: 2471a5f (reviewed: approved)
T6 done: cbaffaa (reviewed: approved). EditMode 710 passed, 0 failed (2026-12-18 09:16Z, all 22 Zone_ tests included). A stray re-serialization of CitySim.unity (zonesTopic default) from the test run was reverted: the field default needs no scene change
B1-B4 done
T7 done: 0b7f127 (reviewed: approved)
T8 done: 92a305c (reviewed: approved)
T9 done: e40aff4 + 50dc5d7 (reviewed: approved; nit fixed: has_zone_data needs a code greater than 0)
Verification of T7-T8: the Editor was in the background and didn't answer the CLI, so DeliveryBot.Mission plus MissionResultFormatterTests and MissionStatsTests were compiled with mcs against the 6000.3.26f1 UnityEngine dlls and run with a reflection runner: 85 passed, 0 failed, 3 skipped (JsonUtility is native-only; those passed in the Unity run). MissionResultPanel.cs (two Append calls) was not compiled: see the manual checks
B5-B6 done

## Manual checks

- [ ] Unity console: no compile errors after the T7 panel change; full EditMode run passes
- [ ] CitySim, stack up, start a mission: the Console logs `/load_map` ok and the result shows zone data, not "not measured"
- [ ] CitySim, Play before the stack is up, then stack and mission: the re-request fires, or "not measured" without an error
- [ ] CitySim, sidewalk mission: outside about 0 m, small `zone_unknown_s`
- [ ] Street excursion: "Outside zones: X m, Y s (N x)" in the statistics and "Zones: centre outside ..., unknown ..." in the optional block; centre-outside at most the footprint value; neither text clipped (7 and 5 lines)
- [ ] Crossing a 50 m chunk border during a mission: no jump in the zone totals
- [ ] CityTest (`city` map) or no map server: "Outside zones: not measured", "Zones: not measured", no "off" entry in the history row
- [ ] History with older `missions.jsonl` lines: rows render, no "off" entry
