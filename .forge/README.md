# `.forge/` directory

State for FORGE sessions. Every session is a directory under `sessions/<id>/`.

## Layout

```
.forge/
├── README.md           # This file
├── templates/          # Source templates for new sessions
│   ├── brainstorm.md
│   ├── research.md
│   ├── plan.md
│   ├── validation.md
│   └── status.md
├── sessions/           # One directory per session
│   └── <session-id>/
│       ├── brainstorm.md
│       ├── research.md
│       ├── plan.md
│       ├── validation.md
│       ├── status.md
│       └── aborted.md  # only if the session was aborted
└── workflows/          # Shared workflow contract (README.md)

$HOME/.forge/worktrees/<repo-id>/  # Outside the repository
├── .forge-repository.md           # Primary/common-dir binding for <repo-id>
└── <session-id>/
    ├── batch-<n>/
    │   └── <task-id>/             # Task checkout
    └── archived/
        └── batch-<n>/
            └── <task-id>/
```

`<repo-id>` is the stable id declared in `AGENTS.md` under "Forge settings".

## Conventions

- **Session ids** are short kebab-case strings: `auth-refactor`, `payment-retry`, `dashboard-i18n`. Avoid timestamps and avoid `feat/`
  prefixes. From a GitHub issue, prefix the issue number: `52-sim-locations`.
- **Legacy**: `sessions/52-sim-locations/` predates this kit (spec/implementation/test/review files) and is kept as history.
- **Session artifacts are committed to git.** Brainstorms, research notes, plans, validation reports and execution status are shared,
  reviewable project state. Do not place credentials, personal scratch notes, endpoint secrets or unrelated user data in them.
- **Worktrees are ephemeral and external.** Use `$HOME/.forge/worktrees/<repo-id>/` following the shared
  [placement and identity algorithm](workflows/README.md#global-worktree-placement-and-identity). Resolve absolute paths before use; never
  nest checkouts or store them in repository/session directories. Worktree storage is not a session artifact.
- **One session per task.** If a session grows past ~20 tasks, you're probably trying to do too much in one go — abort and split into
  multiple sessions.

## Git ignore policy

Session artifacts are versioned and are not ignored. As a safety net against accidental local checkouts, `.gitignore` contains:

```
.forge/worktrees/
```

## See also

- `AGENTS.md` (repo root) — primary instructions for AI agents (harness-neutral).
- `CLAUDE.md` (repo root) — Claude Code adapter; imports `AGENTS.md`.
- `.claude/commands/forge-*.md` — Claude Code slash commands per phase.
- `.claude/agents/forge-*.md` — Claude Code subagents (architect, implementer, reviewer).
- `.claude/rules/` — path-scoped rules (`forge-plans.md` for `.forge/**`, `forge-workflow.md` for everything).
- `.claude/settings.json` — `deny` for protected paths, `ask` for push/PR/comments, `allow` for read-only checks.
