# Status — minimap-zoom

- T1 done: zoom, pan and aspect-aware maximize helpers in MinimapGeometry.
- T2 done: tests for the new helpers (Unity Test Runner could not run, the editor is in Play mode; logic checked in a standalone dotnet harness).
- T3 done: maximized minimap uses the content aspect, wheel zoom about the cursor, right/middle drag pan (compile-checked with dotnet build of Assembly-CSharp; Unity editor was unresponsive in Play mode).
