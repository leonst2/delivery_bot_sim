# Forge – AI workflow for delivery_bot_sim

Forge runs every task (usually a GitHub issue) through fixed phases. Each phase has its own subagent and writes
its result to a file in the task's **session**. `status.md` records where the session stands, so any agent or
team member can pick it up without asking again.

## Getting started

| What | Command |
| --- | --- |
| Start a new task / issue | `/forge #18` or `/forge <description>` |
| Continue a session | `/forge <session-id>`, or just `/forge` (lists open sessions) |
| Independent review (new chat!) | `/forge-review <session-id>` |
| Overview of all sessions | `/forge-status` |
| From a terminal | `claude --agent forge-architect` or `claude --agent forge-reviewer` |

The two **main agents** run in the main chat, not as subagents, because subagents can't start further subagents
and can't ask the user directly:

- **forge-architect** orchestrates understand → brainstorm → research → spec → implement → test.
- **forge-reviewer** validates the result independently afterwards. Ideally in a **new chat**, so it doesn't
  inherit the architect's assumptions.

## Phases

| # | Phase | Agent | File | Gate (waits for the user) |
| - | ----- | ----- | ---- | ------------------------- |
| 0 | Understand | forge-architect | `status.md` | Questions if goal or scope are unclear |
| 1 | Brainstorm | forge-brainstorm | `brainstorm.md` | **Yes**: user picks option A/B/C |
| 2 | Research | forge-research | `research.md` | Only if there are open questions |
| 3 | Spec | forge-planner | `spec.md` | **Yes**: user approves the spec |
| 4 | Implement | forge-implementer | `implementation.md` | Only if the plan doesn't work |
| 5 | Test | forge-tester | `test.md` | No |
| 6 | Review | forge-reviewer | `review.md` | **Yes**: on CHANGES REQUESTED, fix round (max. 2) |
| 7 | Wrap-up | forge-architect | `status.md` | **Yes**: commit / push / PR only after approval |

**Quick mode** for small things (typos, one-liners, doc fixes): brainstorm, research and spec are skipped, and the
session only has `status.md`, `implementation.md` and `review.md`. The architect says when it takes the shortcut.

## Session folder

```
.forge/
  README.md                 ← this spec
  templates/                ← templates for every session file
  sessions/
    18-minimap-bottom-left/ ← <issue>-<slug>; without an issue: <YYYY-MM-DD>-<slug>
      status.md             ← single source of truth: phase, decisions, done/open, next step
      brainstorm.md
      research.md
      spec.md               ← specification + implementation plan + acceptance criteria
      implementation.md     ← log per step, changed files, deviations
      test.md
      review.md             ← verdict + findings, one section per round
```

The session ID is also the branch name (repo convention, e.g. `18-minimap-bottom-left`). Sessions are committed,
so the team shares the context.

## Question protocol

Subagents can't ask the user directly. Instead:

1. The subagent writes its questions to the `## Questions` section of its file: numbered, each with 2–4 answer
   options and its recommendation.
2. It ends its reply with `STATUS: NEEDS_INPUT` (otherwise `STATUS: DONE` or `STATUS: BLOCKED`).
3. The architect asks the questions with `AskUserQuestion`, writes the answers to `## Answers` in that file and
   as decisions in `status.md`, and runs the subagent again if the answers change its result.

## Rules for all agents

- **Read `status.md` first**, then the file of the previous phase. Never ask again for something already written
  there.
- Session files are written in English. Talk to the user in the language they use.
- Only the architect writes `status.md` (or the reviewer in standalone mode). Subagents write only their own
  phase file; the implementer and tester also write code or tests.
- The project rules in `CLAUDE.md` always apply. In particular: no navigation logic in Unity C#, nothing changed
  in `ros2_ws/src/delivery_bot_core` (changes there → follow-up in the core repo), topics as in the README table,
  no hand edits in `Assets/DeliveryBot/RosMessages/`, no ML-Agents types.
- Report only what was actually checked. Anything that couldn't be run (Unity not open, Docker not running) is
  listed as **not verified** in `test.md` / `review.md`.
- Commit, push, PRs and issue comments only after the user explicitly approves.

## Checks in this project

| Change touches | Check |
| --- | --- |
| Unity C# | Compile errors via Unity MCP `Unity_GetConsoleLogs`; EditMode tests in `Assets/DeliveryBot/Tests/Editor` (code under test needs its own asmdef) |
| Play mode behaviour | Only with Unity in the foreground (Play mode doesn't advance otherwise) |
| URDF / meshes | `scripts/check_urdf_sync.sh` |
| ROS 2 in this repo (`docker/`, launch) | `docker compose -f docker/compose.yaml run --rm ros bash -c "cd /ws && colcon test && colcon test-result --verbose"` |
| Submodule pin | `scripts/check_core_build.sh` |
| Topics / bridge | `health_check` from CLAUDE.md, `ros2 topic echo` (mind latched topics) |
