# Brainstorm — 77-docker-windows

> Divergent options. No commitments. No code.

## Topic

Make running the ROS 2 container on a Windows 11 host (Docker Desktop, WSL 2 backend) as predictable as on the Mac, and
document how: which compose command reaches port 10000 from Unity, what host networking means there, where the ROS 2
CLI runs in each mode, and the Git Bash path-rewriting trap (`MSYS_NO_PATHCONV=1`).

## Context

- Issue: [leonst2/delivery_bot_sim#77](https://github.com/leonst2/delivery_bot_sim/issues/77) (labels `documentation`,
  `infra`). Acceptance criteria: CLAUDE.md "Docker on macOS" → "Docker on macOS and Windows"; README quick start names
  the Windows command; a note on `MSYS_NO_PATHCONV=1` for Git Bash.
- Observed on this Windows PC (2026-12-07, while testing #55): `docker compose -f docker/compose.yaml up -d` starts the
  endpoint, but Unity gets `Connection refused` on 10000. Adding `-f docker/compose.ports.yaml` works.
- Current state: `docker/compose.yaml` uses `network_mode: host` for `ros` and `viz`. `docker/compose.ports.yaml` switches
  both to `bridge` and publishes 10000 / 6080; its header comment and CLAUDE.md:178-180 describe it as a *macOS* fallback.
  README mentions the fallback only for macOS (lines 51-53, 186, 200-201, 228).
- CI (`.github/workflows/docker.yml:32`) already starts the stack with the ports overlay, so that path is exercised.
- Git Bash rewrites absolute POSIX arguments for native `.exe`s: `ros2 launch /opt/delivery_bot_sim/sim.launch.py`
  becomes `C:/Program Files/Git/opt/...`. Only commands that pass a container path as a bare argument are affected
  (`run --rm ros ros2 launch /opt/...`); `bash -lc "..."` strings are left alone. PowerShell is not affected.
- Docker Desktop has offered host networking on Windows/macOS since 4.34 (Settings → Resources → Network, beta, needs a
  signed-in account on some versions). Whether it actually makes 10000 reachable from the Windows host with the WSL 2
  backend here is unverified (Docker isn't running at the moment).

## Options

### Option A: Documentation only (what the issue asks)

**Approach.** Keep both compose files as they are. Rewrite the CLAUDE.md gotcha into "Docker on macOS and Windows": host
networking setting (where it is, that it may be missing or ineffective on Windows), the `compose.ports.yaml` fallback,
ROS 2 CLI only inside the container in that mode, and the `MSYS_NO_PATHCONV=1` note for Git Bash. README: the
"Docker" row of the version table, the Docker bullet under the architecture, and the quick start get a Windows line
(ports overlay, PowerShell or Git Bash). Update the header comment of `compose.ports.yaml` from "macOS" to "macOS and
Windows".

**Requires.** Edits to `CLAUDE.md`, `README.md` and a comment in `docker/compose.ports.yaml`. No contract change.

**Costs.** Smallest change, under an hour. Risk: none at runtime. Downside: Windows users still have to remember the
longer command every time; two commands in the quick start keep the "which one am I?" decision with the reader.

**Enables.** Closes #77 exactly as written; leaves room for B or C later.

**Indicator.** ✅

---

### Option B: Docs + per-machine opt-in through a git-ignored `.env` (`COMPOSE_FILE`)

**Approach.** Everything in A, plus a documented, git-ignored env file in `docker/` that sets `COMPOSE_FILE` (with
`COMPOSE_PATH_SEPARATOR`) to both compose files. A Windows (or no-host-networking Mac) checkout creates it once and then
uses the same short commands as everyone else; a template (`docker/.env.example`) shows the line.

**Requires.** A template file, a `.gitignore` entry, docs. Caveat: Compose ignores `COMPOSE_FILE` when `-f` is given,
and every documented command (README, CLAUDE.md, CI) uses `-f docker/compose.yaml`. The commands would have to change to
run from `docker/` (or with `--project-directory`), which touches many lines of docs and muscle memory.

**Costs.** Moderate doc churn; a hidden per-machine switch that makes "works on my machine" reports harder to read
(the same command means different networking on different hosts). Compose's `.env` lookup rules (project directory vs.
working directory) are a known source of confusion.

**Enables.** One command set for all hosts once the file exists.

**Indicator.** ⚠️

---

### Option C: Make the bridge + published ports the default, host networking opt-in

**Approach.** Swap the roles: `compose.yaml` uses Docker's bridge network and publishes 10000 (and 6080 for `viz`), and a
new `compose.host.yaml` overlay restores `network_mode: host` for hosts that have it and want ROS 2 CLI tools / DDS on
the host. Then the plain quick-start command works on Linux, macOS and Windows alike.

**Requires.** Changes to both compose files (and a renamed or new overlay), CI workflow (`docker.yml` currently passes the
ports overlay), README architecture diagram ("Docker (network_mode: host)"), the RViz section, CLAUDE.md. Needs a check
that `ros` and `viz` still discover each other over DDS on the default bridge (CI already runs them that way via the
overlay, but only `ros`).

**Costs.** Half a day plus a Mac re-test. Changes the documented default on the Mac, where host networking is on and the
team uses host-side `ros2` tools; loses DDS from the host for anyone who doesn't add the overlay. Broader blast radius
than a docs issue warrants.

**Enables.** One command that works everywhere; host networking becomes a deliberate choice.

**Indicator.** ⚠️

---

### Option D: Launcher scripts that pick the mode (`scripts/stack.sh` / `scripts/stack.ps1`)

**Approach.** A small wrapper per shell that starts the stack, then probes `127.0.0.1:10000` (or checks the OS / Docker
Desktop setting) and falls back to the ports overlay; the Git Bash variant sets `MSYS_NO_PATHCONV=1` itself. Docs point to
the script instead of raw compose commands.

**Requires.** Two new scripts (bash + PowerShell), docs, possibly CI use. Probing has to wait for the endpoint, which only
listens after the workspace build in the entrypoint (can take minutes).

**Costs.** Most code for the least gain: two scripts to keep in sync with compose flags (`--profile viz`, `ROS_DOMAIN_ID`,
`stack:=false`), timing-sensitive detection, and a second way to do everything the README already explains.

**Enables.** "Just run this" onboarding, a place for future host checks.

**Indicator.** ❌ (listed for completeness)

---

## Considered and rejected

- **Enable Docker Desktop host networking on Windows and document only that.** Not reliable enough to be the only path:
  beta feature, account sign-in on some versions, and unverified to expose 10000 to Windows-native Unity. Belongs in
  Option A as "try this, else use the overlay".
- **Publish 10000 *and* keep host networking in one file.** Compose rejects `ports` with `network_mode: host`.
- **Hard-code `MSYS_NO_PATHCONV` in the repo** (e.g. in a script or `.env`). Compose doesn't read it; it's a Git Bash
  setting of the caller's shell, so a doc note (or `//opt/...` double-slash) is the only place it can live.

## Recommendation

Option A. The issue is a documentation gap, CI already exercises the ports overlay, and the compose files already do the
right thing on Windows once the overlay is passed; changing defaults (C) or adding a per-machine switch (B) would move the
Mac setup and all documented commands for a problem that one extra, clearly labelled quick-start line solves.

## Open questions

1. Should the docs claim anything about Docker Desktop host networking on Windows (it exists as a setting since 4.34), or
   only say "use the ports overlay"? Verifying it needs Docker Desktop running here and one Play-mode connect test.
2. Recommend PowerShell as the default Windows shell in the README (no path rewriting), with `MSYS_NO_PATHCONV=1` as the
   Git Bash note — or show Git Bash commands as primary?
3. Is it in scope to update the header comment of `docker/compose.ports.yaml` ("Fallback for macOS ...")? It's a
   one-line comment but makes this a three-file change.

## Decision

Chosen: Option A — 2026-12-09 — open questions 1–3 to be settled in research.
