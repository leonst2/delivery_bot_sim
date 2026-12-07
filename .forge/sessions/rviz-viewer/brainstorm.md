# Brainstorm — rviz-viewer

> Divergent options. No commitments. No code.

## Topic

Run RViz next to the simulation and see everything the stack publishes, from the Mac, with one command.

## Context

delivery_bot_core#6 adds `/viz/*` markers, `delivery_bot_viz/rviz/delivery_bot.rviz` and a viewer image
(`docker/viz/` in the core repo, branch `feat/6-viz`). This repo has no way to start it, there's no native ROS 2 on the
Mac, and `docker/sim.launch.py` always starts the stack with `localization:=mcl`. MCL needs `/map`, but the map server
(core#12) is still a stub, so there's no `map → odom` and RViz's fixed frame `map` shows nothing. The user asked for
an RViz setup that shows every published topic (2026-12-07).

## Options

### Option A: Viewer container with noVNC (browser)

**Approach.** A `viz` service in `docker/compose.yaml` (profile `viz`) builds the core's `docker/viz` image. It runs
on host networking next to `ros` and serves RViz at http://localhost:6080. `sim.launch.py` passes `viz` and
`localization` through to the stack.

**Requires.** The compose service, launch arguments and docs. A core pin bump that contains `docker/viz`.

**Costs.** One more image (~1 GB). Software OpenGL is slower than native.

**Enables.** Works without host installs and on any OS with Docker. The same image serves the physical robot later.

**Indicator.** ✅

---

### Option B: XQuartz window

**Approach.** rviz2 in the container draws to XQuartz on the Mac through `DISPLAY=host.docker.internal:0`.

**Requires.** XQuartz installed, "allow network clients" enabled, `xhost`.

**Costs.** Per-machine setup. OpenGL over X11 on macOS (GLX indirect) is often broken or very slow.

**Enables.** A native window.

**Indicator.** ⚠️

---

### Option C: Foxglove Studio with foxglove_bridge

**Approach.** Run `foxglove_bridge` in the container and view the topics in Foxglove on the Mac.

**Requires.** The foxglove_bridge package, the Foxglove app, and a separate layout instead of an `.rviz` file.

**Costs.** It's not RViz, and core#6 asks for a shipped RViz config. It adds a third-party bridge to the ROS graph.

**Enables.** A native app with good performance.

**Indicator.** ❌

## Considered and rejected

- Native ROS 2 on macOS: not supported for Jazzy without building from source.

## Recommendation

Option A: no host setup, and it uses the core#6 config and image as they are.

## Open questions

none

## Decision

Chosen: Option A — 2026-12-07 — the user picked "Browser via noVNC" while planning core#6.
