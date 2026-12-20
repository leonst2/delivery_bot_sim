# Brainstorm — minimap-square

> Divergent options. No commitments. No code.

## Topic

User request: make the minimap square instead of rectangular. This follows `minimap-follow`, on the same unpushed branch `forge/minimap-follow`.

## Context

- The map area is letterboxed by an `AspectRatioFitter` (FitInParent). Its ratio is the full view's aspect, about 2.3 for CitySim.
- The maximized panel is already square (`MinimapGeometry.MaximizedSize`), and the HUD slot is close to square.
- The follow window (minimap-follow) uses the full view's aspect, so it is about 345 × 150 m.

## Options

### Option A: Square views, layout untouched

**Approach.**
- The full view becomes the square that contains the map content: today's fit, widened to aspect 1. The aspect fitter is 1 and the camera render texture is square.
- The follow window is `followSpan` × `followSpan` (exactly 3 × 3 chunks), clamped into the content bounds, not the square margin.
- Where the content is narrower than the window, the window is centred on it.

**Costs.** Small. Two files of logic, plus tests. The prefab is unchanged: the builder already defaults the ratio to 1.

**Indicator.** ✅

---

### Option B: Square only in normal size

**Approach.** Square follow window; maximized keeps the city aspect.

**Costs.** The aspect fitter changes when maximizing (the ratio jumps). The maximized panel is square anyway, so the panel looks no different, just letterboxed.

**Indicator.** ⚠️ Inconsistent, and no real gain.

---

### Option C: Make the HUD slot square too

**Approach.** Change the `MinimapSlot` anchors in `SimHudPrefabBuilder` to a square that depends on screen size.

**Costs.** Anchors are fractions of the screen, so the slot is only square at one aspect ratio. It needs a layout component and a HUD prefab rebuild.

**Indicator.** ❌ Out of scope. The map itself is square under A, and the slot is close to square.

## Recommendation

Option A.
