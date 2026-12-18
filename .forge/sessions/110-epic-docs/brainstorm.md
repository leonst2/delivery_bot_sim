# Brainstorm — 110-epic-docs

> Divergent options. No commitments. No code.

## Topic

Sim issue #110: README and CLAUDE.md should describe the OSM import workflow (Overpass fetch, committed snapshot, importer), the zone
classes, the material/friction table and the crosswalk rule, so the feature can be used and extended without reading the importer.

## Context

Part of epic #103. Sessions 103, 108 and 109 already documented most of it as they went: the README section "OSM city import and
chunked map" has the fetch/import/export steps, the zone code table and the stack-side zone behaviour; the friction table lists the
Augsburg surfaces; CLAUDE.md has the OSM gotcha. Gaps: the crosswalk rule (which OSM tags make a crossing marked, how crossings become
strips, that only marked crosswalks are allowed), the classifier and `overrides.json` (format, where unclassified elements are listed),
and stale text (core#74 "pending" although merged; the known-limitation sentence that the route guide and core#66 goal snapping have
since addressed). Stacked on `forge/109-zone-violations`, which also edits the README.

## Options

### Option A: Fill the gaps in the existing README section

**Approach.** Add a short "Classification and the crosswalk rule" paragraph to "OSM city import and chunked map", fix the stale
sentences, and extend the CLAUDE.md OSM gotcha by one sentence (classifier rule table, overrides, crosswalk rule).

**Requires.** README.md, CLAUDE.md.

**Costs.** Small. The README section grows by about 15 lines.

**Enables.** Closes #110 with the docs where readers already look.

**Indicator.** ✅

---

### Option B: A separate `docs/osm-city.md`

**Approach.** Move the whole OSM section into its own document and link it from the README.

**Requires.** New docs folder, link updates in README, CLAUDE.md and the issues.

**Costs.** More churn, breaks the README anchor CLAUDE.md links to (`#osm-city-import-and-chunked-map`), a second place to keep current.

**Enables.** A longer guide with the full tag table.

**Indicator.** ⚠️

---

### Option C: Generate the tag table from `CityClassifier`

**Approach.** An editor menu writes the rule table as Markdown into the README.

**Requires.** New editor code and a test.

**Costs.** Code for a docs issue; the rule table is short and stable.

**Enables.** The table can't drift.

**Indicator.** ❌

## Recommendation

Option A.
