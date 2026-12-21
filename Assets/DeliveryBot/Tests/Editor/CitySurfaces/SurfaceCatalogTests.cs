using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.CitySurfaces.Tests
{
    public class SurfaceCatalogTests
    {
        private static string R(string cls, string kind, string tag, bool marked = false, bool bridge = false)
        {
            return SurfaceCatalog.Resolve(cls, kind, tag, marked, bridge);
        }

        [TestCase("Street", null, "Asphalt")]
        [TestCase("Street", "asphalt", "Asphalt")]
        [TestCase("Street", "sett", "Sett")]
        [TestCase("Street", "Cobblestone", "Sett")]
        [TestCase("Street", "paving_stones", "ConcreteSlabs")]
        [TestCase("Street", "concrete:plates", "ConcreteSlabs")]
        [TestCase("Street", "compacted", "Ground")]
        [TestCase("Street", "paved", "Asphalt")]
        [TestCase("Tram", null, "TramBed")]
        [TestCase("Tram", "asphalt", "TramBed")]
        [TestCase("Tram", "grass", "Grass")]
        [TestCase("Sidewalk", null, "ConcreteSlabs")]
        [TestCase("Sidewalk", "paving_stones", "ConcreteSlabs")]
        [TestCase("Sidewalk", "asphalt", "Asphalt")]
        [TestCase("Sidewalk", "sett", "Sett")]
        [TestCase("Sidewalk", "pebblestone", "Sett")]
        [TestCase("Sidewalk", "unhewn_cobblestone", "Sett")]
        [TestCase("Sidewalk", "fine_gravel", "Ground")]
        [TestCase("TrafficIsland", null, "ConcreteSlabs")]
        [TestCase("TrafficIsland", "asphalt", "Asphalt")]
        [TestCase("Meadow", null, "Grass")]
        [TestCase("Meadow", "sett", "Grass")]
        [TestCase("Water", null, "Water")]
        [TestCase("Bridge", null, "BridgeDeck")]
        [TestCase("Ground", null, "Ground")]
        [TestCase("Unclassified", "sett", "Ground")]
        [TestCase("Sidewalk", "grass", "Grass")]
        public void Resolve_by_class_and_tag(string cls, string tag, string expected)
        {
            Assert.AreEqual(expected, R(cls, "x", tag));
        }

        [Test]
        public void Crosswalk_marked_is_paint_unmarked_follows_street()
        {
            Assert.AreEqual("CrosswalkPaint", R("Crosswalk", "crossing-way", "asphalt", true));
            Assert.AreEqual("CrosswalkPaint", R("Crosswalk", "crossing-node", null, true));
            Assert.AreEqual("Asphalt", R("Crosswalk", "crossing-way", null, false));
            Assert.AreEqual("Sett", R("Crosswalk", "crossing-way", "sett", false));
        }

        [Test]
        public void Bridge_deck_overrides_tag_for_roads_and_walkways()
        {
            Assert.AreEqual("BridgeDeck", R("Street", "street", "asphalt", false, true));
            Assert.AreEqual("BridgeDeck", R("Sidewalk", "sidewalk-line", "paving_stones", false, true));
            Assert.AreEqual("BridgeDeck", R("Crosswalk", "crossing-way", null, false, true));
            Assert.AreEqual("CrosswalkPaint", R("Crosswalk", "crossing-way", null, true, true));
        }

        [Test]
        public void Tram_bed_rail_and_bridge_cases()
        {
            Assert.AreEqual("TramBed", R("Tram", "tram", null));
            Assert.AreEqual("BridgeDeck", R("Tram", "tram", null, false, true));
            Assert.AreEqual("Rail", R("Tram", "rail", null));
            Assert.AreEqual("Rail", R("Tram", "rail", "asphalt"));
            Assert.IsTrue(SurfaceCatalog.Get("Rail").HasPhysics, "like the other entries, although rails never get a collider");
            Assert.IsTrue(SurfaceCatalog.Get("TramBed").HasPhysics);
            Assert.AreNotEqual(SurfaceCatalog.Get("Asphalt").Texture, SurfaceCatalog.Get("TramBed").Texture);
            Assert.AreEqual(SurfaceTextureKind.TramBed, SurfaceCatalog.Get("TramBed").Texture);
            Assert.AreEqual(SurfaceTextureKind.Rail, SurfaceCatalog.Get("Rail").Texture);
            Assert.AreEqual(3f, SurfaceCatalog.Get("TramBed").TileWorldSize);
            Assert.AreEqual(1f, SurfaceCatalog.Get("Rail").TileWorldSize);
            Assert.AreEqual(0.75f, SurfaceCatalog.Get("TramBed").StaticFriction);
            Assert.AreEqual(0.7f, SurfaceCatalog.Get("TramBed").DynamicFriction);
        }

        [Test]
        public void Tram_vehicle_materials_exist_without_physics()
        {
            var body = SurfaceCatalog.Get("TramBody");
            var roof = SurfaceCatalog.Get("TramRoof");
            var dark = SurfaceCatalog.Get("TramDark");
            Assert.AreEqual(SurfaceTextureKind.TramBody, body.Texture);
            Assert.AreEqual(SurfaceTextureKind.TramRoof, roof.Texture);
            Assert.AreEqual(SurfaceTextureKind.None, dark.Texture);
            foreach (var s in new[] { body, roof, dark }) Assert.IsFalse(s.HasPhysics, s.Name);
            Assert.Greater(body.TileWorldSize, 0f);
            Assert.Greater(roof.TileWorldSize, 0f);
        }

        [Test]
        public void Side_walls_are_curb()
        {
            Assert.AreEqual("Curb", SurfaceCatalog.ResolveSideWall("Sidewalk"));
            Assert.AreEqual("Curb", SurfaceCatalog.ResolveSideWall("TrafficIsland"));
        }

        [TestCase("Building", "building", "Building")]
        [TestCase("Building", "building-roof", "BuildingRoof")]
        [TestCase("Vegetation", "tree-trunk", "TreeTrunk")]
        [TestCase("Vegetation", "tree-crown", "TreeCrown")]
        [TestCase("Barrier", "fence", "Barrier")]
        [TestCase("Barrier", "bridge-railing", "Barrier")]
        [TestCase("Furniture", "bench", "Furniture")]
        [TestCase("Steps", "steps", "ConcreteSlabs")]
        public void Obstacles_resolve_by_class_and_kind(string cls, string kind, string expected)
        {
            Assert.AreEqual(expected, SurfaceCatalog.ResolveObstacle(cls, kind));
        }

        [Test]
        public void Resolve_always_returns_a_catalog_entry_and_is_deterministic()
        {
            string[] classes = { "Unclassified", "Ignored", "Ground", "Street", "Sidewalk", "Crosswalk", "TrafficIsland", "Tram",
                "Meadow", "Water", "Bridge", "Building", "Vegetation", "Barrier", "Furniture", "Steps" };
            string[] tags = { null, "", "asphalt", "sett", "paving_stones", "grass", "weird", "SETT" };
            foreach (var c in classes)
            foreach (var t in tags)
            foreach (var marked in new[] { false, true })
            foreach (var bridge in new[] { false, true })
            {
                foreach (var kind in new[] { "k", "rail" })
                {
                    string a = R(c, kind, t, marked, bridge);
                    Assert.AreEqual(a, R(c, kind, t, marked, bridge));
                    Assert.DoesNotThrow(() => SurfaceCatalog.Get(a));
                }
            }
        }

        [Test]
        public void Asphalt_and_slab_friction_are_unchanged()
        {
            Assert.AreEqual(0.75f, SurfaceCatalog.Get("Asphalt").StaticFriction);
            Assert.AreEqual(0.7f, SurfaceCatalog.Get("Asphalt").DynamicFriction);
            Assert.AreEqual(0.7f, SurfaceCatalog.Get("ConcreteSlabs").StaticFriction);
            Assert.AreEqual(0.65f, SurfaceCatalog.Get("ConcreteSlabs").DynamicFriction);
            Assert.AreEqual(0.55f, SurfaceCatalog.Get("Grass").StaticFriction);
            Assert.AreEqual(0.5f, SurfaceCatalog.Get("Grass").DynamicFriction);
        }

        [Test]
        public void Every_material_has_a_friction_pair_except_water_and_names_are_unique()
        {
            var seen = new HashSet<string>();
            foreach (var s in SurfaceCatalog.All)
            {
                Assert.IsTrue(seen.Add(s.Name), s.Name);
                if (s.Name == "Water" || s.Name == "TramBody" || s.Name == "TramRoof" || s.Name == "TramDark")
                {
                    Assert.IsFalse(s.HasPhysics, s.Name);
                    if (s.Texture != SurfaceTextureKind.None) Assert.Greater(s.TileWorldSize, 0f, s.Name);
                    continue;
                }
                Assert.IsTrue(s.HasPhysics, s.Name);
                Assert.Greater(s.StaticFriction, 0f, s.Name);
                Assert.Greater(s.DynamicFriction, 0f, s.Name);
                Assert.LessOrEqual(s.DynamicFriction, s.StaticFriction, s.Name);
                if (s.Texture != SurfaceTextureKind.None) Assert.Greater(s.TileWorldSize, 0f, s.Name);
            }
            Assert.Throws<System.ArgumentException>(() => SurfaceCatalog.Get("Nope"));
        }

        public delegate SurfaceTexture Generator(int size, int seed);

        public static readonly Generator[] NewGenerators =
        {
            (s, seed) => SurfacePatterns.GenerateSett(s, seed),
            (s, seed) => SurfacePatterns.GenerateGrass(s, seed),
            (s, seed) => SurfacePatterns.GenerateGround(s, seed),
            (s, seed) => SurfacePatterns.GenerateWater(s, seed),
            (s, seed) => SurfacePatterns.GenerateFacade(s, seed),
            (s, seed) => SurfacePatterns.GenerateRoof(s, seed),
        };

        [Test]
        public void New_patterns_are_deterministic_sized_and_seed_dependent([ValueSource(nameof(NewGenerators))] Generator gen)
        {
            var a = gen(64, 1);
            var b = gen(64, 1);
            var c = gen(64, 2);
            Assert.AreEqual(64, a.Size);
            Assert.AreEqual(64 * 64, a.Albedo.Length);
            Assert.AreEqual(64 * 64, a.NormalMap.Length);
            Assert.AreEqual(64 * 64, a.Height.Length);
            bool differs = false;
            for (int i = 0; i < a.Albedo.Length; i++)
            {
                Assert.IsTrue(a.Albedo[i].Equals(b.Albedo[i]));
                Assert.IsTrue(a.NormalMap[i].Equals(b.NormalMap[i]));
                Assert.AreEqual(b.Height[i], a.Height[i]);
                Assert.AreEqual(255, a.Albedo[i].a);
                if (!a.Albedo[i].Equals(c.Albedo[i])) differs = true;
            }
            Assert.IsTrue(differs);
        }
    }
}
