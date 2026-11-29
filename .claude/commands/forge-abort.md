---
description: 'Abort a FORGE session: write aborted.md, optionally clean up worktrees and branches.'
argument-hint: '<session-id>'
disable-model-invocation: true
---

# /forge-abort

Abort FORGE session: $ARGUMENTS

## What to do

1. Confirm with the user before any destructive operation. State which session, its current phase, and how many tasks are complete vs
   incomplete.
2. Ask for a reason. Write it into `.forge/sessions/<session>/aborted.md` along with an ISO timestamp, phase-at-abort, and task summary.
3. Ask the user what to do with in-flight work:
   - **Preserve as is**: leave branches and worktrees in place. The session is marked aborted; commits and worktrees remain.
   - **Clean up worktrees only**: follow the placement and identity algorithm in `.forge/workflows/README.md` to validate MAIN, `repo-id`
     and the namespace marker. Enumerate actual registrations with `git -C MAIN worktree list --porcelain`, confirm session ownership and
     show the exact absolute targets before removal. Run `git -C MAIN worktree remove` only for confirmed targets — never globs. Branches
     remain.
   - **Full cleanup**: remove worktrees AND delete `forge/<session>` and `forge/<session>--<task>` branches. Only if the user explicitly
     confirms with "yes, delete branches".
4. Append a final line to `status.md` if it exists: `aborted: <iso timestamp>, reason: <one line>`.

## Constraints

- **Never force-push.** If a `forge/<session>` branch has been pushed, do not modify the remote; only update local state.
- **Never lose work without confirmation.** For full cleanup, show the commit hashes that would be lost and require a second confirmation.
- **Keep `.forge/sessions/<session>/`** with its `aborted.md` marker. Only remove it on explicit user request.

## Output

Confirm the actions taken and remind the user that aborted sessions can technically be re-opened by removing `aborted.md` and resuming from
the last completed phase — but starting a fresh session is usually cleaner.
