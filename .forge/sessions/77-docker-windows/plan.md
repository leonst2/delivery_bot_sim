# Plan — 77-docker-windows

> Typed task DAG. Files declared. Batches ordered. No code.

## Summary

Issue #77 is a documentation gap: on a Windows 11 host (Docker Desktop, WSL 2) the plain compose command leaves port 10000
unreachable from Unity, and only the `compose.ports.yaml` overlay works. This plan documents that in the four files named in
research (`CLAUDE.md`, `README.md`, and the header comments of both compose files). It covers the reliable path (ports overlay,
ROS 2 CLI only inside the container), Docker Desktop host networking as an option (4.34+, signed in; tested after the manual checks, see T5), PowerShell as
the primary Windows shell, and the `MSYS_NO_PATHCONV=1` note for Git Bash. Compose behaviour, CI and Unity assets do not change.

## Tasks

### T1: Rename the CLAUDE.md Docker gotcha to cover macOS and Windows

- **Status**: done
- **Category**: docs
- **Depends on**: none
- **Files**: `CLAUDE.md`

Rewrite the "Docker on macOS" gotcha as "Docker on macOS and Windows", keeping the one-bullet, short-sentence style. It must say
where host networking is enabled and that on Windows it is an option (Docker Desktop 4.34+, signed-in account, Settings →
Resources → Network, untested on this setup), with `docker/compose.ports.yaml` as the reliable path. It must also say that in
overlay mode the ROS 2 CLI runs only inside the container, and add the Git Bash note: set `MSYS_NO_PATHCONV=1` (or use a
leading double slash) for commands that pass a container path as a bare argument; PowerShell and quoted `bash -c` strings need
nothing.

Also adjust the neighbouring Mac-specific wording in the "Commands" section ("no native ROS 2 on the Mac", the fallback label
that names no OS) to say "host" and "macOS or Windows without host networking". Why: the issue's first acceptance criterion.
Verified by reading the diff; no tests apply.

### T2: Add the Windows path to the README

- **Status**: done
- **Category**: docs
- **Depends on**: none
- **Files**: `README.md`

Update every README place that names the ports fallback for macOS only: the "Docker" bullet under the architecture, the "Docker"
row of the version table, the quick start comments, the RViz "without host networking" variant, and the Mac-only sentence about
nothing needing installation. The quick start gets a clearly labelled Windows line using the ports overlay, written for
PowerShell first, plus a short Git Bash note about `MSYS_NO_PATHCONV=1` for the two `run --rm ros ros2 launch /opt/...` commands
(the plain launch and the MCL hint). Mention host networking as an optional, untested route with the overlay as the reliable
one. Use bash-fenced blocks like the rest of the file and keep the topic table and the layout section untouched except for
naming Windows next to `compose.ports.yaml` where it lists the file.

Why: the issue's second and third acceptance criteria. Verified by reading the diff; no tests apply. The Windows quick-start
command is checked on the host (see Manual checks).

### T3: Update the compose.yaml header comment

- **Status**: done
- **Category**: docs
- **Depends on**: none
- **Files**: `docker/compose.yaml`

Change the header comment that tells macOS users without host networking to add the ports overlay so that it names macOS and
Windows. Comment text only: no service, key or value may change, so `docker compose config` output stays identical. Verified by
a diff that touches comment lines only; no tests apply.

### T4: Update the compose.ports.yaml header comment

- **Status**: done
- **Category**: docs
- **Depends on**: none
- **Files**: `docker/compose.ports.yaml`

Change the header comment from "Fallback for macOS ..." to cover macOS and Windows (Windows Docker Desktop has no working host
networking by default). Comment text only. Verified by a diff that touches comment lines only; no tests apply.

### T5: Replace 'untested' host networking wording with the tested result

- **Status**: done
- **Category**: docs
- **Depends on**: T1, T2
- **Files**: `CLAUDE.md`, `README.md`

The manual check on Windows (Docker Desktop 4.100.1, WSL 2 backend, signed in) showed that with "Enable host networking" turned on, the plain `docker compose -f docker/compose.yaml up -d` makes port 10000 reachable from the host. Replace the "untested" wording in both files with this result, keep `docker/compose.ports.yaml` as the fallback when the setting is off or unavailable, and claim nothing about DDS discovery from the host or the viz service (not tested). Verified by reading the diff.

## Execution batches

| Batch | Tasks          | Strategy | Notes                                                                  |
| ----- | -------------- | -------- | ---------------------------------------------------------------------- |
| B1    | T1, T2, T3, T4 | parallel | Four disjoint files, no ordering constraint (Mode B runs them in turn) |
| B2    | T5             | sequential | Follow-up after the manual checks; rewrites the T1/T2 wording |

## Critical path

Any single task, since there are no dependencies.

T1 (1 task)

## Manual checks

The first three checks passed on 2026-12-09 (Docker Desktop 4.100.1, WSL 2): ports overlay reachable and Unity connects; Git Bash path rewrite as documented; plain compose.yaml with host networking enabled makes port 10000 reachable (DDS from host and viz on 6080 not tested).

- [x] T2 – Windows host, Docker Desktop (WSL 2), PowerShell – run the README's Windows quick-start command with the ports overlay, then Play `Scenes/CitySim.unity` – the endpoint starts, Unity connects on 127.0.0.1:10000 without `Connection refused`.
- [x] T2 – Windows host, Git Bash – run the documented `run --rm ros ros2 launch /opt/delivery_bot_sim/sim.launch.py ...` command once with and once without `MSYS_NO_PATHCONV=1` – it works with it and fails with a rewritten `C:/Program Files/Git/...` path without it.
- [x] T1 – Windows host, optional – enable Docker Desktop host networking (signed in, 4.34+) and start with the plain command only – record whether 10000 is reachable; if not, the docs wording ("untested") stays as it is, and if it is, the wording may be firmed up in a follow-up.
- [x] T3, T4 – any host – run `docker compose -f docker/compose.yaml config` before and after – output identical.

## Out of scope

- Line endings on Windows clones (`.gitattributes` with `eol=lf` for `*.sh` and `*.patch`): filed separately as #95.
- Making bridge plus published ports the default, a per-machine `COMPOSE_FILE` `.env`, and launcher scripts (brainstorm options B, C, D).
- Any change to compose behaviour, `.github/workflows/docker.yml`, `docker/Dockerfile` or Unity assets.
- Drive-by: `scripts/check_core_build.sh` passing a colon-separated `-v` argument that Git Bash may rewrite. Not tested; handle in its own issue if it breaks.
- Verifying host networking on Windows (needs a running Docker Desktop and a Play-mode test); the docs say "untested".

## Rollback strategy

Revert the PR. Only comments and documentation change, so there is no runtime effect and no data to migrate.
