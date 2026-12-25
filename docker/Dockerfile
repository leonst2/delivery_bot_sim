# Simulation layer (delivery_bot_sim#5): everything the Unity simulation needs to talk to the delivery_bot_core stack.
#
# The base is the delivery_bot_core development image (ROS 2 Jazzy ros-core + C++/Python/Rust toolchains, built from
# ros2_ws/src/delivery_bot_core/docker). compose.yaml builds it as the "core-dev" context. This layer only adds the
# Unity ROS-TCP-Endpoint and an entrypoint that builds the mounted workspace.
FROM core-dev

# Unity ROS-TCP-Endpoint, ROS 2 branch (main-ros2 = v0.7.0), pinned. Built into its own overlay so the
# workspace volumes mounted at /ws can't hide it.
# patches/ros_tcp_endpoint-reregister.patch: when Unity reconnects (next Play, domain reload) it registers its topics
# again. Upstream destroys the existing node before removing it from the executor, which on Jazzy races with the
# executor thread and kills the endpoint (rclpy InvalidHandle, then "Connection refused" in Unity). The patch keeps
# nodes whose topic is registered again with the same type and removes replaced nodes from the executor first.
# patches/ros_tcp_endpoint-qos.patch: the endpoint's subscribers were always volatile, so latched samples published before
# Unity registered (/safety/state, /health, ...) never arrived. Each subscriber starts with the default profile and, from a
# timer on its node (every 0.25 s, up to 3 s), switches to reliable + transient-local once all publishers of the topic are
# both, or to best-effort (volatile) once all of them are best effort (camera streams: a reliable subscriber never matches
# them). Mixed, none or errors keep the default. Registration is never blocked.
# patches/ros_tcp_endpoint-sender-race.patch: the sender thread sets UnityTcpSender.queue to None when Unity disconnects,
# while subscriber callbacks (executor thread) check `queue is not None` and then call `queue.put`. A disconnect in between
# raised AttributeError, which ended the executor: the endpoint died and Unity showed disconnected until a container
# restart. The send methods now read the queue once into a local (a put into the old queue is simply dropped).
# patches/ros_tcp_endpoint-remove-subscriber.patch: the Unity connector sends the SysCommand __remove_subscriber when a script
# calls ROSConnection.Unsubscribe (heavy topics like the disparity image only while viewed). The endpoint did not know it
# and kept the subscriber, so its queue to Unity kept filling. It now drops the subscriber (a later __subscribe makes a
# new one); unknown SysCommands now reach send_unity_error instead of raising AttributeError.
# patches/ros_tcp_endpoint-raw-relay.patch: the endpoint's subscribers now take raw (CDR) bytes and relay them to Unity
# unchanged, instead of deserializing and serializing every message again. For large messages (9 MB OccupancyGrid,
# 39k-pose Path) that took ~0.8 s with the GIL held and delayed /drive_cmd. Service paths still serialize objects.
ARG ROS_TCP_ENDPOINT_SHA=54c1a64b6d5ef6ffa0a0431570bb74329b79b15b
COPY patches/ /tmp/ros_tcp_endpoint_patches/
RUN mkdir -p /opt/ros_tcp_endpoint/src \
    && git clone https://github.com/Unity-Technologies/ROS-TCP-Endpoint.git /opt/ros_tcp_endpoint/src/ros_tcp_endpoint \
    && git -C /opt/ros_tcp_endpoint/src/ros_tcp_endpoint checkout --quiet "${ROS_TCP_ENDPOINT_SHA}" \
    && git -C /opt/ros_tcp_endpoint/src/ros_tcp_endpoint apply /tmp/ros_tcp_endpoint_patches/ros_tcp_endpoint-reregister.patch \
    && git -C /opt/ros_tcp_endpoint/src/ros_tcp_endpoint apply /tmp/ros_tcp_endpoint_patches/ros_tcp_endpoint-qos.patch \
    && git -C /opt/ros_tcp_endpoint/src/ros_tcp_endpoint apply /tmp/ros_tcp_endpoint_patches/ros_tcp_endpoint-sender-race.patch \
    && git -C /opt/ros_tcp_endpoint/src/ros_tcp_endpoint apply /tmp/ros_tcp_endpoint_patches/ros_tcp_endpoint-remove-subscriber.patch \
    && git -C /opt/ros_tcp_endpoint/src/ros_tcp_endpoint apply /tmp/ros_tcp_endpoint_patches/ros_tcp_endpoint-raw-relay.patch \
    && rm -rf /tmp/ros_tcp_endpoint_patches \
    && cd /opt/ros_tcp_endpoint \
    && . /opt/ros/jazzy/setup.sh \
    && colcon build --event-handlers console_cohesion+ \
    && rm -rf build log

COPY entrypoint.sh /usr/local/bin/sim_entrypoint.sh
COPY sim.launch.py /opt/delivery_bot_sim/sim.launch.py
RUN chmod +x /usr/local/bin/sim_entrypoint.sh \
    && check_forbidden_packages.sh

WORKDIR /ws
ENTRYPOINT ["sim_entrypoint.sh"]
CMD ["bash"]
