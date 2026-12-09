# Status — 77-docker-windows

- **Base branch**: main
- **Session branch**: `forge/77-docker-windows`

## Log

started: 2026-12-09T09:30:00Z, mode: B, base: main

## Manual checks

- [ ] T2 – Windows host, Docker Desktop (WSL 2), PowerShell – run the README's Windows quick-start command with the ports overlay, then Play `Scenes/CitySim.unity` – the endpoint starts, Unity connects on 127.0.0.1:10000 without `Connection refused`.
- [ ] T2 – Windows host, Git Bash – run the documented `run --rm ros ros2 launch /opt/delivery_bot_sim/sim.launch.py ...` command once with and once without `MSYS_NO_PATHCONV=1` – it works with it and fails with a rewritten `C:/Program Files/Git/...` path without it.
- [ ] T1 – Windows host, optional – enable Docker Desktop host networking (signed in, 4.34+) and start with the plain command only – record whether 10000 is reachable.
- [ ] T3, T4 – any host – run `docker compose -f docker/compose.yaml config` before and after – output identical.

## Drive-by observations

<!-- Things implementers noticed but deliberately did not change -->

## Completion

<!-- Written after all batches succeed: tasks completed, files touched, total commits, PR link -->
