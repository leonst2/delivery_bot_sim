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

1. **Play-mode confirmation (done 2026-12-06, CitySim street at ROS (−12, 0), unchanged drive).**
   - Probe: a temporary editor-update hook commanding `SetCommand` directly and logging joint positions, drive
     targets and `driveForce` per physics step. Not committed.
   - Three-point turn at ±20°, 0.5 m/s, then a 1 m/s cruise with an instant stop.

   | Phase | Left steer end / target | Left servo force | Front motor forces | True m | Rear wheels m |
   | --- | --- | --- | --- | --- | --- |
   | Forward, left lock | 23.1° / 23.9° | ≤ +5.3 N·m | ≤ 7.6 N·m | 1.190 | 1.188 |
   | Reverse, right lock | **26.1° / −17.1°** | **−5.90 (saturated)** | **FL −10.0 (saturated)** | 0.912 | **1.221** |
   | Forward, left lock again | 23.1° / 23.9° | ±5.9 while slewing | ≤ 8.1 N·m | 1.190 | 1.187 |
   | Instant stop from 1 m/s | – | – | all 10.0 (saturated) | 0.045 | 0.004 (0.013 m slide) |

   - Confirmed: when reversing starts, the speed jumps at once while the left wheel still points left.
     - The front-left motor gets the outer-wheel speed for the *commanded* right lock (0.62 m/s) but rolls at
       0.35 m/s, so it saturates at −10 N·m.
     - Its backward contact force, 4.45 cm outboard of the kingpin, holds the wheel at its +0.454 rad limit
       against the saturated servo for the whole leg.
     - The robot scrubs at 0.36 m/s while the rear wheels turn at 0.5 m/s.
   - Not the cause: the joint limits (the wheel only sits there because it's pushed) and the servo stiffness (the
     servo is force-limited, not stiffness-limited).
   - The fix matches T1/T3: ramped speed (small forces at the start) plus front wheel speeds from the measured
     angles (no saturation when a wheel is off target).
2. **Rerun after T3 (2026-12-06):**
   - Locked-wheel slide on stops: gone.
   - The left steering still stalls at +26° in reverse (servo −5.9 N·m) and stays stuck at standstill (`stop2`).
     Rear wheels read 1.058 m against 0.961 m true.
   - At the start of reversing (t = 6.06 s, body speed −0.01 m/s) the left servo is already saturated and the
     wheel doesn't move, while the right wheel swings 28° in 0.1 s. Front-left motor force −5.3 N·m.
   - Cause: steering rotation moves the contact point (4.45 cm outboard of the kingpin) along the wheel heading
     at −δ̇·y. When steering right (δ̇ < 0), the left tyre (y = +0.0445) must roll forward and the right tyre
     backward.
     - The hub motor's velocity target (reverse, or 0 at standstill) brakes the left wheel's rolling, so its
       kingpin moment stops the servo.
     - The right wheel's needed rolling agrees with the reverse drive, which explains the asymmetry.
   - So: add −δ̇·y to each front wheel's speed target (T3b). A force cap wouldn't help.

3. **Rerun after T3b (2026-12-06):**
   - At standstill the servo now swings the left wheel from +26° to −14° in about 0.3 s (previously stuck), and
     `stop2` ends at −15.8° against a −17.1° target.
   - While reversing straight away, the left wheel still stalls: it reaches about 0° and is then pushed back to
     +16…26°. The front-left motor still saturates, because at mismatched angles any speed difference saturates
     the stiff velocity drive.
   - A runtime test with the front motor force limit at 3 N·m (at most a 1.6 N·m kingpin moment) still stalled
     at +10…16°, with the servo saturated. So tyre side forces at large slip angles plus the 2 cm trail, which
     becomes a lead in reverse, also act.
   - Conclusion: don't start moving until the steering has aligned (T3c).

## Drive-by observations

- The steering targets slew, but the wheel speed ratios jump to the commanded geometry. That is fixed by this
  session's measured-angle ratios.
- The core step controller's instant stops (#19) and the odometry README's "limitations → sim #80" note are
  follow-ups in core.
