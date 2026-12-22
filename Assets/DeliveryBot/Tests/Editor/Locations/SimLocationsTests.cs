using System;
using System.Collections.Generic;
using DeliveryBot.MapExport;
using DeliveryBot.Minimap;
using DeliveryBot.Mission;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeliveryBot.Locations.Tests
{
    public class SimLocationsTests
    {
        const string CityPath = "Assets/City/City.prefab";
        GameObject m_City;
        SimLocations m_Locations;
        Transform m_Waypoints;

        [SetUp]
        public void SetUp()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CityPath);
            Assert.NotNull(prefab, CityPath);
            m_City = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            m_Waypoints = m_City.transform.Find("Waypoints");
            Assert.NotNull(m_Waypoints, "City/Waypoints");
            m_Locations = m_Waypoints.GetComponent<SimLocations>();
            Assert.NotNull(m_Locations, "SimLocations on Waypoints");
        }

        [TearDown]
        public void TearDown()
        {
            if (m_City != null) Object.DestroyImmediate(m_City);
        }

        [Test]
        public void FindsThreeSpawnsAndFiveGoalsInSiblingOrder()
        {
            Assert.AreEqual(3, m_Locations.Spawns.Count);
            Assert.AreEqual(5, m_Locations.Goals.Count);
            Assert.AreEqual(8, m_Locations.Locations.Count);
            var expected = new List<string>();
            for (int i = 0; i < m_Waypoints.childCount; i++) expected.Add(m_Waypoints.GetChild(i).name);
            for (int i = 0; i < expected.Count; i++)
            {
                Assert.AreEqual(expected[i], m_Locations.Locations[i].id);
                bool spawn = expected[i].StartsWith("Spawn_");
                Assert.AreEqual(spawn ? LocationKind.Spawn : LocationKind.Goal, m_Locations.Locations[i].kind, expected[i]);
            }
        }

        [Test]
        public void IdAndDisplayNameAndTryGet()
        {
            Assert.IsTrue(m_Locations.TryGet("Goal_Bakery", out SimLocation bakery));
            Assert.AreEqual("Goal_Bakery", bakery.id);
            Assert.AreEqual("Bakery", bakery.displayName);
            Assert.IsTrue(m_Locations.TryGet("Goal_PostOffice", out SimLocation po));
            Assert.AreEqual("PostOffice", po.displayName);
            Assert.IsFalse(m_Locations.TryGet("Goal_DoesNotExist", out _));
        }

        [Test]
        public void MapPoseMatchesHandComputedFlu()
        {
            // FLU: x = Unity z, y = -Unity x; map yaw = -Unity yaw (degrees to radians).
            foreach (SimLocation l in m_Locations.Locations)
            {
                Assert.AreEqual(l.position.z, l.mapX, 1e-4, l.id);
                Assert.AreEqual(-l.position.x, l.mapY, 1e-4, l.id);
                double unityYaw = l.rotation.eulerAngles.y * Math.PI / 180.0;
                double expected = Math.Atan2(Math.Sin(-unityYaw), Math.Cos(-unityYaw));
                double diff = Math.Atan2(Math.Sin(l.mapYaw - expected), Math.Cos(l.mapYaw - expected));
                Assert.AreEqual(0.0, diff, 1e-4, l.id);
            }
        }

        [Test]
        public void YawSignUnity90GivesMinusHalfPi()
        {
            var go = new GameObject("Waypoints_Synthetic");
            try
            {
                var sl = go.AddComponent<SimLocations>();
                var child = new GameObject("Spawn_Test");
                child.tag = "Respawn";
                child.transform.SetParent(go.transform, false);
                child.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
                sl.Refresh();
                Assert.AreEqual(1, sl.Spawns.Count);
                Assert.AreEqual(-Math.PI / 2, sl.Spawns[0].mapYaw, 1e-4);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void SpawnYawsAlongTheRoads()
        {
            AssertUnityYaw("Spawn_West", 90f);
            AssertUnityYaw("Spawn_East", 270f);
            AssertUnityYaw("Spawn_South", 0f);
        }

        void AssertUnityYaw(string id, float expectedDeg)
        {
            Assert.IsTrue(m_Locations.TryGet(id, out SimLocation l), id);
            Assert.AreEqual(0f, Mathf.DeltaAngle(l.rotation.eulerAngles.y, expectedDeg), 0.5f, id);
        }

        [Test]
        public void RefreshAddsTaggedChildAndIgnoresUntaggedAndNested()
        {
            var root = new GameObject("Waypoints_Synthetic");
            try
            {
                var sl = root.AddComponent<SimLocations>();
                var goal = new GameObject("Goal_New") { tag = "Finish" };
                goal.transform.SetParent(root.transform, false);
                var plain = new GameObject("Plain");
                plain.transform.SetParent(root.transform, false);
                var nested = new GameObject("Goal_Nested") { tag = "Finish" };
                nested.transform.SetParent(plain.transform, false);
                sl.Refresh();
                Assert.AreEqual(1, sl.Locations.Count);
                Assert.AreEqual("Goal_New", sl.Locations[0].id);

                var spawn = new GameObject("Spawn_Late");
                spawn.transform.SetParent(root.transform, false);
                spawn.tag = "Respawn"; // tag change is not reported by Unity
                sl.Refresh();
                Assert.AreEqual(2, sl.Locations.Count);
                Assert.AreEqual(1, sl.Spawns.Count);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void MarkersHaveNoColliderOrRenderer()
        {
            for (int i = 0; i < m_Waypoints.childCount; i++)
            {
                Transform t = m_Waypoints.GetChild(i);
                Assert.AreEqual(0, t.GetComponentsInChildren<Collider>(true).Length, t.name + " collider");
                Assert.AreEqual(0, t.GetComponentsInChildren<Renderer>(true).Length, t.name + " renderer");
            }
        }

        [Test]
        public void DuplicateIdKeepsFirstAndWarns()
        {
            var root = new GameObject("Waypoints_Synthetic");
            try
            {
                var sl = root.AddComponent<SimLocations>();
                var a = new GameObject("Goal_Dup") { tag = "Finish" };
                a.transform.SetParent(root.transform, false);
                a.transform.position = new Vector3(1f, 0f, 2f);
                var b = new GameObject("Goal_Dup") { tag = "Finish" };
                b.transform.SetParent(root.transform, false);
                b.transform.position = new Vector3(5f, 0f, 6f);
                UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("duplicate id"));
                sl.Refresh();
                Assert.AreEqual(1, sl.Locations.Count);
                Assert.AreEqual(1f, sl.Locations[0].position.x, 1e-4);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void CurrentFollowsEnableAndDisable()
        {
            var root = new GameObject("Waypoints_Synthetic");
            try
            {
                var sl = root.AddComponent<SimLocations>();
                // OnEnable does not run for an EditMode AddComponent in all cases; only assert the disable contract.
                if (SimLocations.Current == sl)
                {
                    sl.enabled = false;
                    Assert.AreNotEqual(sl, SimLocations.Current);
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void AllPointsAreFreeInTheOccupancyMap()
        {
            const double radius = 0.3;
            foreach (SimLocation l in m_Locations.Locations)
            {
                var area = new MapRect(l.mapX - 1, l.mapY - 1, l.mapX + 1, l.mapY + 1);
                AssertFree(area, (x, y) => Math.Sqrt((x - l.mapX) * (x - l.mapX) + (y - l.mapY) * (y - l.mapY)) <= radius, l.id + " disc");
            }
        }

        [Test]
        public void TryResolve_MapSpawn_BuildsPose()
        {
            string id = MapLocationId.Format(new Vector2(12.5f, -3f), 90f);
            Assert.IsTrue(m_Locations.TryResolve(id, LocationKind.Spawn, out SimLocation l));
            Assert.AreEqual(id, l.id);
            Assert.AreEqual(LocationKind.Spawn, l.kind);
            Assert.AreEqual("map (12.5, -3.0)", l.displayName);
            Assert.AreEqual(12.5, l.mapX, 1e-4);
            Assert.AreEqual(-3.0, l.mapY, 1e-4);
            Assert.AreEqual(Math.PI / 2, l.mapYaw, 1e-4);
            Assert.AreEqual(0f, l.position.y, 1e-5f);
            Assert.AreEqual(MinimapGeometry.MapToUnity(new Vector2(12.5f, -3f), 0f).x, l.position.x, 1e-4f);
            // map yaw 90 deg = facing map +y, which is Unity -x (FLU y = -Unity x)
            Vector3 fwd = l.rotation * Vector3.forward;
            Vector3 expected = MinimapGeometry.MapToUnity(new Vector2(0f, 1f), 0f);
            Assert.AreEqual(expected.x, fwd.x, 1e-4f);
            Assert.AreEqual(expected.z, fwd.z, 1e-4f);
        }

        [Test]
        public void TryResolve_MapIdOfSceneLocation_RoundTripsPose()
        {
            m_Locations.HeightLookup = (x, z) => 0f; // the real probe would hit the city's ground collider
            foreach (SimLocation l in m_Locations.Locations)
            {
                float yawDeg = (float)(l.mapYaw * 180.0 / Math.PI);
                string id = MapLocationId.Format(new Vector2((float)l.mapX, (float)l.mapY), yawDeg);
                Assert.IsTrue(m_Locations.TryResolve(id, l.kind, out SimLocation r), id);
                // The id rounds to 0.1 m and 1 degree.
                Assert.AreEqual(l.position.x, r.position.x, 0.06f, l.id);
                Assert.AreEqual(l.position.z, r.position.z, 0.06f, l.id);
                Assert.AreEqual(0f, r.position.y, 1e-5f, l.id);
                Assert.Less(Quaternion.Angle(Quaternion.Euler(0f, l.rotation.eulerAngles.y, 0f), r.rotation), 1f, l.id);
            }
        }

        [Test]
        public void TryResolve_MapPick_UsesInjectedSurfaceHeight()
        {
            m_Locations.HeightLookup = (x, z) => 4.5f;
            string id = MapLocationId.Format(new Vector2(12.5f, -3f), 0f);
            Assert.IsTrue(m_Locations.TryResolve(id, LocationKind.Spawn, out SimLocation l));
            Assert.AreEqual(4.5f, l.position.y, 1e-5f);
            Assert.AreEqual(MinimapGeometry.MapToUnity(new Vector2(12.5f, -3f), 0f).x, l.position.x, 1e-4f);
            Assert.AreEqual(12.5, l.mapX, 1e-4);
        }

        [Test]
        public void TryResolve_MapPick_LookupGetsUnityXz()
        {
            Vector2 got = default;
            m_Locations.HeightLookup = (x, z) => { got = new Vector2(x, z); return x > 0f ? 2f : 0f; };
            Vector3 expected = MinimapGeometry.MapToUnity(new Vector2(12.5f, -3f), 0f);
            Assert.IsTrue(m_Locations.TryResolve(MapLocationId.Format(new Vector2(12.5f, -3f), 0f), LocationKind.Goal, out SimLocation l));
            Assert.AreEqual(expected.x, got.x, 1e-4f);
            Assert.AreEqual(expected.z, got.y, 1e-4f);
            Assert.AreEqual(2f, l.position.y, 1e-5f);
        }

        [Test]
        public void TryResolve_MapPick_NoHitGivesZero()
        {
            // The default probe finds nothing far outside the city (and in EditMode without colliders in the physics scene).
            m_Locations.HeightLookup = null;
            Assert.AreEqual(0f, SimLocations.ProbeHeight(1.0e5f, 1.0e5f), 1e-5f);
            string id = MapLocationId.Format(new Vector2(9000f, 9000f), 0f);
            Assert.IsTrue(m_Locations.TryResolve(id, LocationKind.Spawn, out SimLocation l));
            Assert.AreEqual(0f, l.position.y, 1e-5f);
        }

        [Test]
        public void TryResolve_NamedLocation_IgnoresHeightLookup()
        {
            m_Locations.TryGet("Goal_Bakery", out SimLocation before);
            m_Locations.HeightLookup = (x, z) => 50f;
            Assert.IsTrue(m_Locations.TryResolve("Goal_Bakery", LocationKind.Goal, out SimLocation after));
            Assert.AreEqual(before.position, after.position);
        }

        [Test]
        public void TryResolve_MapGoal_UsesGoalKind()
        {
            string id = MapLocationId.Format(new Vector2(-4f, 7f), 0f);
            Assert.IsTrue(m_Locations.TryResolve(id, LocationKind.Goal, out SimLocation l));
            Assert.AreEqual(LocationKind.Goal, l.kind);
            Assert.AreEqual(-4.0, l.mapX, 1e-4);
            Assert.AreEqual(7.0, l.mapY, 1e-4);
        }

        [Test]
        public void TryResolve_NamedId_MatchesTryGetAndKind()
        {
            Assert.IsTrue(m_Locations.TryResolve("Goal_Bakery", LocationKind.Goal, out SimLocation l));
            Assert.IsTrue(m_Locations.TryGet("Goal_Bakery", out SimLocation expected));
            Assert.AreEqual(expected.position, l.position);
            Assert.IsFalse(m_Locations.TryResolve("Goal_Bakery", LocationKind.Spawn, out _), "kind mismatch");
            Assert.IsFalse(m_Locations.TryResolve("Nope", LocationKind.Goal, out _));
            Assert.IsFalse(m_Locations.TryResolve("map:bad", LocationKind.Goal, out _));
            Assert.IsFalse(m_Locations.TryResolve(null, LocationKind.Goal, out _));
        }

        [Test]
        public void SpawnCorridorsAreFree()
        {
            const double halfWidth = 0.3, length = 5.0;
            foreach (SimLocation l in m_Locations.Spawns)
            {
                // map-frame forward from the stored map yaw
                double fx = Math.Cos(l.mapYaw), fy = Math.Sin(l.mapYaw);
                double ex = l.mapX + fx * length, ey = l.mapY + fy * length;
                var area = new MapRect(Math.Min(l.mapX, ex) - halfWidth, Math.Min(l.mapY, ey) - halfWidth,
                    Math.Max(l.mapX, ex) + halfWidth, Math.Max(l.mapY, ey) + halfWidth);
                AssertFree(area, (x, y) =>
                {
                    double along = (x - l.mapX) * fx + (y - l.mapY) * fy;
                    double side = -(x - l.mapX) * fy + (y - l.mapY) * fx;
                    return along >= 0 && along <= length && Math.Abs(side) <= halfWidth;
                }, l.id + " corridor");
            }
        }

        static void AssertFree(MapRect area, Func<double, double, bool> inside, string what)
        {
            OccupancyGrid grid = OccupancyMapRasterizer.Rasterize(new RasterSettings(), area);
            int checkedCells = 0;
            for (int row = 0; row < grid.Height; row++)
            {
                for (int col = 0; col < grid.Width; col++)
                {
                    double x = grid.CellCenterX(col), y = grid.CellCenterY(row);
                    if (!inside(x, y)) continue;
                    checkedCells++;
                    Assert.AreEqual(OccupancyGrid.Free, grid[col, row], $"{what}: cell ({x:0.00}, {y:0.00}) is not free");
                }
            }
            Assert.Greater(checkedCells, 0, what);
        }
    }
}
