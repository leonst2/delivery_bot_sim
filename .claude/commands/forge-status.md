---
description: 'Read-only summary of all FORGE sessions.'
disable-model-invocation: true
allowed-tools: Read, Glob, Grep, Bash(ls *), Bash(git log *), Bash(stat *), Bash(git branch *)
---

# /forge-status

Summarize all FORGE sessions.

## What to do

1. List directories under `.forge/sessions/`.
2. For each session, determine its phase by which files exist:
   - has `spec.md` → **legacy** (pre-kit format; show the `Current phase` field of its `status.md` instead)
   - has `aborted.md` → **aborted**
   - has `status.md` with a completion block → **merged**
   - has `status.md` but no completion → **executing**
   - has `validation.md` with verdict `ok` or `warnings` → **validated**
   - has `validation.md` with verdict `errors` → **invalid (blocked)**
   - has `plan.md` only → **planned**
   - has `research.md` only → **researching**
   - has `brainstorm.md` only → **brainstorming**
   - nothing → **empty (created)**
3. For executing/merged/aborted sessions, also parse `plan.md` to count tasks: done / in_progress / pending / aborted.
4. Get the last-modified time of each session (latest `git log -1 --format=%cI -- <dir>`, or file mtime if uncommitted).

## Output

A table in chat:

| Session | Phase | Tasks (done/total) | Last update |
| ------- | ----- | ------------------ | ----------- |

Below the table, highlight: open `## Manual checks` in executing sessions, sessions stuck in `errors`, sessions inactive for more than 14 days (consider aborting), sessions currently
`executing`.

## Constraints

- **Read-only.** Never edit any session file from a status call.
- **Fast.** Don't read every status.md fully; just verdicts, completion markers and timestamps.
