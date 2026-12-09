# Status — 77-docker-windows

- **Base branch**: main
- **Session branch**: `forge/77-docker-windows`

## Log

started: 2026-12-09T09:30:00Z, mode: B, base: main
T1 done: 750ffc0 (reviewed: approved) — CLAUDE.md Docker gotcha covers macOS and Windows
T2 done: ca8b254 (reviewed: approved) — README names Windows (ports overlay, PowerShell line, Git Bash MSYS_NO_PATHCONV note)
T3 done: d880349 (reviewed: approved) — compose.yaml header comment names macOS and Windows
T4 done: 56f8b5d (reviewed: approved) — compose.ports.yaml header comment covers macOS and Windows
B1 complete (Mode B, run one task after another); /forge-diff cross-check: only the four planned files changed, no scope leaks
manual checks run by the user on 2026-12-09 (Docker Desktop 4.100.1, WSL 2): all passed; host networking made port 10000 reachable
T5 added (B2) after the manual checks: replace "untested" host networking wording with the tested result
T5 done: ce8d5d7, c18cc82 (reviewed: changes requested once, fixed in c18cc82; README claims limited to what was tested)

## Manual checks

- [x] T2 – Windows host, Docker Desktop (WSL 2), PowerShell – run the README's Windows quick-start command with the ports overlay, then Play `Scenes/CitySim.unity` – the endpoint starts, Unity connects on 127.0.0.1:10000 without `Connection refused`.
- [x] T2 – Windows host, Git Bash – run the documented `run --rm ros ros2 launch /opt/delivery_bot_sim/sim.launch.py ...` command once with and once without `MSYS_NO_PATHCONV=1` – it works with it and fails with a rewritten `C:/Program Files/Git/...` path without it.
- [x] T1 – Windows host, optional – enable Docker Desktop host networking (signed in, 4.34+) and start with the plain command only – record whether 10000 is reachable. Result: reachable (docs updated by T5). Not tested: DDS discovery from the host, viz on 6080 with host networking.
- [x] T3, T4 – any host – `docker compose -f docker/compose.yaml config` (and with the ports overlay) before and after – output identical (done by the implementer and again by the reviewer, 2026-12-09).

## Drive-by observations

- `scripts/check_core_build.sh` passes a colon-separated `-v` argument that Git Bash may rewrite (not tested).
- Fresh Windows clones check out docker/ scripts with CRLF: filed as #95.

## Completion

- Tasks completed: T1–T5 (B1 and B2), all reviewed.
- Files touched: `CLAUDE.md`, `README.md`, `docker/compose.yaml`, `docker/compose.ports.yaml` (comments only) plus the session artifacts.
- Commits: 7 on `forge/77-docker-windows` (session artifacts, T1, T2, T3, T4, T5 and the T5 fix) plus the final session-artifacts commit.
- Manual checks: all passed on 2026-12-09.
- PR: not opened yet.
