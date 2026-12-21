using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryBot.CitySurfaces
{
    /// <summary>Which generated texture a catalog material uses.</summary>
    public enum SurfaceTextureKind
    {
        /// <summary>Plain colour, no texture.</summary>
        None,
        Slabs,
        Asphalt,
        Sett,
        Grass,
        Ground,
        Water,
        Facade,
        Roof,
        TramBody,
        TramRoof,
        TramBed,
        Rail
    }

    /// <summary>One catalog material: visual and physics parameters. Immutable.</summary>
    public sealed class SurfaceMaterialSpec
    {
        /// <summary>Catalog key (also the physics material's file name and the key of <see cref="SurfaceCatalog.Get"/>).</summary>
        public string Name { get; }

        /// <summary>File name (without extension) of the visual material in Assets/City/Surfaces. Differs from
        /// <see cref="Name"/> only for Asphalt and ConcreteSlabs, whose plain materials keep the hand-built city's tiling.</summary>
        public string MaterialName { get; }

        public float StaticFriction { get; }
        public float DynamicFriction { get; }

        /// <summary>False for water and the tram vehicle materials: no collider of their own, so no physics material.</summary>
        public bool HasPhysics { get; }

        public float Smoothness { get; }
        public SurfaceTextureKind Texture { get; }

        /// <summary>World size in metres that one texture repeat covers; 0 for untextured materials. The importer writes
        /// UV = metres / TileWorldSize, and the tiled materials have tiling 1.</summary>
        public float TileWorldSize { get; }

        /// <summary>Base colour (white for textured materials).</summary>
        public Color Color { get; }

        public SurfaceMaterialSpec(string name, string materialName, float staticFriction, float dynamicFriction, bool hasPhysics,
            float smoothness, SurfaceTextureKind texture, float tileWorldSize, Color color)
        {
            Name = name;
            MaterialName = materialName;
            StaticFriction = staticFriction;
            DynamicFriction = dynamicFriction;
            HasPhysics = hasPhysics;
            Smoothness = smoothness;
            Texture = texture;
            TileWorldSize = tileWorldSize;
            Color = color;
        }
    }

    /// <summary>
    /// Pure mapping from an imported surface (CityImport class name, piece kind, OSM surface tag) to a material of the city
    /// catalog. Keyed by plain strings so DeliveryBot.CitySurfaces does not depend on DeliveryBot.CityImport (the importer
    /// passes <c>CityClass.ToString()</c>, <c>SurfacePiece.Kind</c>, <c>.Surface</c>, <c>.Marked</c>, <c>.IsBridge</c>).
    ///
    /// Friction (tyres are Rubber 1.0 Multiply, so the ground's value is the effective one; static / dynamic):
    /// Asphalt 0.75/0.7 and ConcreteSlabs 0.7/0.65 are the README's values, unchanged. Other ground follows from them:
    /// Sett 0.65/0.6 (joints and polished stones), Grass 0.55/0.5 (soft, lowest), Ground 0.6/0.55 (loose fines),
    /// BridgeDeck 0.7/0.65 and Curb 0.7/0.65 (concrete like the slabs), CrosswalkPaint 0.65/0.6 (paint is slicker than asphalt),
    /// obstacles 0.6/0.6 (the engine default, they are only touched sideways).
    /// </summary>
    public static class SurfaceCatalog
    {
        public const string Asphalt = "Asphalt";
        public const string ConcreteSlabs = "ConcreteSlabs";
        public const string Sett = "Sett";
        public const string Grass = "Grass";
        public const string Water = "Water";
        public const string Curb = "Curb";
        public const string BridgeDeck = "BridgeDeck";
        public const string Building = "Building";
        public const string BuildingRoof = "BuildingRoof";
        public const string CrosswalkPaint = "CrosswalkPaint";
        public const string Ground = "Ground";
        public const string TreeTrunk = "TreeTrunk";
        public const string TreeCrown = "TreeCrown";
        public const string Barrier = "Barrier";
        public const string Furniture = "Furniture";
        public const string TramBed = "TramBed";
        public const string Rail = "Rail";
        // Tram vehicle materials (no physics: the trams have their own box colliders).
        public const string TramBody = "TramBody";
        public const string TramRoof = "TramRoof";
        public const string TramDark = "TramDark";

        private static readonly SurfaceMaterialSpec[] s_all =
        {
            Spec(Asphalt, "AsphaltTiled", 0.75f, 0.7f, 0.1f, SurfaceTextureKind.Asphalt, SurfaceTiling.AsphaltTileWorldSize, Color.white),
            Spec(ConcreteSlabs, "ConcreteSlabsTiled", 0.7f, 0.65f, 0.15f, SurfaceTextureKind.Slabs, SurfaceTiling.ConcreteSlabTileWorldSize, Color.white),
            Spec(Sett, Sett, 0.65f, 0.6f, 0.15f, SurfaceTextureKind.Sett, 2f, Color.white),
            Spec(Grass, Grass, 0.55f, 0.5f, 0.05f, SurfaceTextureKind.Grass, 4f, Color.white),
            Spec(Ground, Ground, 0.6f, 0.55f, 0.05f, SurfaceTextureKind.Ground, 4f, Color.white),
            new SurfaceMaterialSpec(Water, Water, 0f, 0f, false, 0.9f, SurfaceTextureKind.Water, 8f, Color.white),
            Spec(Curb, Curb, 0.7f, 0.65f, 0.1f, SurfaceTextureKind.None, 0f, new Color(0.62f, 0.61f, 0.59f)),
            Spec(BridgeDeck, BridgeDeck, 0.7f, 0.65f, 0.1f, SurfaceTextureKind.None, 0f, new Color(0.55f, 0.55f, 0.56f)),
            Spec(Building, Building, 0.6f, 0.6f, 0.1f, SurfaceTextureKind.Facade, 4f, Color.white),
            Spec(BuildingRoof, BuildingRoof, 0.6f, 0.6f, 0.1f, SurfaceTextureKind.Roof, 4f, Color.white),
            Spec(CrosswalkPaint, CrosswalkPaint, 0.65f, 0.6f, 0.2f, SurfaceTextureKind.None, 0f, Color.white),
            Spec(TreeTrunk, TreeTrunk, 0.6f, 0.6f, 0.05f, SurfaceTextureKind.None, 0f, new Color(0.30f, 0.22f, 0.15f)),
            Spec(TreeCrown, TreeCrown, 0.6f, 0.6f, 0.05f, SurfaceTextureKind.None, 0f, new Color(0.18f, 0.38f, 0.14f)),
            Spec(Barrier, Barrier, 0.6f, 0.6f, 0.1f, SurfaceTextureKind.None, 0f, new Color(0.45f, 0.45f, 0.47f)),
            Spec(Furniture, Furniture, 0.6f, 0.6f, 0.2f, SurfaceTextureKind.None, 0f, new Color(0.25f, 0.30f, 0.28f)),
            Spec(TramBed, TramBed, 0.75f, 0.7f, 0.1f, SurfaceTextureKind.TramBed, 3f, Color.white),
            Spec(Rail, Rail, 0.6f, 0.6f, 0.5f, SurfaceTextureKind.Rail, 1f, Color.white),
            new SurfaceMaterialSpec(TramBody, TramBody, 0f, 0f, false, 0.45f, SurfaceTextureKind.TramBody, 8f, Color.white),
            new SurfaceMaterialSpec(TramRoof, TramRoof, 0f, 0f, false, 0.3f, SurfaceTextureKind.TramRoof, 4f, Color.white),
            new SurfaceMaterialSpec(TramDark, TramDark, 0f, 0f, false, 0.2f, SurfaceTextureKind.None, 0f, new Color(0.13f, 0.14f, 0.16f)),
        };

        private static SurfaceMaterialSpec Spec(string name, string materialName, float stat, float dyn, float smooth,
            SurfaceTextureKind tex, float tile, Color color)
        {
            return new SurfaceMaterialSpec(name, materialName, stat, dyn, true, smooth, tex, tile, color);
        }

        /// <summary>All materials, in a fixed order.</summary>
        public static IReadOnlyList<SurfaceMaterialSpec> All => s_all;

        /// <summary>The spec for a catalog name; throws for an unknown name.</summary>
        public static SurfaceMaterialSpec Get(string name)
        {
            foreach (var s in s_all)
                if (s.Name == name) return s;
            throw new ArgumentException("Unknown surface catalog name '" + name + "'", nameof(name));
        }

        /// <summary>
        /// Top-face material of a generated surface piece. Deterministic. Rules, first match wins:
        /// water class -> Water; bridge class -> BridgeDeck; meadow class or surface=grass -> Grass;
        /// a marked crosswalk -> CrosswalkPaint; a tram rail (kind "rail") -> Rail; a tram bed -> BridgeDeck when isBridge, else TramBed;
        /// street and unmarked crosswalk -> BridgeDeck when isBridge, else by tag
        /// (sett group -> Sett, paving/concrete -> ConcreteSlabs, ground group -> Ground, otherwise Asphalt);
        /// sidewalk and traffic island -> BridgeDeck when isBridge, else by tag (asphalt -> Asphalt, sett -> Sett,
        /// ground group -> Ground, otherwise ConcreteSlabs); every other class (ground, unclassified, ignored) -> Ground.
        /// Tags are compared case-insensitively. Sett group: sett, cobblestone, unhewn_cobblestone, pebblestone (and their
        /// ":" variants). Paving group: paving_stones, concrete (and ":" variants such as concrete:plates).
        /// Ground group: compacted, fine_gravel, gravel, ground, unpaved, dirt, earth, sand, mud.
        /// </summary>
        public static string Resolve(string className, string kind, string surfaceTag, bool marked, bool isBridge = false)
        {
            string tag = Normalize(surfaceTag);
            switch (className)
            {
                case "Water": return Water;
                case "Bridge": return BridgeDeck;
                case "Meadow": return Grass;
            }
            if (tag == "grass") return Grass;

            switch (className)
            {
                case "Crosswalk":
                    if (marked) return CrosswalkPaint;
                    return Carriageway(tag, isBridge);
                case "Street":
                    return Carriageway(tag, isBridge);
                case "Tram":
                    if (kind == "rail") return Rail;
                    return isBridge ? BridgeDeck : TramBed;
                case "Sidewalk":
                case "TrafficIsland":
                    if (isBridge) return BridgeDeck;
                    if (tag == "asphalt") return Asphalt;
                    if (IsSett(tag)) return Sett;
                    if (IsGroundTag(tag)) return Ground;
                    return ConcreteSlabs;
                default:
                    return Ground;
            }
        }

        private static string Carriageway(string tag, bool isBridge)
        {
            if (isBridge) return BridgeDeck;
            if (IsSett(tag)) return Sett;
            if (IsPaving(tag)) return ConcreteSlabs;
            if (IsGroundTag(tag)) return Ground;
            return Asphalt;
        }

        /// <summary>Material of the side walls (curb faces) of a raised slab: always Curb.</summary>
        public static string ResolveSideWall(string className)
        {
            return Curb;
        }

        /// <summary>
        /// Material of an obstacle piece by its CityClass name and kind: Building -> BuildingRoof for kind "building-roof",
        /// else Building; Vegetation -> TreeCrown for "tree-crown", else TreeTrunk; Barrier (incl. kind "bridge-railing") ->
        /// Barrier; Furniture -> Furniture; Steps -> ConcreteSlabs; anything else -> Barrier.
        /// </summary>
        public static string ResolveObstacle(string className, string kind)
        {
            switch (className)
            {
                case "Building": return kind == "building-roof" ? BuildingRoof : Building;
                case "Vegetation": return kind == "tree-crown" ? TreeCrown : TreeTrunk;
                case "Furniture": return Furniture;
                case "Steps": return ConcreteSlabs;
                default: return Barrier;
            }
        }

        private static string Normalize(string tag)
        {
            return string.IsNullOrWhiteSpace(tag) ? "" : tag.Trim().ToLowerInvariant();
        }

        private static string Base(string tag)
        {
            int i = tag.IndexOf(':');
            return i < 0 ? tag : tag.Substring(0, i);
        }

        private static bool IsSett(string tag)
        {
            switch (Base(tag))
            {
                case "sett":
                case "cobblestone":
                case "unhewn_cobblestone":
                case "pebblestone":
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsPaving(string tag)
        {
            string b = Base(tag);
            return b == "paving_stones" || b == "concrete";
        }

        private static bool IsGroundTag(string tag)
        {
            switch (Base(tag))
            {
                case "compacted":
                case "fine_gravel":
                case "gravel":
                case "ground":
                case "unpaved":
                case "dirt":
                case "earth":
                case "sand":
                case "mud":
                    return true;
                default:
                    return false;
            }
        }
    }
}
