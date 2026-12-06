# Research — 80-drive-physics

> What exists. What it constrains. What the change has to respect.

## Chosen direction

Option A: speed ramp in `DeliveryBotDrive`, and front wheel speeds from the measured steering angles.

## Code map

- `Assets/DeliveryBot/Scripts/DeliveryBotDrive.cs` — the drive.
  - `SetCommand` (239–243) clamps and stores the command.
  - `FixedUpdate` (245–288):
    - computes the Ackermann steering targets and the per-wheel speed ratios from the *commanded* angle
    - slews the steering targets at `steeringRate`
    - writes the wheel `targetVelocity` at once (no ramp)
  - `ResetPose` (305–334) zeros the command and the steering targets.
- `Assets/DeliveryBot/Scripts/DeliveryBotKeyboardDrive.cs:41` and
  `Assets/DeliveryBot/Scripts/DriveCommandSubscriber.cs:111,122` — the only `SetCommand` callers. The subscriber
  sends 0 on its timeout.
- `Assets/DeliveryBot/Editor/DeliveryBotSetupWindow.cs:332` — `GetOrAdd<DeliveryBotDrive>`. Field values come from
  the prefab, or from the C# initializers for fields the prefab doesn't have.
- `Assets/DeliveryBot/Prefabs/DeliveryBot.prefab:3394-3412` — serialized drive fields (protected, never hand-edited).
- `Assets/URDF/delivery_bot/urdf/delivery_bot.urdf`:
  - `front_left_steering_joint` limits −0.349…0.454 rad, effort 5.9.
  - `front_left_wheel_joint` origin `-0.0200 0.0445 0` relative to the steering link: 2 cm trail, 4.45 cm scrub
    offset.
- `Assets/DeliveryBot/Materials/Floor.physicMaterial` — dynamic friction 0.9, static 1.0.
- `Assets/DeliveryBot/Scripts/Imu/DeliveryBot.Imu.asmdef` and `Assets/DeliveryBot/Tests/Editor/Imu/` — the pattern
  for a testable pure-logic asmdef.
- `README.md:317-332` — drive table (servo, hub motors).

## Contracts to respect

```
public void SetCommand(float speed, float steeringAngle)   // m/s at the rear-axle centre, deg, + = left
public float ForwardSpeed { get; }  public float MaxSteeringAngle { get; }  public float MaxSpeed { get; }
public void ResetPose(Vector3 position, Quaternion rotation)
```

- Joint signs: positive steering = left, positive wheel velocity = forward. Revolute drive targets are in degrees.
- Command sources must not fight (CLAUDE.md). The ramp lives inside the drive, so both sources share it.
- `DeliveryBot.prefab` is protected. Keep the existing field defaults so that no Configure re-run is needed.

## Tests at risk

- No EditMode test covers `DeliveryBotDrive` today. The new pure logic gets its own tests.
- `slip_probe.py` and `odom_eval.py` (core, PR #49 branch) are the Play-mode acceptance measurements.

## External constraints

- Physics runs at 50 Hz. The ramp step is `maxAccel · fixedDeltaTime`.
- Rough mechanics, to be confirmed in Play mode:
  - The hub motor peak is 10 N·m / 0.085 m ≈ 117 N at the contact patch, which gives a kingpin moment of
    ≈ 0.0445 · 117 ≈ 5.2 N·m. The servo limit is 5.9 N·m.
  - In reverse, a backward force at the left contact point gives a positive (left-turning) kingpin moment, and at
    the right contact point a negative one. This matches the logged stall: left at +0.455, right "follows".
- Traction: μ 0.9 · g ≈ 8.8 m/s² for the whole robot. The ramp limits must stay well below that.
- Core step controller (#19): `max_accel` and `max_decel` are 0.5 m/s², but `update_stop` sets 0 instantly.

## Open questions

1. **Pending Play-mode confirmation** (the first execution step, before T3): during a three-point turn in
   DriveTest, log the steering target, position and `jointForce`, plus the front wheel target and actual velocity
   and `jointForce`.
   - Expected: left steering force saturated at +5.9 N·m while the front wheel forces saturate in reverse.
   - If the cause turns out to be joint limits or drive stiffness instead, T3 is revised before it is executed.
   - Results go here.
2. Does the stall survive the ramp and the measured-angle wheel speeds? If so, T3 adds `frontWheelForceLimit`.

## Drive-by observations

- The steering targets slew, but the wheel speed ratios jump to the commanded geometry. That is fixed by this
  session's measured-angle ratios.
- The core step controller's instant stops (#19) and the odometry README's "limitations → sim #80" note are
  follow-ups in core.
