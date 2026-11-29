---
description: 'Produce a typed task DAG with parallel-batch hints for a FORGE session (runs as forge-architect).'
argument-hint: '<session-id>'
disable-model-invocation: true
---

# /forge-plan

Produce the plan for FORGE session: $ARGUMENTS

**Delegate this phase to the `forge-architect` subagent.** Pass it the session id and these instructions verbatim, then relay its summary.
If subagents are unavailable, act as `forge-architect` yourself (read `.claude/agents/forge-architect.md`). **No code is written in this
phase.**

## What to do

1. Read `.forge/sessions/<session>/brainstorm.md` and `.forge/sessions/<session>/research.md`. If research is missing, refuse and tell the
   user to run `/forge-research <session>` first.
2. Open `.forge/templates/plan.md` and use it as the structure for `.forge/sessions/<session>/plan.md`. Follow `.claude/rules/forge-plans.md`.
3. Decompose the chosen approach into tasks. Every task:
   - Has a unique id (`T1`, `T2`, ... or named like `T1-extract-config`).
   - States its title in imperative mood ("Add X", "Refactor Y", not "Adding X").
   - Lists its dependencies (`Depends on`) — other task ids it requires to have completed.
   - Lists its files (`Files`) — the relative paths it will modify.
   - Lists its category — one of `implementation`, `test`, `docs`, `refactor`, `chore`.
   - Has a status of `pending`.
   - Has a one-or-two paragraph description of intent. No code.
4. Group tasks into batches:
   - A batch is `sequential` if its tasks share files or have ordering constraints not captured by `Depends on`.
   - A batch is `parallel` if its tasks are independent and touch disjoint files.
   - Within a parallel batch, **no two tasks may declare the same file** — the validator will reject the plan.
   - Each batch has an id (`B1`, `B2`, ...) and a strategy.
5. Fill `## Manual checks` with what only a human can verify (Play mode, Scene view look, drive feel): one line each with scene,
   action, expected result and task id. Prefer an EditMode test task over a manual check wherever the logic can be tested.
6. Order batches by dependency. Batch N can only contain tasks whose dependencies are satisfied by tasks in batches 1..N-1.

## Constraints

- **Keep tasks small, cohesive and reviewable.**
- **Test tasks are first-class.** Every implementation task either has a sibling test task (different files) or carries a "tests included"
  note in its description.
- **Acknowledge what you removed.** Anything from research not addressed goes into `## Out of scope`.

## Output format

Write `plan.md`. In chat, summarize: total task count, batch structure (e.g. "3 batches: B1 sequential (2 tasks), B2 parallel (4 tasks), B3
sequential (1 task)"), and the longest critical path. Then suggest `/forge-validate <session>` as the next step.

## Edge cases

- **Single task.** One task, one batch (sequential), done.
- **Plan already exists.** Refuse to overwrite. Suggest `/forge-abort <session>` first if the user wants to restart, or edit `plan.md`
  manually if they want to refine.
