# AGENTS.md

Primary instructions for AI coding assistants working in this repository. Read first, every session. Project architecture rules and
gotchas are in `CLAUDE.md` (they apply to every harness, not only Claude Code); `README.md` has the architecture diagram and the ROS topic
table.

## Project context

- **Language / stack**: Unity 6.3 (6000.3.26f1, URP), C# under `Assets/DeliveryBot/` (namespace `DeliveryBot`, one asmdef per testable
  module). ROS 2 Jazzy in Docker (`docker/`, `ros2_ws/`), connected over ROS-TCP-Connector v0.7.1. Navigation logic (C++/Python/Rust) lives
  in the shared submodule `ros2_ws/src/delivery_bot_core` and is changed only in its own repo. Unity only simulates.
- **Package manager**: Unity Package Manager (`Packages/manifest.json`, git pins); ROS side: the core dev image (no `rosdep install`).
- **Build**: no command-line build. Unity compiles on refresh; compile errors via Unity MCP `Unity_GetConsoleLogs` or Unity CLI
  `unity command console_status --format json` (needs the Editor open on this project). ROS image: `docker compose -f docker/compose.yaml build`.
- **Test**:
  - Unity EditMode tests (`Assets/DeliveryBot/Tests/Editor/<Topic>/`, own test asmdef):
    `unity command run_tests editor --timeout 400 --format json` (or the Unity MCP Test Runner).
  - ROS workspace: `docker compose -f docker/compose.yaml run --rm ros bash -c "cd /ws && colcon test && colcon test-result --verbose"`.
  - Submodule pin: `scripts/check_core_build.sh` (Docker).
- **Lint**: none. **Format**: none enforced; match the surrounding code (4-space C#, Allman braces, `[SerializeField] private` fields).
- **Type check**: the Unity compile (see Build).
- **Run locally**: `docker compose -f docker/compose.yaml up -d`, then Play mode in Unity (`Scenes/CitySim.unity`, or `Scenes/DriveTest.unity`
  for quick drive/sensor tests). Play mode only advances while Unity is the focused app.
- **CI commands** (must pass before merge): `scripts/check_urdf_sync.sh` (every push); for `docker/**` or `ros2_ws/**` changes the image
  build, `colcon test` and the endpoint/stack `health_check` from `.github/workflows/docker.yml`. Unity tests don't run in CI, so they must
  be run locally and reported.
- **Module / dependency boundaries**: Unity C# does physics, sensors, state and actuation only (no perception, mapping, planning or grid-step
  logic). Never edit `ros2_ws/src/delivery_bot_core/`, `Assets/DeliveryBot/RosMessages/` (generated), `DeliveryBot.prefab` (written by the
  setup window) or `Assets/URDF/{meshes,Materials}/` (importer output); `.claude/settings.json` denies edits there. Code under test needs its own
  asmdef, because test assemblies can't reference `Assembly-CSharp-Editor`. Topic names/types are fixed by the README table.
- **Default branch**: `main`

## Forge settings

- **repo-id**: `delivery-bot-sim` — used for `$HOME/.forge/worktrees/<repo-id>/`. Never derive it from the cwd.
- **Worktrees**: disabled (always Mode B). A worktree is a second Unity project: it needs its own Editor instance and a full `Library/`
  reimport, and the Unity CLI/MCP checks talk to the Editor of the main checkout. Tasks therefore run sequentially on `forge/<session>`;
  `parallel` batches are still allowed in plans (they document independence) but execute one task after another.

## House rules

1. **No code without a plan.** For any change touching more than one file or more than a single function, run `/forge-brainstorm` then
   `/forge-research` and `/forge-plan` before writing code. Single-file trivial edits (typos, doc fixes) are exempt.
2. **State lives in `.forge/sessions/<id>/`**, never in chat. If you can't find a session's plan on disk, it doesn't exist.
3. **Tasks declare their files.** Every task in a plan lists the files it intends to modify. Editing a file not in its `Files` is a boundary
   violation. Unity `.meta` files follow their file or folder implicitly; assets changed through the Editor (prefabs, scenes) must be listed
   like any other file.
4. **Parallel batches do not share files.** The validator refuses any plan where two tasks in the same parallel batch touch the same file.
5. **Reviewer gates before merge.** A task cannot be integrated into the session branch until the reviewer agent (or a human) approves it.
   What only a human can check (Play mode, Scene view) is collected under `## Manual checks` in `status.md` and done before the PR.
6. **Conventional commits.** Every commit message follows `type(scope): subject`; Forge tasks append `(forge: <session>/<task-id>)`. No
   `Co-Authored-By` trailer.

## FORGE workflow at a glance

| Phase      | Command             | Writes                                      | Reads                      |
| ---------- | ------------------- | ------------------------------------------- | -------------------------- |
| Brainstorm | `/forge-brainstorm` | `.forge/sessions/<id>/brainstorm.md`        | repo context               |
| Research   | `/forge-research`   | `.forge/sessions/<id>/research.md`          | brainstorm.md, repo        |
| Plan       | `/forge-plan`       | `.forge/sessions/<id>/plan.md`              | brainstorm.md, research.md |
| Validate   | `/forge-validate`   | `.forge/sessions/<id>/validation.md`        | plan.md                    |
| Execute    | `/forge-execute`    | code, then `.forge/sessions/<id>/status.md` | plan.md, validation.md     |
| Status     | `/forge-status`     | nothing (read-only)                         | all sessions               |
| Diff       | `/forge-diff`       | nothing (read-only)                         | git, plan.md               |
| Abort      | `/forge-abort`      | `.forge/sessions/<id>/aborted.md`           | plan.md                    |

Normative contract: `.forge/workflows/README.md`. Phase guidance: `.claude/rules/forge-workflow.md`.

## Agents

- **`forge-architect`** — plans only, never writes code.
- **`forge-implementer`** — implements one task at a time, never replans.
- **`forge-reviewer`** — reviews tasks, never edits code.

Pick the right agent for the right phase. Mixing them defeats the workflow.

## When to break the workflow

- **Single-file trivial edits.** Just do it.
- **Emergencies.** Hotfix first, retrospective in a session afterward.
- **Spikes.** Throwaway exploratory code in a `spike/<name>` branch is fine; just don't merge the spike into the trunk.

For everything else, follow the workflow.
