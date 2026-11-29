---
description: 'Show the cumulative diff of a FORGE session vs its base branch, cross-referenced against the plan.'
argument-hint: '<session-id>'
disable-model-invocation: true
allowed-tools: Read, Glob, Grep, Bash(git diff *), Bash(git log *), Bash(git show *)
---

# /forge-diff

Show the cumulative diff for FORGE session: $ARGUMENTS

## What to do

1. Determine the session's base branch from `status.md` (logged at session start). Fall back to the repo's default branch.
2. Run `git diff --stat <base>...forge/<session>` and `git diff --name-only <base>...forge/<session>` (three dots).
3. Cross-reference against `plan.md`:
   - For each task with status `done`, list the files it claimed and verify the diff actually changed those files (and ideally only those).
   - Flag any file in the diff that is NOT listed in any completed task's `Files` — **scope leaks** (ignore `.forge/sessions/<session>/*`).
   - Flag any file in a completed task's `Files` that does NOT appear in the diff — **missed promises**.

## Output

1. **Summary line**: N files changed, N insertions, N deletions, across N tasks.
2. **Per-task block**: task id, files claimed, files actually touched, mismatch flag if any.
3. **Scope leaks** (if any) — the high-risk section.
4. **Missed promises** (if any).
5. **Diff itself**: only if shorter than ~200 lines; otherwise tell the user to run `git diff <base>...forge/<session>`.

## Constraints

- **Read-only.**
- **Don't summarize the diff content unless asked.** The value is the cross-reference against the plan.
