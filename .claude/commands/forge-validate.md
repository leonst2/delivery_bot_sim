---
description: 'Run static checks on a FORGE plan: DAG, file conflicts, boundaries, categories.'
argument-hint: '<session-id>'
disable-model-invocation: true
---

# /forge-validate

Validate the plan for FORGE session: $ARGUMENTS

## What to do

1. Open `.forge/sessions/<session>/plan.md`. If it doesn't exist, refuse and direct the user to `/forge-plan`.
2. Parse the plan into typed structures (tasks, batches). If parsing fails, write the parse error to `validation.md` and stop.
3. Run these checks (use `git ls-files` / `ls` to check paths; don't guess):

   **A. DAG check.** Build the task dependency graph. Detect cycles. Detect missing dependencies (a dependency referencing an undeclared
   task id, or a task declared later in the plan). Detect batch ordering violations (a task in batch N depending on a task in batch ≥ N
   of a parallel batch, or in a later batch).

   **B. File conflict check.** For each batch with strategy `parallel`, build the per-file owner set. Any file with more than one owner is
   a conflict. Emit one issue per conflicting file with the list of owning tasks.

   **C. Boundary check.** For each task, verify every path in `Files` is either:
   - an existing file in the repo, or
   - a new file whose parent directory exists in the repo, or
   - a path explicitly opted into via a `creates_directory: true` marker on the task.

   Files that point at random new paths produce a warning, not an error. Paths outside the repository are errors.

   **D. Category / field check.** Every task has all required fields and a category in {`implementation`, `test`, `docs`, `refactor`,
   `chore`}. Every task appears in exactly one batch.

4. Write `.forge/sessions/<session>/validation.md` from `.forge/templates/validation.md`:
   - Header: session id, plan path, timestamp.
   - Verdict: `ok`, `warnings`, or `errors`.
   - Issues table: severity, code, task_id, file, message.
   - Summary counts.

## Verdict rules

- **`ok`**: zero errors, zero warnings. Execute is unblocked.
- **`warnings`**: zero errors, one or more warnings. Execute requires human ack.
- **`errors`**: one or more errors. Execute is blocked.

## Output format

In chat, state the verdict and list errors prominently. If `ok`, suggest `/forge-execute <session>`. If `warnings`, list them and ask the
user to ack before suggesting execute. If `errors`, list them and direct the user back to the plan to fix.

## Constraints

- **No fixes.** Validate reports problems; it does not edit the plan.
- **Idempotent.** Running validate twice on an unchanged plan produces identical output. Timestamps only in the header.
