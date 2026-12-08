using UnityEngine;

namespace DeliveryBot
{
    /// <summary>
    /// The "SimOverlay" layer (index 10) holds visuals for the human viewer only (goal/spawn markers). Robot cameras
    /// (stereo, mono/side, depth ground truth) must not render it, so images the stack sees never contain markers.
    /// Tolerant of a project without the layer: Index is -1 and Mask is 0.
    /// </summary>
    public static class SimOverlayLayer
    {
        public const string Name = "SimOverlay";

        /// <summary>Layer index, or -1 if the layer is missing from the project.</summary>
        public static int Index => LayerMask.NameToLayer(Name);

        /// <summary>Layer bit mask, or 0 if the layer is missing.</summary>
        public static int Mask
        {
            get
            {
                int index = Index;
                return index < 0 ? 0 : 1 << index;
            }
        }

        /// <summary>Removes the overlay layer from the camera's culling mask (no-op if the layer is missing).</summary>
        public static void ExcludeFrom(Camera cam)
        {
            if (cam == null) return;
            cam.cullingMask &= ~Mask;
        }
    }
}
