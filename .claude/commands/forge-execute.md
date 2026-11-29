---
description: 'Dispatch a validated FORGE plan: process batches in dependency order, implement and review every task.'
argument-hint: '<session-id>'
disable-model-invocation: true
---

# /forge-execute

Execute the validated plan for FORGE session: $ARGUMENTS

You are dispatching, not coding. Each task is handed to the `forge-implementer` subagent. Each completed task is handed to the
`forge-reviewer` subagent. You orchestrate. Follow `.forge/workflows/README.md` (especially "Global worktree placement and identity" and
"Universal safety and quality requirements").

## Preconditions

1. `.forge/sessions/<session>/plan.md` exists.
2. `.forge/sessions/<session>/validation.md` exists and has verdict `ok` or `warnings`.
3. If verdict is `warnings`, confirm the user has acknowledged them.
4. The repo is on a clean working tree (`git status --porcelain` empty). If not, refuse. (Unity sometimes rewrites scenes or
   ProjectSettings just by being open: show the user the list and let them decide; never discard it yourself.)
5. The Unity Editor is open on this project (`unity status --format json`, or the Unity MCP tools) if any task touches `Assets/`;
   otherwise compile and EditMode checks can't run. Say so and ask whether to continue with those checks marked not verified.

## Execution

### Setup

1. Determine execution mode and tell the user which one you chose. **This repo: Mode B** (`AGENTS.md` → Forge settings).
   - **Mode A (worktrees)**: if `git worktree` works and the user hasn't disabled it, use worktrees for parallel batches.
   - **Mode B (sequential)**: otherwise, run every task on the single session branch.
2. Mode A only: resolve MAIN, the `repo-id` from `AGENTS.md` and the absolute GLOBAL path `$HOME/.forge/worktrees/<repo-id>` with the
   placement and identity algorithm. Validate/create `.forge-repository.md` and check actual registrations before reuse. Never create local
   or nested worktrees.
3. Create session branch `forge/<session>` off the repo's default branch. If it already exists, reuse it.
4. Create `.forge/sessions/<session>/status.md` from `.forge/templates/status.md` if missing, and append:
   `started: <iso timestamp>, mode: A|B, base: <default branch>`.

### Per batch

1. Read the batch from the plan, in order.
2. For each task in the batch:
   - Mode A parallel: create a worktree at the resolved absolute `GLOBAL/<session>/batch-<n>/<task-id>/` on branch
     `forge/<session>--<task-id>`, based off the session branch.
   - Mode A sequential or Mode B: stay on the session branch.
3. Hand the task to `forge-implementer` with: the task definition, the path to `research.md`, the absolute working directory, and the rule
   that it must not edit files outside the task's `Files`. For parallel batches, launch the implementers for that batch concurrently.
4. After the implementer commits, hand the commit range/diff and task definition to `forge-reviewer`.
   - `VERDICT: CHANGES_REQUESTED` → pass the findings back to `forge-implementer`, then review again. After 2 unsuccessful rounds, stop and
     ask the user.
   - `VERDICT: ESCALATE` → pause and ask the user.
5. On approval:
   - Mode A parallel: merge the task branch into the session branch via `git merge --no-ff`. Archive the worktree via
     `git -C MAIN worktree move` to `GLOBAL/<session>/archived/batch-<n>/<task-id>/` after asking the user to authorize the move.
   - Mode A sequential / Mode B: the commit is already on the session branch.
6. Ensure the task's status is `done` in `plan.md` and a status line is in `status.md`. Copy manual checks the reviewer listed into
   `status.md` → `## Manual checks`.

### After all batches

Run the `/forge-diff` cross-reference; scope leaks stop the wrap-up and go to the user. If `## Manual checks` has open items,
show them as a checklist and wait for the user's results (a failure becomes a new task via the user, like `CHANGES_REQUESTED`).
Then write the `## Completion` block in `status.md`: tasks completed, files touched, total commits. Commit the session artifacts. Then offer
to push the session branch and open a PR with `gh pr create --base <default branch> --title "[<session>] <summary>"` linking the plan file;
the body also lists the checks that ran, the manual checks with their result and `Closes #<n>` if the session came from an issue.
Pushing and opening the PR require the user's go-ahead (Claude Code asks again; that's intended).

## Constraints

- **Implementer never replans.** If the implementer surfaces an unforeseen problem, pause; the user decides whether to (a) extend the task
  in `plan.md`, (b) split into a follow-up session, (c) abort.
- **Reviewer never edits.** Requested changes are applied by the implementer.
- **No silent scope expansion.** Any edit to a file not in the task's `Files` triggers an immediate pause and surfaces to the user.
- **Failure is local.** A failed task in batch N does not corrupt completed tasks in batches 1..N-1.
- **Never** force-push or delete branches/worktrees without explicit confirmation.

## Output format

Continuously update `status.md`. In chat, narrate progress at batch boundaries, not task boundaries. After completion, give the user a final
summary and the suggested next step.
