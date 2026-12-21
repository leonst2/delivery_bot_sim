# Validation — osm-bridges-tunnels

- **Plan**: `.forge/sessions/osm-bridges-tunnels/plan.md`
- **Validated at**: 2026-12-21T23:10:00+01:00
- **Verdict**: ok

## Issues

| Severity | Code | Task | File | Message |
| -------- | ---- | ---- | ---- | ------- |
| —        | —    | —    | —    | no issues |

<!-- Codes: DAG_CYCLE, DAG_MISSING_DEP, FILE_CONFLICT, BOUNDARY_NEW_PATH, BOUNDARY_INVALID, CATEGORY_INVALID, FIELD_MISSING, PARSE_ERROR -->

## Checks

- **DAG:** 18 tasks, no cycles; every dependency names an earlier task in an earlier batch (T10 ← T6/B4, T8/B5, T9/B6;
  T12 ← T9/B6, T10/B7; T15 ← T13/B10, T14/B1).
- **File conflicts:** parallel batches B1 (T1, T2, T14), B2 (T3, T4) and B4 (T6, T7) have disjoint files. Shared files
  (SurfaceGenerator.cs: T5, T10; ZoneRasterizerTests.cs: T6, T9; SurfaceGeneratorTests.cs and ImportDeterminismTests.cs:
  T6/T8, T11) sit in different sequential batches.
- **Boundaries:** every existing path is tracked (`git ls-files`); the new files (BridgeModel.cs, BridgeOverrides.cs,
  BridgeModelTests.cs, BridgeOverridesTests.cs, status.md) have existing parent directories. No protected path is listed.
- **Fields:** every task has status, category (implementation/test/docs/chore), depends on and files; each task is in
  exactly one batch.

## Note (not a plan check)

T16–T18 need the augsburg_large area folder, city and scene (PR #136). The session branch `forge/osm-bridges-tunnels`
is based on `main` after #134–#136 were merged, so they are present.

## Summary

- Tasks: 18 · Batches: 14
- Errors: 0 · Warnings: 0
