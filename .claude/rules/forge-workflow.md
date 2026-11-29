# FORGE workflow — detailed instructions

These apply across the repository. Internalize before suggesting code changes that span more than one file. The normative contract is
`.forge/workflows/README.md`; this file is the phase-by-phase guidance.

## The phases

### 1. Brainstorm — `/forge-brainstorm <topic>`

Output: `.forge/sessions/<id>/brainstorm.md` from `.forge/templates/brainstorm.md`.

Purpose: **divergence**. Surface multiple ways to approach the problem. List at least three options unless the problem is genuinely
single-path. Each option states its trade-offs and what it would cost. No code, no plan.

Anti-pattern: jumping to "the obvious answer". If you find yourself doing this, force one alternative even if it feels artificial.

### 2. Research — `/forge-research <session>`

Output: `.forge/sessions/<id>/research.md` from `.forge/templates/research.md`.

Purpose: **investigate** the chosen direction. Read the relevant existing code. Identify constraints: API contracts, lifecycle hooks, type
signatures, performance budgets, tests that will need updating. Cite file paths and line ranges. Describe what exists — don't propose
changes.

Skip only when the change is trivially scoped (a typo, a renamed variable, a clear bug fix).

### 3. Plan — `/forge-plan <session>` (runs as `forge-architect`)

Output: `.forge/sessions/<id>/plan.md` from `.forge/templates/plan.md`.

Purpose: **typed task list** organized into `sequential` or `parallel` batches. Rules:

- Keep tasks small, cohesive and reviewable.
- Parallel batches do not share files.
- Cycles are forbidden. A task can only depend on tasks declared earlier in the plan.
- Every task has a category. No code in the plan.

### 4. Validate — `/forge-validate <session>`

Output: `.forge/sessions/<id>/validation.md` from `.forge/templates/validation.md`.

Static checks: DAG (no cycles, no missing deps), file conflicts in parallel batches, path boundaries, categories/required fields. Verdict
`ok`, `warnings` (needs human ack) or `errors` (blocks execution). Validation never fixes the plan.

### 5. Execute — `/forge-execute <session>`

Output: code commits per task, plus `.forge/sessions/<id>/status.md`.

- **This repo uses Mode B** (`AGENTS.md` → Forge settings: worktrees disabled, because of Unity). Mode A is described for
  completeness.
- **Mode A — worktrees** (preferred when `git worktree` is available): task worktrees live under
  `$HOME/.forge/worktrees/<repo-id>/<session-id>/batch-<n>/<task-id>/`, following the placement and identity algorithm in
  `.forge/workflows/README.md`. Parallel tasks run concurrently in distinct worktrees. After a batch passes review, merge task branches into
  the session branch and archive via Git.
- **Mode B — sequential single-branch**: every task runs sequentially on the session branch.

Each task is implemented by `forge-implementer` and then reviewed inline by `forge-reviewer` before it is integrated.

### 6. Status / Diff / Abort

- `/forge-status` — read-only summary of all sessions.
- `/forge-diff <session>` — cumulative diff vs base, cross-referenced against the plan (scope leaks, missed promises).
- `/forge-abort <session>` — writes `aborted.md`, optionally cleans up worktrees/branches after explicit confirmation.

## Session lifecycle

```
created ──▶ brainstorming ──▶ researching ──▶ planning ──▶ validated ──▶ executing ──▶ reviewing ──▶ merged ──▶ archived
                                                   │
                                                   └──▶ aborted (terminal)
```

A session moves forward by running the next phase's command. It moves backward only by aborting and starting over.

## Conventions

- **Session id**: short kebab-case, descriptive. No timestamps. From a GitHub issue: prefix the number (`52-sim-locations`).
- **Branches**: session `forge/<session-id>`; task branches `forge/<session-id>--<task-id>` (`--`, not `/`: Git can't hold
  both `forge/x` and `forge/x/T1` as refs).
- **Commits**: `feat(payment): retry transient gateway errors (forge: payment-retry-fix/T2)`.
- **PR titles**: `[<session-id>] <title>`. PR bodies link the plan file.
