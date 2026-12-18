# Plan — 110-epic-docs

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Option A (sim issue #110, epic #103): fill the remaining doc gaps where readers already look, with the facts in `research.md`. Docs only.

## Tasks

### T1: Document classification, overrides and the crosswalk rule in the README; fix stale text

- **Status**: pending
- **Category**: docs
- **Depends on**: none
- **Files**: `README.md`

In "OSM city import and chunked map": a paragraph on the classifier (ordered rule table, first match wins), `overrides.json` (key,
values, underscore keys) and `import-summary.txt` (unclassified elements and problems); a paragraph on the crosswalk rule (marked tags,
3 m strips from crossing ways and nodes, 3 mm top, marked = zone 4 allowed, unmarked = zone 5 like the street, so the robot crosses
streets only at marked crosswalks). Replace the "pending core#74" note (merged) and update the known-limitation sentence: the route
guide removed the timeouts, goal snapping and the step zone check come with core#66 (PR #76), and the remaining limit is a passage on
the 2D route that the robot can't drive.

Why: these are the parts of #110 not yet written down.

### T2: Extend the CLAUDE.md OSM gotcha

- **Status**: pending
- **Category**: docs
- **Depends on**: none
- **Files**: `CLAUDE.md`

One or two sentences: classification is one ordered rule table in `CityClassifier` (first match wins); per-element fixes go into
`overrides.json`, never into `Generated/`; only marked crosswalks are allowed zones.

Why: agents extending the importer need the rule without reading the README section.

## Execution batches

| Batch | Tasks  | Strategy | Notes                                                        |
| ----- | ------ | -------- | ------------------------------------------------------------ |
| B1    | T1, T2 | parallel | Disjoint files (README vs CLAUDE.md); sequential in Mode B   |

## Manual checks

- [ ] T1 – the README renders; the anchor `#osm-city-import-and-chunked-map` still works from CLAUDE.md.

## Out of scope

- A separate docs page or a generated tag table (brainstorm options B, C).
- Core READMEs (changed in delivery_bot_core).
- Issues #111, #112.

## Rollback strategy

Revert the two commits.
