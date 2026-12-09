# Research — 77-docker-windows

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A from `brainstorm.md`: documentation only. Explain how to run the ROS 2 container on a Windows host: host networking or the
`compose.ports.yaml` fallback, ROS 2 CLI inside the container in that mode, and `MSYS_NO_PATHCONV=1` for Git Bash. The compose
behaviour stays as it is.

## Code map

**Docs that describe the Docker networking (macOS only today)**

- `CLAUDE.md:178-180`: gotcha "**Docker on macOS:**" (host networking in Docker Desktop, `compose.ports.yaml` fallback, CLI only
  inside the container). This is the bullet the issue renames.
- `CLAUDE.md` "Commands" block (the `docker compose ...` list near the top): it gives the fallback as
  "fallback without host networking" and names no OS. All `exec`/`run` lines pass container paths inside a quoted `bash -c` string.
- `README.md:36`: architecture diagram frame "Docker (network_mode: host)".
- `README.md:51-53`: "**Docker:**" bullet: "On macOS, enable host networking in Docker Desktop (Settings → Resources → Network).
  Otherwise, publish port 10000 instead."
- `README.md:186`: version table row "Docker | Docker Desktop. On macOS either enable host networking or use `docker/compose.ports.yaml`".
- `README.md:200-204`: Quick start. Line 200: "(Linux, or macOS with host networking)". Line 201: "# macOS without host networking".
  Line 204: `docker compose ... run --rm ros ros2 launch /opt/delivery_bot_sim/sim.launch.py stack:=false`, a bare container path.
- `README.md:227-229`: RViz block; line 228 is the ports variant "# without host networking" (no OS named).
- `README.md:233-234`: "so nothing has to be installed on the Mac".
- `README.md:245-247`: MCL hint, again `run --rm ros ros2 launch /opt/delivery_bot_sim/sim.launch.py localization:=mcl` as a bare path.
- `README.md:392`: repo layout line for `docker/` (lists `compose.ports.yaml`, no OS).

**Compose files (comments only are in question; behaviour is unchanged under Option A)**

- `docker/compose.yaml:1-4`: header comment, line 3: "# macOS without Docker Desktop host networking: add -f docker/compose.ports.yaml".
  `ros` (`network_mode: host`, `command: ros2 launch /opt/delivery_bot_sim/sim.launch.py`) and `viz` (`network_mode: host`).
- `docker/compose.ports.yaml:1-4`: header comment "Fallback for macOS when Docker Desktop host networking is disabled ...". It sets
  `network_mode: bridge` and publishes `10000:10000` (ros) and `6080:6080` (viz).

**Related, unchanged**

- `Assets/Resources/ROSConnectionPrefab.prefab:47`: `m_RosIPAddress: 127.0.0.1`. Unity always dials 127.0.0.1:10000, which a published
  bridge port on Docker Desktop serves on the host.
- `.github/workflows/docker.yml:32`: CI already starts the stack with `-f docker/compose.ports.yaml` (Linux runner), so the fallback path is
  exercised on every `docker/**`/`ros2_ws/**` change.
- `docker/Dockerfile:15-32`: `COPY`s `patches/`, `entrypoint.sh` (becomes the `ENTRYPOINT`) and `sim.launch.py` from the checkout into
  the image.

## Contracts to respect

- **Topic table / architecture rules** (`CLAUDE.md` "Architecture rules"): not affected; no topics, frames or Unity code change.
- **Port contract**: Unity ↔ endpoint on TCP 10000 at 127.0.0.1 (`ROSConnectionPrefab.prefab:47`, README line 35 "TCP 127.0.0.1:10000").
  RViz/noVNC on 6080.
- **Compose rule**: `ports:` can't be combined with `network_mode: host`, which is why the fallback is a separate overlay
  (`docker/compose.ports.yaml`).
- **Command style in docs**: README and CLAUDE.md use bash-style fenced blocks (```` ```bash ````) and `-f docker/compose.yaml` from the
  repo root. The app this repo is worked in offers a Run button only for `powershell`-tagged single-line blocks (harness note, not a repo
  rule).
- **CLAUDE.md voice**: each gotcha is one bold-lead bullet, short sentences, no headings inside.

## Tests at risk

None. No code, compose behaviour or CI step changes. `scripts/check_urdf_sync.sh` (CI on every push) doesn't read the docs.

## External constraints

- **Docker Desktop host networking** (docs.docker.com/engine/network/drivers/host/, "Docker Desktop" section): available from
  Docker Desktop 4.34, opt-in under Settings → Resources → Network → "Enable host networking", **requires being signed in** to a Docker
  account, Linux containers only, works on layer 4 (TCP and UDP only), incompatible with Enhanced Container Isolation. The page doesn't
  name the WSL 2 backend and says nothing about multicast (DDS discovery).
- **This Windows PC**: Docker Desktop 4.100.1 (`%LOCALAPPDATA%\Programs\DockerDesktop`), engine `wsl2`
  (`%APPDATA%\Docker\settings-store.json`, `"EngineTypeWindows": "wsl2"`). `settings-store.json` has no host-networking entry, which
  matches the observation in #77 that plain `compose.yaml` leaves 10000 unreachable. Not tested with the setting enabled (Docker was
  stopped during research).
- **No ROS 2 on the Windows host**: even with host networking, `ros2` CLI tools only exist inside the container, the same as the
  documented fallback mode.
- **Git Bash path conversion (MSYS2)**: arguments to native programs that look like absolute POSIX paths get rewritten to Windows paths
  (`/opt/...` → `C:/Program Files/Git/opt/...`). It's turned off per command with `MSYS_NO_PATHCONV=1`; a leading `//` also works.
  Affected documented commands are the two `run --rm ros ros2 launch /opt/...` lines (`README.md:204`, `:247`). Quoted strings passed to
  `bash -c`/`bash -lc` are not converted, and the default `command:` in `compose.yaml` is not passed through the host shell. PowerShell
  and cmd do no conversion.
- **Line endings**: there is no `.gitattributes`. Git for Windows installs `core.autocrlf=true` system-wide
  (`C:/Program Files/Git/etc/gitconfig` on this PC); this clone overrides it locally with `input` (`.git/config`), so the files are LF here
  (`git ls-files --eol docker/ scripts/` → `i/lf w/lf`). A fresh clone with the default would check out `docker/entrypoint.sh` and
  `docker/patches/*.patch` with CRLF, and the `Dockerfile` copies them into the image as they are (`docker/Dockerfile:15-32`).
  Not reproduced; a likely second Windows-only failure (`bash\r` in the entrypoint's shebang, `git apply` rejecting the patch).

## Open questions

1. **Host networking on Windows**: Docker's docs say it's available from 4.34, signed in, Linux containers, TCP/UDP only. It's untested
   here. Should the docs (a) describe it as an option on Windows with the ports overlay as the reliable path, or (b) only say "use
   `compose.ports.yaml` on Windows"?
2. **Shell in the README quick start**: should the Windows line be PowerShell (no path conversion, same command as the macOS fallback),
   with the `MSYS_NO_PATHCONV=1` note for Git Bash users? Or should Git Bash be primary?
3. **Compose comments**: should the header comments in `docker/compose.yaml:3` and `docker/compose.ports.yaml:1` change from "macOS" to
   "macOS and Windows"? That makes the plan touch four files instead of two.
4. **Line endings** (finding above): out of scope for #77 as written. Should it become (a) a docs note ("clone with
   `core.autocrlf=input`"), (b) a separate issue for a `.gitattributes` with `eol=lf` for `*.sh`/`*.patch`, or (c) be left alone until
   someone hits it?

### Answers (2026-12-09, user accepted the suggested answers)

1. (a) Mention host networking as an option on Windows (Docker Desktop 4.34+, signed in, Settings → Resources → Network → Enable
   host networking, untested here), with `compose.ports.yaml` as the reliable path.
2. PowerShell first in the README quick start's Windows line; `MSYS_NO_PATHCONV=1` note for Git Bash users.
3. Yes: update the header comments of `docker/compose.yaml` and `docker/compose.ports.yaml` to "macOS and Windows" (four files total).
4. (b) Separate issue for a `.gitattributes` with `eol=lf` for `*.sh`/`*.patch`; not part of #77. Filed as #95.

## Drive-by observations

- `scripts/check_core_build.sh:17` passes `-v "$PWD/ros2_ws/src:/src:ro"` to `docker run`. In Git Bash, MSYS may rewrite that
  colon-separated argument as a path list. Not tested. If it breaks, the same `MSYS_NO_PATHCONV=1` note applies.
- `README.md:233-234` ("nothing has to be installed on the Mac") and the "(no native ROS 2 on the Mac)" sentence in CLAUDE.md "Commands"
  are Mac-specific wording. They could say "on the host".
