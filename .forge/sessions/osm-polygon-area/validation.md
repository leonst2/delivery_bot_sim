# Validation — osm-polygon-area

- **Plan**: `.forge/sessions/osm-polygon-area/plan.md`
- **Validated at**: 2026-12-22T09:53:42Z
- **Verdict**: ok

## Issues

| Severity | Code | Task | File | Message |
| -------- | ---- | ---- | ---- | ------- |
| — | — | — | — | No issues found. |

<!-- Codes: DAG_CYCLE, DAG_MISSING_DEP, FILE_CONFLICT, BOUNDARY_NEW_PATH, BOUNDARY_INVALID, CATEGORY_INVALID, FIELD_MISSING, PARSE_ERROR -->

Checks run:

- **A. DAG:** every dependency names a task declared earlier; no cycles; every dependency sits in an earlier batch.
- **B. File conflicts:** no file is declared by two tasks of the same parallel batch (B1, B2, B3, B4, B5, B7, B10).
- **C. Boundaries:** every path is an existing file or a new file whose parent directory exists
  (`AreaMask.cs`, `AreaMaskTests.cs`, `OsmDataTests.cs`, `Augsburg_oldtownSim.unity`, `status.md`), except T20's new folders
  `Assets/City/Osm/augsburg_oldtown/` and `Assets/City/Augsburg_oldtown/`, which T20 opts into with `Creates directory: true`. No path
  leaves the repository or names a protected path.
- **D. Fields:** all 24 tasks have status, category (in the allowed set), depends on and files; every task is in exactly one batch.

## Summary

- Tasks: 24 · Batches: 11
- Errors: 0 · Warnings: 0
