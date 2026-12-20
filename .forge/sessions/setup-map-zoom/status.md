# Status — setup-map-zoom

- T1 done: expanded, zoomable setup map in MissionSetupPanel (click opens, wheel zoom, right/middle pan, pick collapses, Esc/backdrop/close).
- T2 done: builder adds the expand backdrop, expand/close buttons and the enlarge hint (prefab rebuild is T3, lead-run).
- T4 done: README documents the expanded setup map.
- T3 done: MissionSetupPanel.prefab and SimHUD.prefab rebuilt via the Unity CLI menus; expandBackdrop, expandButton, expandCloseButton and expandHint are wired. Console clean.
- Review: T1, T2, T4 approved. Low follow-ups left open: expanded view not re-clamped on a map reload while expanded; Esc in a focused field also collapses; OnDisable sibling move on Play stop (watch the console).

## Manual checks

- [ ] CitySim, setup open: a click on the small map enlarges it to a centred square around the click (~120 m) over a full-screen dim backdrop.
- [ ] Expanded: wheel zooms about the cursor (min 10 m, never past the full map); right/middle drag pans and clamps; zones, markers and numbered targets stay aligned; the small map keeps the full view after collapse.
- [ ] Start card or Go to (map) selected: click picks (same snap messages), drag sets heading with a correct preview at zoom, then the map collapses; a refused pick keeps it open.
- [ ] Wait or Go to (location) selected: a click in the expanded map only shows the note.
- [ ] Esc, backdrop and X collapse (setup stays open); Esc during a mission still aborts; O hides the overlay and collapses.
- [ ] + expands around the map centre; hint and + show only while small.
- [ ] 1280x720 and 1920x1080: centred, backdrop fills the screen.
- [ ] Stop Play while expanded: no hierarchy errors in the console.
