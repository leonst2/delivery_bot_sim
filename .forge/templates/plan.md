# Plan — <session-id>

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

<one paragraph: what this plan accomplishes>

## Tasks

### T1: <Title in imperative mood>

- **Status**: pending
- **Category**: implementation | test | docs | refactor | chore
- **Depends on**: none
- **Files**: `path/to/file.ext`, `path/to/other.ext`
<!-- optional: - **Creates directory**: true  (new folder; .meta files never need listing) -->

<one or two paragraphs of intent. What this task accomplishes and why. No code.>

### T2: <Title>

- **Status**: pending
- **Category**:
- **Depends on**: T1
- **Files**: `...`

<description>

### T3: <Title>

- **Status**: pending
- **Category**:
- **Depends on**: T1
- **Files**: `...`

<description>

<!-- add more tasks as needed -->

## Execution batches

| Batch | Tasks  | Strategy   | Notes                                |
| ----- | ------ | ---------- | ------------------------------------ |
| B1    | T1     | sequential | Foundation task; everything depends  |
| B2    | T2, T3 | parallel   | Disjoint files, can run concurrently |
| B3    | ...    | ...        | ...                                  |

## Critical path

<list the longest dependency chain. This is the minimum sequential time>

T1 → T2 → ... (N tasks)

## Manual checks

<only what a human must verify, e.g. Play mode or Scene view. One line each: task id – scene/menu – action – expected result. Or "none">

- [ ] T? – <scene> – <action> – <expected>

## Out of scope

<things the research surfaced that this plan deliberately doesn't address. List them so they're traceable in follow-up sessions>

## Rollback strategy

<how would we undo this if it ships and goes wrong? feature flag? revert PR? data migration reversal?>
