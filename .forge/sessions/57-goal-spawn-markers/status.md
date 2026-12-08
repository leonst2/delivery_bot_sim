# Status — 57-goal-spawn-markers

- **Base branch**: main
- **Session branch**: `forge/57-goal-spawn-markers`

## Log

started: 2026-12-08T13:01:54Z, mode: B, base: main
note: Unity Editor/CLI not reachable from this environment; compile, EditMode tests and .meta generation are NOT VERIFIED (user agreed).

T1 done: e1427fc (reviewed: approved)
T3 done: 859c3f8 (reviewed: approved)
T4 done: fb6d8b7 (reviewed: approved)
T7 done: 2752109 (reviewed: approved)
plan change: T8 Files extended by UI/Panels/MinimapPanel.prefab and Editor/MinimapPanelPrefabBuilder.cs (stale green goal colours in the prefab); approved by user.
T2 done: 30757c7 (reviewed: approved)
T5 done: 73d5f49 (reviewed: approved)
B2 done
T6 done: 7253184 + 117b47a (reviewed: round 1 changes requested, round 2 approved). MissionMarkers polls state in LateUpdate instead of subscribing to SelectionChanged/StateChanged (reviewer accepted).
B3 done
T8 done: 33a28a8 (reviewed: approved)
B4 done
T10 done: 0bae5bb (reviewed: approved)
meta files committed: 8e834bd (Unity Editor open on Windows generated them; Editor.log showed a successful compile at 14:14 without CS errors)
T9 done: scene edit by the user in the Editor, committed (reviewed: diff checked by orchestrator: one GameObject + Transform + MissionMarkers, SceneRoots entry; the object is still named 'GameObject', rename optional)

## Manual checks

- [ ] Open Unity once: no compile errors, .meta files generated for new files (commit them), run EditMode tests (Mission tests).
- [ ] T6 – CitySim, Play, setup overlay open – change spawn and goal – green spawn ring and red goal pillar jump to the points; goal label shows name and distance.
- [ ] T6 – CitySim, Play – start a mission – spawn marker disappears, goal pillar stays, semi-transparent red ring with goal tolerance radius.
- [ ] T6 – CitySim, Play – reach the goal – short arrival feedback, result panel opens as before.
- [ ] T6 – CitySim, Play – dismiss result panel: markers stay; New mission then Free drive: no markers.
- [ ] T6 – building between camera and pillar hides it (depth-tested).
- [ ] T5 – camera panel, stereo/side images and /scan show no marker.
- [ ] T8 – minimap (also maximised): green spawn and red goal icon, no 3D marker in the city image, cyclists stay orange.
- [ ] T4 – Layers dropdown shows SimOverlay at 10; map export unchanged.

## Drive-by observations

- `CameraPanel.RenderStandIn` renders the main camera itself into the stereo stand-in texture when no stereo publisher exists, so markers appear in that display-only fallback view (T5 review). Not a robot image; check in Play mode.

## Completion

- Tasks completed: 10/10 (T1-T10). Scope check: all touched files are in the plan (T8 extension approved); MinimapPanelPrefabBuilder.cs was not needed.
- Files touched: 17 (scripts, tests, scene, MinimapPanel.prefab, TagManager.asset, two READMEs) plus session artifacts.
- Checks: Unity compile OK per Editor.log (no CS errors); EditMode tests and all Play-mode checks NOT run (open under Manual checks).
