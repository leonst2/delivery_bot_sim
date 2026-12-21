using System.Text;
using DeliveryBot.CityImport;
using NUnit.Framework;
using Unity.Robotics.ROSTCPConnector.ROSGeometry;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryBot.MapExport.Tests
{
    /// <summary>
    /// Census (#108): every spawn and goal point under <c>Waypoints</c> of a city scene must lie in an allowed zone of that
    /// scene's OSM snapshot (CitySim: augsburg, AugsburgKoeSim: augsburg_koe, Augsburg_largeSim: augsburg_large), or a mission to it has no path once the stack keeps to the zones. The waypoints were placed by hand.
    /// <para>The scene is opened additively (and closed again if this test opened it). The children of <c>Waypoints</c> are read
    /// directly instead of through <c>SimLocations</c>, because this test assembly does not reference that module; it lists the same
    /// objects (its children, spawn tag <c>Respawn</c>, goal tag <c>Finish</c>) and converts with the same <c>To&lt;FLU&gt;()</c>.</para>
    /// </summary>
    public class ZoneWaypointCensusTests
    {
        const double Resolution = 0.05;

        [TestCase("Assets/DeliveryBot/Scenes/CitySim.unity", "Assets/City/Osm/augsburg")]
        [TestCase("Assets/DeliveryBot/Scenes/AugsburgKoeSim.unity", "Assets/City/Osm/augsburg_koe")]
        [TestCase("Assets/DeliveryBot/Scenes/Augsburg_largeSim.unity", "Assets/City/Osm/augsburg_large")]
        public void EveryWaypoint_LiesInAnAllowedZone(string scenePath, string areaFolder)
        {
            Scene scene = SceneManager.GetSceneByPath(scenePath);
            bool opened = false;
            if (!scene.isLoaded)
            {
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
                opened = true;
            }
            try
            {
                Transform waypoints = FindWaypoints(scene);
                Assert.NotNull(waypoints, "Waypoints in " + scenePath);
                Assert.Greater(waypoints.childCount, 0, "no waypoints");

                var area = AreaDefinition.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(areaFolder, "area.json")));
                ZoneSource zones = ZoneSource.Load(areaFolder, ChunkGrid.FromArea(area, area.CreateProjection()));

                var failures = new StringBuilder();
                for (int i = 0; i < waypoints.childCount; i++)
                {
                    Transform t = waypoints.GetChild(i);
                    var map = t.position.To<FLU>();
                    byte code = CodeAt(zones, map.x, map.y);
                    if (!ZoneCode.IsAllowed(code))
                        failures.Append($"\n  {t.name} ({Tag(t)}): map ({map.x:0.00}, {map.y:0.00}), Unity {t.position}, zone code {code}");
                }
                Assert.IsEmpty(failures.ToString(), "waypoints outside the allowed zones (codes: see ZoneCode):" + failures);
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        /// <summary>The object named Waypoints (a root of CitySim, or under City in the other scenes).</summary>
        static Transform FindWaypoints(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == "Waypoints") return root.transform;
                Transform t = root.transform.Find("Waypoints");
                if (t != null) return t;
            }
            return null;
        }

        static string Tag(Transform t)
        {
            if (t.CompareTag("Respawn")) return "spawn";
            if (t.CompareTag("Finish")) return "goal";
            return "untagged";
        }

        /// <summary>The zone code of the cell that contains the map point (a 1 x 1 window of the 5 cm grid).</summary>
        static byte CodeAt(ZoneSource zones, double x, double y)
        {
            double ox = System.Math.Floor(x / Resolution) * Resolution, oy = System.Math.Floor(y / Resolution) * Resolution;
            return zones.Rasterize(new ZoneWindow(ox, oy, Resolution, 1, 1))[0];
        }
    }
}
