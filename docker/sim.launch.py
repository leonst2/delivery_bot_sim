"""Container launch (delivery_bot_sim#5): the Unity TCP endpoint plus the delivery_bot_core stack in sim mode.

The stack comes from delivery_bot_bringup (delivery_bot_core#4). Until the pinned submodule provides it, only the
endpoint starts. stack:=false starts the endpoint alone on purpose.

viz:=true (default) turns on the stack's debug markers for RViz (delivery_bot_core#6; the viewer is the compose
service `viz`). localization defaults to ground_truth: ground truth provides map -> odom, the fixed frame of RViz and
the frame of goals, without depending on MCL.

map defaults to the city map that delivery_bot_map_server ships (exported from this repo with Tools > City > Export
Occupancy Map). Without a map the map server stays at WARN ("no map loaded") and health_check never passes.
map:=none starts the stack without one.
"""

import os

from ament_index_python.packages import PackageNotFoundError, get_package_share_directory
from launch import LaunchDescription
from launch.actions import DeclareLaunchArgument, IncludeLaunchDescription, LogInfo, OpaqueFunction
from launch.launch_description_sources import PythonLaunchDescriptionSource
from launch.substitutions import LaunchConfiguration
from launch_ros.actions import Node


def _stack(context):
    if LaunchConfiguration('stack').perform(context) != 'true':
        return [LogInfo(msg='stack:=false, starting the endpoint only')]
    try:
        bringup_share = get_package_share_directory('delivery_bot_bringup')
    except PackageNotFoundError:
        return [LogInfo(msg='delivery_bot_bringup not installed (delivery_bot_core#4), starting the endpoint only')]
    map_path = _map_path(LaunchConfiguration('map').perform(context))
    return [
        LogInfo(msg=f'static map: {map_path or "none"}'),
        IncludeLaunchDescription(
            PythonLaunchDescriptionSource(os.path.join(bringup_share, 'launch', 'stack.launch.py')),
            launch_arguments={
                'sim': 'true',
                'viz': LaunchConfiguration('viz').perform(context),
                'localization': LaunchConfiguration('localization').perform(context),
                'map': map_path,
            }.items(),
        ),
    ]


def _map_path(value):
    """'' -> the city map of delivery_bot_map_server (if installed), 'none' -> no map, else the given path."""
    if value == 'none':
        return ''
    if value:
        return value
    try:
        city = os.path.join(get_package_share_directory('delivery_bot_map_server'), 'maps', 'city', 'map.yaml')
    except PackageNotFoundError:
        return ''
    return city if os.path.isfile(city) else ''


def generate_launch_description():
    return LaunchDescription([
        DeclareLaunchArgument('stack', default_value='true', choices=['true', 'false'],
                              description='also start stack.launch.py sim:=true from delivery_bot_bringup'),
        DeclareLaunchArgument('viz', default_value='true', choices=['true', 'false'],
                              description='debug markers (/viz/*) for RViz'),
        DeclareLaunchArgument('localization', default_value='ground_truth', choices=['ground_truth', 'mcl'],
                              description='ground_truth (default) or MCL against /map'),
        DeclareLaunchArgument('map', default_value='',
                              description='static map YAML; empty = city map of delivery_bot_map_server, none = no map'),
        # Unity connects to this endpoint over TCP (ROS-TCP-Connector, delivery_bot_sim#4).
        Node(package='ros_tcp_endpoint', executable='default_server_endpoint', name='UnityEndpoint',
             output='screen', parameters=[{'ROS_IP': '0.0.0.0', 'ROS_TCP_PORT': 10000}]),
        OpaqueFunction(function=_stack),
    ])
