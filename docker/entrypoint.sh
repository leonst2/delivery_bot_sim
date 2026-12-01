#!/usr/bin/env bash
# Sources ROS 2, the ros2_rust overlay (core image) and the endpoint overlay, builds the mounted workspace
# incrementally, then runs the command.
#
# The host's ros2_ws/src is mounted read-only at /host_src and copied into a writable /ws/src first (timestamps
# kept, so the build stays incremental). colcon-ros-cargo patches the workspace's own Rust library crates into each
# Rust package once they're installed, and cargo then has to rewrite that package's Cargo.lock; on the read-only
# mount that failed every restart after the first build.
set -e

source /opt/ros/jazzy/setup.bash
source /opt/ros2_rust/install/setup.bash
source /opt/ros_tcp_endpoint/install/setup.bash

if [ -d /host_src ]; then
  rm -rf /ws/src
  mkdir -p /ws/src
  tar -C /host_src --exclude=.git --exclude=target -cf - . | tar -C /ws/src -xpf -
fi

if [ "${SKIP_BUILD:-0}" != "1" ] && [ -n "$(find /ws/src -name package.xml -print -quit 2>/dev/null)" ]; then
  # No --symlink-install: /ws/src is a copy, so edits on the host need a restart anyway.
  (cd /ws && colcon build --event-handlers console_cohesion+ ${COLCON_BUILD_ARGS:-})
fi
if [ -f /ws/install/setup.bash ]; then source /ws/install/setup.bash; fi

exec "$@"
