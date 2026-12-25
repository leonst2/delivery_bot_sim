# Brainstorm — camera-rates-disparity

> Divergent options. No commitments. No code.

## Topic

Stop the watchdog stops in the old-town run by lowering the simulated camera load on the TCP endpoint, and make the
disparity image (`/stereo/disparity`) actually reach the camera panel.

## Context

The old-town run (2026-12-25) had 178 `WATCHDOG_STOP`s. The endpoint (one Python thread) sat at 100 % CPU relaying four raw
cameras at 10 Hz (about 32 MB/s), so `/clock` reached ROS in bursts up to 0.42 s, longer than the 0.2 s watchdog; images
got through at only 3–4 Hz. The endpoint log also shows "incompatible QoS" for `/stereo/disparity` and
`/perception/side_points`: the core publishes them best-effort, the endpoint subscribes reliable, so the Disparity view
stays empty.

## Options

### Option A: Lower the camera rates in the setup window, fix QoS in the endpoint patch

**Approach.** `ConfigureRobot` sets the stereo and side camera rates (stereo 5 Hz, side 2 Hz); the endpoint's QoS patch
also switches a subscriber to best-effort when every publisher of its topic is best-effort.

**Requires.** Setup code + field defaults, a patch change, an image rebuild, one Configure run by the user.

**Costs.** Small. PERCEIVE waits up to 0.1 s more per step; side detections at 2 Hz.

**Enables.** Fixes every best-effort ROS → Unity topic at once, without touching core.

**Indicator.** ✅

---

### Option B: Raise the sim watchdog timeout

**Approach.** `watchdog_timeout: 0.5` in core `sim.yaml`.

**Requires.** A core PR.

**Costs.** Hides the symptom; a hung controller drives blind longer. Leaves the endpoint saturated and the images at 3–4 Hz.

**Enables.** Nothing beyond the quick fix.

**Indicator.** ⚠️

---

### Option C: Compressed images or a faster bridge

**Approach.** Publish JPEG/`CompressedImage` or replace the Python endpoint.

**Requires.** Topic-table change (types are fixed by the README), core stereo changes, or a new bridge.

**Costs.** Large; touches the topic contract across both repos.

**Enables.** Full rates in the long run.

**Indicator.** ❌ for now

---

## Considered and rejected

- Change the disparity publisher's QoS in core to reliable: fixes only one topic, and reliable images can block a slow link.
- Move the disparity into the Side view: the user chose to keep the layout.

## Recommendation

Option A: it removes the cause (endpoint load) and the QoS bug inside this repo, with sanctioned paths only.

## Open questions

None left.

## Decision

Chosen: Option A — 2026-12-25 — stereo 5 Hz, side 2 Hz; camera panel layout unchanged ("just make it show up"); stacked on
`forge/osm-polygon-area`.
