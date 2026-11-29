---
description: 'Start a new FORGE session: brainstorm divergent options for a topic.'
argument-hint: '<topic> [session-id: <id>]'
disable-model-invocation: true
---

# /forge-brainstorm

Start a new FORGE session for: $ARGUMENTS

Follow `.forge/workflows/README.md` and `.claude/rules/forge-workflow.md`.

## What to do

0. If the topic is a GitHub issue reference (`#42`), read it with `gh issue view 42 --comments` first, link it in the Context
   section, and prefix the session id with the number (`42-<slug>`).
1. Generate a session id from the topic — short, kebab-case, descriptive. Examples: `auth-refactor`, `dashboard-i18n`, `payment-retry-fix`.
   If the user provided an explicit session id (`session-id: foo` in the topic), use that.
2. Create the session directory: `.forge/sessions/<session-id>/`.
3. Read `.forge/templates/brainstorm.md` and use it as the structure for `.forge/sessions/<session-id>/brainstorm.md`.
4. Fill the template with **at least three distinct options** for approaching the topic. If you cannot find three genuinely different
   options, explain why in the "Considered and rejected" section — but force yourself to try.
5. For each option, state:
   - **The approach** in one paragraph.
   - **What it requires** (new code, new dependencies, changes to existing contracts).
   - **What it costs** (engineering time, risk, performance impact, maintenance burden).
   - **What it enables** (downstream possibilities, future flexibility).
   - **A recommendation indicator**: ✅ if you'd reach for this first, ⚠️ if it's a fallback, ❌ if it's a non-starter you're listing for
     completeness.
6. End the file with a `## Recommendation` section: one paragraph, your top pick, and the single most important reason. The recommendation
   is non-binding — the human decides which option moves to research.

## Constraints

- **No code.** Brainstorms describe options, not implementations. No code blocks longer than three lines.
- **No plan.** Do not produce task lists or batches.
- **Stay shallow.** A brainstorm should be readable in three minutes. If you're past 500 words per option, you're probably already planning.
- **Read-only on application code.** The only file you write is the brainstorm.
- **Project rules.** Check every option against the architecture rules in `CLAUDE.md` (Unity only simulates, nothing in the
  submodule, topics per README table, setup window owns `DeliveryBot.prefab`). An option that breaks one is ❌ or names the follow-up
  it needs (e.g. a change in delivery_bot_core).

## Output format

Write the brainstorm file. Do not output its contents in chat — point the user at the file path and ask them to read it and choose an
option. When they choose, record it in the `## Decision` section. Then suggest `/forge-research <session-id>` as the next step.

## Edge cases

- **Session already exists.** If `.forge/sessions/<session-id>/` is non-empty, do NOT overwrite. Ask the user if they want to continue the
  existing session or pick a new id.
- **Topic is genuinely single-path.** Say so explicitly in the brainstorm, list the one option, and recommend jumping straight to
  `/forge-plan` (research is still recommended for multi-file changes).
