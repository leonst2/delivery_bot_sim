# Forge workflow contract

This directory is the normative, harness-neutral definition of this repository's Forge process. `AGENTS.md` and native harness files (Claude
Code, OpenCode, Copilot, …) are discovery/command adapters. They may translate invocation syntax, but must not redefine phases, task schema,
safety rules or execution behavior.

## Supported harnesses

- Claude Code: `CLAUDE.md` (imports `AGENTS.md`), `.claude/commands/forge-*.md`, `.claude/agents/forge-*.md`, `.claude/rules/forge-*.md`.
- Other harnesses (OpenCode, Copilot, Codex): `AGENTS.md`; add native adapters as needed, following "Harness adapter acceptance" below.

Harness command spelling and delegation capabilities differ. Each adapter must invoke or load this contract and the canonical phase/template
material rather than assume another harness supports the same syntax. Absence of a CLI, MCP server, or subagent feature must not prevent a
harness from following the process. Where a harness lacks role-specific agents, the primary agent performs the same bounded role itself.

## Phases and canonical state

Forge sessions live in `.forge/sessions/<id>/`. The committed session artifacts are the shared, reviewable state; ephemeral worktrees live
outside the repository under `$HOME/.forge/worktrees/<repo-id>/`. A session typically contains:

1. `brainstorm.md` — divergent approaches and human-selected direction.
2. `research.md` — code/doc evidence, constraints, risks and actionable findings.
3. `plan.md` — typed task graph, declared files, dependencies and ordered batches.
4. `validation.md` — static plan checks and verdict.
5. `status.md` — execution progress, verification, commits and PR handoff.

`aborted.md` records an explicitly aborted session. Do not overwrite non-empty session artifacts without asking. Harness adapters must
preserve user decisions and must not synthesize approvals.

Each phase has one responsibility:

- **Brainstorm** explores materially distinct approaches; it does not commit to implementation or produce tasks.
- **Research** investigates the chosen direction with local-first evidence and relevant external docs; it does not implement or make
  unapproved design decisions.
- **Plan** creates small, independently verifiable tasks with exact file lists and a dependency DAG.
- **Validate** checks task metadata, DAG, batches, path boundaries, file conflicts and execution readiness without fixing the plan silently.
- **Execute** follows validated batches in order, observes declared file boundaries, verifies and reviews each task, and records durable
  progress.
- **Status/Diff** are read-only summaries and scope audits.
- **Abort** records the reason and preserves work unless the user explicitly confirms cleanup; destructive cleanup requires separate
  confirmation.

Use `.forge/templates/` as the source for session artifact structure.

## Global worktree placement and identity

Use this algorithm for creation, reuse, archival and cleanup, regardless of harness or current working directory:

1. **Identify MAIN.** Resolve `git rev-parse --path-format=absolute --git-common-dir` from the active checkout. Validate it against the
   primary (first) entry of `git worktree list --porcelain`: that checkout must resolve to the same common directory, and the active
   checkout must be registered. MAIN is that primary checkout. A linked checkout's `show-toplevel` alone does not identify MAIN.
2. **Resolve the namespace.** Use the explicit stable `repo-id` from `AGENTS.md` ("Forge settings"), never the cwd basename or remote name.
   Expand HOME and resolve the absolute GLOBAL path `$HOME/.forge/worktrees/<repo-id>`. Its `.forge-repository.md` marker must record MAIN
   and the common directory. Before reuse, compare the marker with actual Git registrations; refuse a conflicting clone, missing marker in an
   occupied namespace, unsafe symlink redirection or occupied destination. A new empty namespace gets the marker written before first use.
   Leave other namespaces untouched.
3. **Place checkouts.** Task checkouts go to `GLOBAL/<session>/batch-<n>/<task-id>`, archives to
   `GLOBAL/<session>/archived/batch-<n>/<task-id>`. Resolve every path to an absolute path before passing it to Git or an agent; reject any
   destination inside MAIN or any linked worktree. Never use repository-local or session-local worktree storage. Parallel tasks require
   distinct checkouts.
4. **Discover and clean up via Git.** Find existing worktrees with `git -C MAIN worktree list --porcelain`, not globs or assumed directory
   shapes. Confirm session/task ownership before selecting a cleanup target. Archive via `git -C MAIN worktree move` and remove via
   `git -C MAIN worktree remove`, with explicit authorization; never relocate or delete checkout directories manually.

Source lookup stays relative to the active checkout; task cwd is the assigned checkout's absolute path. Neither determines storage or
repository identity. This placement contract does not relax the clean-checkout, dedicated-branch, review or Git-authorization requirements.

## Universal safety and quality requirements

- No non-trivial code change without brainstorm/research/plan/validation, unless the user explicitly requests an emergency bypass.
- The plan is the approved implementation boundary. Do not edit undeclared files, silently replan, or make two parallel tasks own the same
  file.
- Work on a dedicated `forge/<session>` branch and isolated task/batch branch or worktree; never implement directly on the base branch.
  Confirm a clean checkout before creating execution state.
- Prefer a plain Git worktree for batch isolation. If worktrees are unavailable or unsuitable, execute tasks sequentially on the session
  branch.
- Never force-push, use destructive cleanup, or delete user work without explicit confirmation. Keep unrelated changes intact.
- Test implementation changes appropriately, run repository-required checks, and obtain a reviewer or explicit human review before
  integrating a task.
- Commits follow Conventional Commits and identify the Forge session/task: `type(scope): subject (forge: <session>/<task-id>)`.
- Keep secrets, credentials and private endpoint values out of session artifacts, logs, commits and PRs.
- At completion, provide a reviewable PR or draft PR against the repository's default branch unless the user explicitly requests a
  documented bypass.

## Harness adapter acceptance

Every native adapter must:

1. Be discoverable through that harness's documented project-level location and syntax.
2. Accept/pass a session identifier or topic without changing canonical `.forge/sessions/<id>/` paths.
3. Refer to this contract and the relevant phase/template rather than embedding divergent copies.
4. Preserve no-code planning, human approval, file boundary, test, reviewer and cleanup rules.
5. Describe native command spelling accurately.
