using System.Collections.Generic;
using UnityEngine;

namespace DeliveryBot.Trams
{
    /// <summary>Material slot of a visual box (submesh index): painted body, roof sheet or plain dark parts.</summary>
    public enum TramMaterialSlot
    {
        Body = 0,
        Roof = 1,
        Dark = 2,
    }

    /// <summary>One axis-aligned box of a module's look, in module-local metres (x right, y up from the rail, z forward).</summary>
    public readonly struct TramBox
    {
        public readonly Vector3 Center;
        public readonly Vector3 Size;
        /// <summary>Material of the side faces (and of the top face unless <see cref="TopSlot"/> differs).</summary>
        public readonly TramMaterialSlot Slot;
        /// <summary>Material of the top face (the main body has a roof sheet on top).</summary>
        public readonly TramMaterialSlot TopSlot;

        public TramBox(Vector3 center, Vector3 size, TramMaterialSlot slot, TramMaterialSlot topSlot)
        {
            Center = center;
            Size = size;
            Slot = slot;
            TopSlot = topSlot;
        }

        public Vector3 Min => Center - 0.5f * Size;
        public Vector3 Max => Center + 0.5f * Size;
    }

    /// <summary>
    /// Pure description of the boxes that make up one tram module's look: main body, nose or tail cap, roof units, pantograph,
    /// bogie skirts and gangway bellows. No scene objects, so it is testable in EditMode; TramAgent turns it into a mesh.
    /// The collider is still one box per module (<see cref="BodyWidth"/> x <see cref="BodyHeight"/> x <see cref="ColliderLength"/>).
    /// </summary>
    public static class TramVisualLayout
    {
        public const float BodyWidth = 2.4f;
        public const float BodyHeight = 3.4f;
        /// <summary>Length of the collider box of every module (m).</summary>
        public const float ColliderLength = 8.0f;
        /// <summary>Visual length of the head module; the others are 0.2 m shorter. Gap to the next module: 0.1 m behind the head, 0.2 m between two middle modules.</summary>
        public const float HeadLength = 8.0f;
        public const float MiddleLength = 7.8f;

        public const float NoseLength = 0.8f;
        public const float NoseWidth = 2.0f;
        public const float NoseBottom = 0.25f;
        public const float NoseTop = 3.0f;

        public const float RoofUnitWidth = 0.9f;
        public const float RoofUnitLength = 1.6f;
        public const float RoofUnitHeight = 0.25f;
        public const float RoofUnitZ = 2.3f;
        /// <summary>Highest point of the roof units (m above the rail).</summary>
        public const float RoofUnitTop = BodyHeight + RoofUnitHeight;

        public const float PantographTop = 4.2f;

        public const float SkirtThickness = 0.08f;
        public const float SkirtBottom = 0.2f;
        public const float SkirtTop = 1.0f;
        public const float SkirtLength = 2.0f;
        public const float SkirtZ = 2.4f;

        public const float BellowsLength = 0.3f;
        public const float BellowsWidth = 2.1f;
        public const float BellowsBottom = 0.45f;
        public const float BellowsTop = 3.0f;

        /// <summary>Largest distance a box may stick out beyond the collider footprint at the sides and ends (bellows excepted).</summary>
        public const float Overshoot = 0.05f;
        /// <summary>Largest distance the bellows reach past the module end.</summary>
        public const float BellowsReach = 0.3f;

        /// <summary>Metres per repeat of the roof texture.</summary>
        public const float RoofTileMetres = 4.0f;

        /// <summary>Half a texel of the 512 px body texture: the body v range is inset by it, so Repeat wrap never blends the
        /// dark skirt (bottom) into the roof line (top) of the vertically non-seamless texture.</summary>
        public const float BodyVInset = 0.5f / 512f;

        /// <summary>Index of the module that carries the pantograph.</summary>
        public static int PantographModule(int moduleCount) => moduleCount / 2;

        /// <summary>Visual length of a module (m).</summary>
        public static float ModuleLength(int moduleIndex) => moduleIndex == 0 ? HeadLength : MiddleLength;

        /// <summary>
        /// The boxes of module <paramref name="moduleIndex"/> of a tram with <paramref name="moduleCount"/> modules. Index 0 is
        /// the head (nose), the last index the tail (cap); the pantograph sits on <see cref="PantographModule"/>. Clears the list first.
        /// </summary>
        public static void Boxes(int moduleIndex, int moduleCount, List<TramBox> output)
        {
            output.Clear();
            bool head = moduleIndex == 0;
            bool tail = moduleIndex == moduleCount - 1;
            float half = 0.5f * ModuleLength(moduleIndex);

            float zFront = head ? half - NoseLength : half;
            float zRear = tail ? -half + NoseLength : -half;
            output.Add(Box(0f, zRear, zFront, 0f, BodyHeight, BodyWidth, TramMaterialSlot.Body, TramMaterialSlot.Roof));

            if (head) output.Add(Cap(half - NoseLength, half));
            if (tail) output.Add(Cap(-half, -half + NoseLength));

            // Roof units
            for (int s = -1; s <= 1; s += 2)
                output.Add(Box(0f, s * RoofUnitZ - 0.5f * RoofUnitLength, s * RoofUnitZ + 0.5f * RoofUnitLength,
                    BodyHeight, RoofUnitTop, RoofUnitWidth, TramMaterialSlot.Roof, TramMaterialSlot.Roof));

            if (moduleIndex == PantographModule(moduleCount)) AddPantograph(output);

            // Bogie skirts: two per side
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (0.5f * BodyWidth - 0.5f * SkirtThickness + Overshoot - 0.01f);
                for (int s = -1; s <= 1; s += 2)
                    output.Add(Box(x, s * SkirtZ - 0.5f * SkirtLength, s * SkirtZ + 0.5f * SkirtLength,
                        SkirtBottom, SkirtTop, SkirtThickness, TramMaterialSlot.Dark, TramMaterialSlot.Dark));
            }

            // Gangway bellows on the rear end of every module but the last
            if (!tail)
                output.Add(Box(0f, -half - 0.25f, -half + 0.05f, BellowsBottom, BellowsTop, BellowsWidth,
                    TramMaterialSlot.Dark, TramMaterialSlot.Dark));
        }

        // Narrower and shorter than the body, set back from the side faces and the floor.
        private static TramBox Cap(float z0, float z1)
        {
            return Box(0f, z0, z1, NoseBottom, NoseTop, NoseWidth, TramMaterialSlot.Body, TramMaterialSlot.Roof);
        }

        private static void AddPantograph(List<TramBox> output)
        {
            const float baseTop = BodyHeight + 0.12f;
            output.Add(Box(0f, -0.5f, 0.5f, BodyHeight, baseTop, 1.2f, TramMaterialSlot.Dark, TramMaterialSlot.Dark));
            for (int s = -1; s <= 1; s += 2)
                output.Add(Box(0f, s * 0.35f - 0.03f, s * 0.35f + 0.03f, baseTop, PantographTop, 0.06f,
                    TramMaterialSlot.Dark, TramMaterialSlot.Dark));
            output.Add(Box(0f, -0.07f, 0.07f, PantographTop - 0.06f, PantographTop, 1.5f, TramMaterialSlot.Dark, TramMaterialSlot.Dark));
        }

        // Box from z0..z1 and y0..y1, centred at x (width given).
        private static TramBox Box(float x, float z0, float z1, float y0, float y1, float width,
            TramMaterialSlot slot, TramMaterialSlot topSlot)
        {
            return new TramBox(new Vector3(x, 0.5f * (y0 + y1), 0.5f * (z0 + z1)), new Vector3(width, y1 - y0, z1 - z0), slot, topSlot);
        }

        /// <summary>
        /// Texture coordinate of a point on a box face. Body: one module side maps to u 0..1 along the module and height to v 0..1
        /// (end faces: width to u). Roof and dark parts: metres divided by <see cref="RoofTileMetres"/>.
        /// </summary>
        public static Vector2 Uv(Vector3 p, Vector3 normal, TramMaterialSlot slot)
        {
            if (slot != TramMaterialSlot.Body)
            {
                if (Mathf.Abs(normal.y) > 0.5f) return new Vector2(p.x, p.z) / RoofTileMetres;
                if (Mathf.Abs(normal.x) > 0.5f) return new Vector2(p.z, p.y) / RoofTileMetres;
                return new Vector2(p.x, p.y) / RoofTileMetres;
            }
            float v = Mathf.Lerp(BodyVInset, 1f - BodyVInset, p.y / BodyHeight);
            if (Mathf.Abs(normal.x) > 0.5f) return new Vector2((p.z + 0.5f * ColliderLength) / ColliderLength, v);
            if (Mathf.Abs(normal.z) > 0.5f) return new Vector2((p.x + 0.5f * BodyWidth) / BodyWidth, v);
            return new Vector2((p.x + 0.5f * BodyWidth) / BodyWidth, (p.z + 0.5f * ColliderLength) / ColliderLength);
        }
    }
}
