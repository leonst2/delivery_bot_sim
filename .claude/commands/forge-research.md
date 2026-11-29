---
description: 'Research the chosen brainstorm option: read code, identify constraints, cite files.'
argument-hint: '<session-id>'
disable-model-invocation: true
---

# /forge-research

Investigate the chosen option for FORGE session: $ARGUMENTS

Follow `.forge/workflows/README.md` and `.claude/rules/forge-workflow.md`.

## What to do

1. Open `.forge/sessions/<session>/brainstorm.md`. Identify the option the user selected (look at `## Decision` or the user's note, or ask
   if it's unclear).
2. Read the relevant existing code. Look at: type signatures the change must respect, API contracts at module boundaries, tests that will
   need updating, performance budgets if any, lifecycle hooks, dependency injection points. For a broad codebase sweep you may delegate the
   search to the built-in `Explore` subagent and keep only its conclusions.
3. Read `.forge/templates/research.md` and use it as the structure for `.forge/sessions/<session>/research.md`.
4. Fill the template with concrete findings:
   - **Code map**: which files, modules, packages are involved. Cite paths.
   - **Contracts to respect**: type signatures, public APIs, schemas. Quote them verbatim where possible.
   - **Tests at risk**: which tests exist for the affected code paths. Will any need updating? Are any currently failing or flaky?
   - **External constraints**: third-party APIs, env vars, infra dependencies the change interacts with. Check external docs when relevant.
   - **Project specifics** (inside "Contracts to respect"): README topic table entries, frames (`To<FLU>()`, optical frames), asmdefs
     the code lives in, prefabs/scenes that change through the Editor, and anything in `ros2_ws/src/delivery_bot_core` (read-only:
     needed changes there are a follow-up in that repo).
   - **Open questions**: things you couldn't determine from reading code that the human needs to answer before planning. Don't guess.

## Constraints

- **No proposals.** Research describes what exists, not what to change. The plan phase makes proposals.
- **Cite everything.** Every claim about existing code includes a file path. Line ranges (`src/foo.ts:42-67`) where useful.
- **Don't expand scope.** Tangential code smells go into "Drive-by observations", not into the core findings.
- **Read-only on application code.** The only file you write is the research file.

## Output format

Write the research file. In chat, summarize the key findings in three to five bullet points and list the open questions. If there are open
questions, **wait for the user's answers** (record them in `research.md`) before suggesting `/forge-plan <session>`.

## Edge cases

- **Brainstorm missing.** Refuse and tell the user to run `/forge-brainstorm <topic>` first.
- **Skip research?** If the user explicitly asks to skip (trivial change), suggest `/forge-plan` but warn that planning without research
  often produces plans that miss constraints.
