# Status — result-trace-window

- T1 done (5998791): SquareWindow helper (shared ContentBounds)
- T3 done (5b3120d): RectMask2D on TraceSquare
- T2 done (e0bceeb): SquareWindow tests
- T4 done (49fb981): square route window and anchored backdrop in MissionResultPanel
- T5 done (66b2647): result panel and HUD prefabs rebuilt (Unity CLI)
- T6 done (cf78592): README result panel line
- Review: all tasks approved
- Unity: compile clean, DeliveryBot.Mission.Tests 344/344

## Manual checks

- [ ] CitySim, finish a mission: the result view shows the route large and the map undistorted (streets and buildings at their real shape).
- [ ] A long route (e.g. East→West) fits with a margin; a short one shows at least one chunk.
- [ ] Near the map border the area outside the map shows the panel background, not smeared pixels.
- [ ] CityTest (camera render backdrop): same, aligned with the route.

