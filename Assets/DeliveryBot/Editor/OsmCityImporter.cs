using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DeliveryBot.CityImport;
using DeliveryBot.CitySurfaces;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace DeliveryBot.Editor
{
    /// <summary>
    /// Tools > City > Import OSM Map: turns the OSM snapshot of an area folder (area.json, snapshot.osm.json, overrides.json)
    /// into a chunked city prefab. Runs the tested pipeline (classify, surfaces, obstacles; all in map coordinates) and builds
    /// Unity meshes from the pieces: one mesh asset per chunk and material group (and collider flag) under
    /// Assets/City/&lt;City&gt;/Generated, and the prefab Assets/City/&lt;City&gt;/&lt;City&gt;City.prefab with children
    /// Chunk_rRR_cCC/&lt;group&gt;. Meshes are updated in place (stable GUIDs), stale ones are deleted, so a second run on the
    /// same snapshot changes nothing. Also writes import-summary.txt (no timestamps of the import itself).
    /// <para>Geometry comes in map coordinates, counter-clockwise from above; the FLU conversion flips the handedness, so
    /// every triangle is wound after the conversion so that its front face points up (tops), down (undersides) or outwards
    /// (walls). Normals and tangents are written explicitly (deterministic). UV = metres / the catalog material's tile size
    /// (top faces: Unity x, z; walls: distance along the wall and height).</para>
    /// </summary>
    public static class OsmCityImporter
    {
        public const string DefaultAreaFolder = "Assets/City/Osm/augsburg";
        public const string AreaFolderPrefKey = "DeliveryBot.OsmAreaFolder";

        [MenuItem("Tools/City/Import OSM Map")]
        public static void ImportMenu()
        {
            Import(EditorPrefs.GetString(AreaFolderPrefKey, DefaultAreaFolder));
        }

        /// <summary>Imports an area folder (project-relative, for example Assets/City/Osm/augsburg). Returns the output folder or null on failure.</summary>
        public static string Import(string areaFolder)
        {
            var timer = Stopwatch.StartNew();
            try
            {
                return ImportInternal(areaFolder, timer);
            }
            catch (Exception e)
            {
                Debug.LogError("OsmCityImporter: import failed: " + e);
                return null;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        // ------------------------------------------------------------------ pipeline

        private static string ImportInternal(string areaFolder, Stopwatch timer)
        {
            string areaDir = Path.GetFullPath(areaFolder);
            string areaPath = Path.Combine(areaDir, "area.json");
            string snapshotPath = Path.Combine(areaDir, "snapshot.osm.json");
            if (!File.Exists(areaPath) || !File.Exists(snapshotPath))
            {
                Debug.LogError("OsmCityImporter: " + areaFolder + " needs area.json and snapshot.osm.json.");
                return null;
            }

            Progress("Reading the snapshot", 0.02f);
            AreaDefinition area = AreaDefinition.Parse(File.ReadAllText(areaPath));
            if (string.IsNullOrEmpty(area.City))
            {
                Debug.LogError("OsmCityImporter: area.json has no \"city\".");
                return null;
            }
            string snapshotText = File.ReadAllText(snapshotPath);
            string snapshotTime = SnapshotTimestamp(snapshotText);
            GeoProjection projection = area.CreateProjection();
            ChunkGrid grid = ChunkGrid.FromArea(area, projection);
            OsmData data = OsmData.Parse(snapshotText);

            var overrideProblems = new List<string>();
            Dictionary<string, Classification> overrides = null;
            TramOverrides tramOverrides = null;
            BridgeOverrides bridgeOverrides = null;
            string overridesPath = Path.Combine(areaDir, "overrides.json");
            if (File.Exists(overridesPath))
            {
                string overridesText = File.ReadAllText(overridesPath);
                overrides = CityClassifier.ParseOverrides(overridesText, overrideProblems);
                tramOverrides = TramOverrides.Parse(overridesText, overrideProblems);
                bridgeOverrides = BridgeOverrides.Parse(overridesText, overrideProblems);
            }

            Progress("Classifying", 0.1f);
            CityClassification classification = CityClassifier.ClassifyAll(data, overrides);
            Progress("Generating surfaces", 0.2f);
            SurfaceResult surfaces = SurfaceGenerator.Generate(data, classification, projection, grid, bridgeOverrides);
            Progress("Generating obstacles", 0.35f);
            ObstacleResult obstacles = ObstacleGenerator.Generate(data, classification, projection, grid, surfaces);

            Progress("Deriving the tram network", 0.4f);
            TramNetworkResult tram = TramNetwork.Build(data, classification, projection, grid.Section, tramOverrides, grid.Mask);

            string cityName = char.ToUpperInvariant(area.City[0]) + area.City.Substring(1);
            string cityFolder = "Assets/City/" + cityName;
            string generatedFolder = cityFolder + "/Generated";
            EnsureFolder("Assets/City", cityName);
            EnsureFolder(cityFolder, "Generated");

            Progress("Building meshes", 0.45f);
            SortedDictionary<string, SortedDictionary<string, MeshBuilder>> chunks = BuildGroups(surfaces, obstacles, grid, out int rehomed, out int unplaced);

            Progress("Writing mesh assets", 0.6f);
            var meshes = new Dictionary<string, Mesh>(StringComparer.Ordinal);
            var produced = new HashSet<string>(StringComparer.Ordinal);
            string tramPath = generatedFolder + "/tram_network.json";
            string tramText = TramRoute.ToJson(tram.Routes);
            string fullTramPath = Path.GetFullPath(tramPath);
            if (!File.Exists(fullTramPath) || File.ReadAllText(fullTramPath) != tramText)
            {
                File.WriteAllText(fullTramPath, tramText, new UTF8Encoding(false));
            }
            produced.Add(tramPath);
            long vertices = 0, triangles = 0;
            int assetCount = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var chunk in chunks)
                {
                    foreach (var group in chunk.Value)
                    {
                        string assetName = "Chunk_" + chunk.Key + "_" + group.Key;
                        string path = generatedFolder + "/" + assetName + ".asset";
                        Mesh mesh = group.Value.WriteTo(AssetDatabase.LoadAssetAtPath<Mesh>(path), assetName, out bool isNew);
                        if (isNew) { AssetDatabase.CreateAsset(mesh, path); }
                        else { EditorUtility.SetDirty(mesh); }
                        meshes[assetName] = mesh;
                        produced.Add(path);
                        vertices += group.Value.VertexCount;
                        triangles += group.Value.TriangleCount;
                        assetCount++;
                    }
                }
                foreach (string guid in AssetDatabase.FindAssets("", new[] { generatedFolder }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!produced.Contains(path) && !AssetDatabase.IsValidFolder(path))
                    {
                        AssetDatabase.DeleteAsset(path);
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            AssetDatabase.ImportAsset(tramPath);
            AssetDatabase.SaveAssets();

            Progress("Building the prefab", 0.8f);
            string prefabPath = cityFolder + "/" + cityName + "City.prefab";
            SavePrefab(prefabPath, cityName + "City", chunks, generatedFolder, tramPath);

            Progress("Writing the summary", 0.95f);
            string summaryPath = cityFolder + "/import-summary.txt";
            string summary = FormatSummary(snapshotTime, classification, overrideProblems, surfaces, obstacles, tram, grid, chunks.Count, assetCount, rehomed, unplaced);
            string fullSummary = Path.GetFullPath(summaryPath);
            if (!File.Exists(fullSummary) || File.ReadAllText(fullSummary) != summary)
            {
                File.WriteAllText(fullSummary, summary, new UTF8Encoding(false));
            }
            AssetDatabase.ImportAsset(summaryPath);
            AssetDatabase.SaveAssets();

            Debug.Log("OsmCityImporter: " + cityName + " imported in " + timer.Elapsed.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture)
                      + " s: " + chunks.Count + " chunks, " + assetCount + " mesh assets, " + vertices + " vertices, " + triangles
                      + " triangles. Prefab " + prefabPath);
            return cityFolder;
        }

        private static void Progress(string info, float t)
        {
            EditorUtility.DisplayProgressBar("Import OSM Map", info, t);
        }

        private static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + name))
            {
                AssetDatabase.CreateFolder(parent, name);
            }
        }

        private static string SnapshotTimestamp(string snapshotText)
        {
            Match m = Regex.Match(snapshotText.Length > 4000 ? snapshotText.Substring(0, 4000) : snapshotText,
                "\"timestamp_osm_base\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : "unknown";
        }

        // ------------------------------------------------------------------ grouping

        private static SortedDictionary<string, SortedDictionary<string, MeshBuilder>> BuildGroups(SurfaceResult surfaces, ObstacleResult obstacles, ChunkGrid grid,
            out int rehomed, out int unplaced)
        {
            int rehomedCount = 0, unplacedCount = 0;
            var chunks = new SortedDictionary<string, SortedDictionary<string, MeshBuilder>>(StringComparer.Ordinal);

            foreach (SurfacePiece p in surfaces.Pieces)
            {
                if (!Home(grid, p.Row, p.Col, p.Bounds, p.Polygon, p.Mesh, ref rehomedCount, ref unplacedCount, out int row, out int col)) { continue; }
                string cls = p.Class.ToString();
                string topMat = SurfaceCatalog.Resolve(cls, p.Kind, p.Surface, p.Marked, p.IsBridge);
                if (p.Mesh.Indices.Count >= 3)
                {
                    // A piece fully covered by higher surfaces has no top left (and must not create an empty group).
                    MeshBuilder top = Group(chunks, row, col, topMat, p.HasCollider);
                    if (p.Slope != null) { top.AddSlopedTop(p.Mesh, p.Slope, TileOf(topMat)); }
                    else { top.AddTop(p.Mesh, p.TopHeight, true, TileOf(topMat)); }
                }
                if (p.SideWalls.Count > 0)
                {
                    string wallMat = SurfaceCatalog.ResolveSideWall(cls);
                    MeshBuilder walls = Group(chunks, row, col, wallMat, p.HasCollider);
                    if (p.Slope != null) { walls.AddSlopedWalls(p.SideWalls, p.Slope, TileOf(wallMat)); }
                    else { walls.AddWalls(p.SideWalls, TileOf(wallMat)); }
                }
            }

            // Tram rails: visual only (no collider), so the group is Rail_Visual.
            foreach (SurfacePiece p in surfaces.Rails)
            {
                if (!Home(grid, p.Row, p.Col, p.Bounds, p.Polygon, p.Mesh, ref rehomedCount, ref unplacedCount, out int row, out int col)) { continue; }
                string railMat = SurfaceCatalog.Resolve(p.Class.ToString(), p.Kind, p.Surface, p.Marked, p.IsBridge);
                if (p.Mesh.Indices.Count >= 3)
                {
                    Group(chunks, row, col, railMat, p.HasCollider).AddTop(p.Mesh, p.TopHeight, true, TileOf(railMat));
                }
                if (p.SideWalls.Count > 0)
                {
                    Group(chunks, row, col, railMat, p.HasCollider).AddWalls(p.SideWalls, TileOf(railMat));
                }
            }

            foreach (ObstaclePiece p in obstacles.Pieces)
            {
                if (!Home(grid, p.Row, p.Col, p.Bounds, p.Polygon, p.Mesh, ref rehomedCount, ref unplacedCount, out int row, out int col)) { continue; }
                string cls = p.Class.ToString();
                string wallMat = SurfaceCatalog.ResolveObstacle(cls, p.Kind);
                // The top of a building is its roof; everything else keeps the piece's material.
                if (p.Kind == "building-fill")
                {
                    // Collider only: no renderer, its own group so the visible building mesh stays unchanged.
                    MeshBuilder fill = Group(chunks, row, col, wallMat, p.HasCollider, true);
                    fill.AddTop(p.Mesh, p.TopHeight, true, TileOf(wallMat));
                    fill.AddWalls(p.SideWalls, TileOf(wallMat));
                    continue;
                }
                string topMat = p.Kind == "building" ? SurfaceCatalog.BuildingRoof : wallMat;
                MeshBuilder top = Group(chunks, row, col, topMat, p.HasCollider);
                top.AddTop(p.Mesh, p.TopHeight, true, TileOf(topMat));
                if (p.HasUnderside)
                {
                    top.AddTop(p.Mesh, p.BaseHeight, false, TileOf(topMat));
                }
                if (p.SideWalls.Count > 0)
                {
                    MeshBuilder walls = Group(chunks, row, col, wallMat, p.HasCollider);
                    walls.AddWalls(p.SideWalls, TileOf(wallMat));
                }
            }
            rehomed = rehomedCount;
            unplaced = unplacedCount;
            return chunks;
        }

        /// <summary>
        /// The chunk a piece is built into. Without a mask, or when the piece's own chunk is included, that is (row, col) unchanged.
        /// A piece whose bounds centre lies in an excluded chunk but which still covers included ground (a ring wrapped around the notch)
        /// is re-homed: first outline vertex (ring order) in an included chunk, else first mesh vertex, else the included chunk nearest
        /// the bounds centre (ties row-major). Meshes are in map coordinates under origin-placed chunk objects, so geometry does not move.
        /// Returns false only when the grid has no included chunk at all.
        /// </summary>
        private static bool Home(ChunkGrid grid, int row0, int col0, MapRect bounds, MapPolygon polygon, TriangleMesh mesh,
            ref int rehomed, ref int unplaced, out int row, out int col)
        {
            row = row0;
            col = col0;
            if (grid.Mask == null || grid.IsIncluded(row0, col0)) { return true; }
            if (grid.IncludedChunks.Count == 0) { unplaced++; return false; }
            rehomed++;
            if (polygon != null && FirstIncluded(grid, polygon.Outer, out row, out col)) { return true; }
            if (mesh != null && FirstIncluded(grid, mesh.Vertices, out row, out col)) { return true; }
            double best = double.MaxValue;
            foreach (ChunkIndex c in grid.IncludedChunks)
            {
                MapRect r = grid.ChunkBounds(c.Row, c.Col);
                double dx = (r.MinX + r.MaxX) * 0.5 - bounds.CenterX;
                double dy = (r.MinY + r.MaxY) * 0.5 - bounds.CenterY;
                double d = dx * dx + dy * dy;
                if (d < best) { best = d; row = c.Row; col = c.Col; }
            }
            return true;
        }

        private static bool FirstIncluded(ChunkGrid grid, IReadOnlyList<MapPoint> points, out int row, out int col)
        {
            for (int i = 0; i < points.Count; i++)
            {
                grid.ChunkOf(points[i].X, points[i].Y, out row, out col);
                if (grid.IsIncluded(row, col)) { return true; }
            }
            row = 0;
            col = 0;
            return false;
        }

        private static float TileOf(string catalogName)
        {
            float t = SurfaceCatalog.Get(catalogName).TileWorldSize;
            return t > 0f ? t : 1f;
        }

        private static MeshBuilder Group(SortedDictionary<string, SortedDictionary<string, MeshBuilder>> chunks, int row, int col,
            string material, bool collider, bool colliderOnly = false)
        {
            string chunkName = ChunkGrid.Name(row, col);
            if (!chunks.TryGetValue(chunkName, out var groups))
            {
                groups = new SortedDictionary<string, MeshBuilder>(StringComparer.Ordinal);
                chunks.Add(chunkName, groups);
            }
            bool physics = SurfaceCatalog.Get(material).HasPhysics;
            bool hasCollider = collider && physics;
            string name = colliderOnly ? material + "_Collider" : material + (physics && !hasCollider ? "_Visual" : "");
            if (!groups.TryGetValue(name, out MeshBuilder b))
            {
                b = new MeshBuilder(material, hasCollider, colliderOnly);
                groups.Add(name, b);
            }
            return b;
        }

        // ------------------------------------------------------------------ prefab

        /// <summary>
        /// Writes the prefab. An existing prefab is opened and synced in place (objects and components are reused by name), because
        /// a freshly built object tree gets new random file ids on every save and the file would change on every import.
        /// </summary>
        private static void SavePrefab(string prefabPath, string rootName,
            SortedDictionary<string, SortedDictionary<string, MeshBuilder>> chunks, string generatedFolder, string tramNetworkPath)
        {
            bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null;
            Scene preview = default;
            GameObject root;
            if (exists)
            {
                root = PrefabUtility.LoadPrefabContents(prefabPath);
            }
            else
            {
                preview = EditorSceneManager.NewPreviewScene();
                root = new GameObject(rootName);
                SceneManager.MoveGameObjectToScene(root, preview);
            }
            try
            {
                root.name = rootName;
                root.layer = 0;
                root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                root.transform.localScale = Vector3.one;

                RemoveChildrenExcept(root.transform, new HashSet<string>(chunks.Keys.Select(k => "Chunk_" + k), StringComparer.Ordinal));
                int chunkIndex = 0;
                foreach (var chunk in chunks)
                {
                    Transform chunkTransform = GetOrAddChild(root.transform, "Chunk_" + chunk.Key, chunkIndex++);
                    RemoveChildrenExcept(chunkTransform, new HashSet<string>(chunk.Value.Keys, StringComparer.Ordinal));
                    int groupIndex = 0;
                    foreach (var group in chunk.Value)
                    {
                        Transform t = GetOrAddChild(chunkTransform, group.Key, groupIndex++);
                        GameObject go = t.gameObject;
                        string assetName = "Chunk_" + chunk.Key + "_" + group.Key;
                        Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(generatedFolder + "/" + assetName + ".asset");

                        if (group.Value.ColliderOnly)
                        {
                            MeshRenderer oldRenderer = go.GetComponent<MeshRenderer>();
                            if (oldRenderer != null) { UnityEngine.Object.DestroyImmediate(oldRenderer); }
                            MeshFilter oldFilter = go.GetComponent<MeshFilter>();
                            if (oldFilter != null) { UnityEngine.Object.DestroyImmediate(oldFilter); }
                        }
                        else
                        {
                            MeshFilter filter = go.GetComponent<MeshFilter>();
                            if (filter == null) { filter = go.AddComponent<MeshFilter>(); }
                            filter.sharedMesh = mesh;
                            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
                            if (renderer == null) { renderer = go.AddComponent<MeshRenderer>(); }
                            renderer.sharedMaterial = CitySurfaceBuilder.LoadMaterial(group.Value.Material);
                        }
                        MeshCollider collider = go.GetComponent<MeshCollider>();
                        if (group.Value.HasCollider)
                        {
                            if (collider == null) { collider = go.AddComponent<MeshCollider>(); }
                            collider.sharedMesh = mesh;
                            collider.sharedMaterial = CitySurfaceBuilder.LoadPhysicsMaterial(group.Value.Material);
                        }
                        else if (collider != null)
                        {
                            UnityEngine.Object.DestroyImmediate(collider);
                        }
                    }
                }
                // The runtime finds the tram network through the prefab root (added once, then reused).
                TramNetworkAsset networkComponent = root.GetComponent<TramNetworkAsset>();
                if (networkComponent == null) { networkComponent = root.AddComponent<TramNetworkAsset>(); }
                var networkObject = new SerializedObject(networkComponent);
                networkObject.FindProperty("network").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TextAsset>(tramNetworkPath);
                networkObject.FindProperty("tramBody").objectReferenceValue = CitySurfaceBuilder.LoadMaterial(SurfaceCatalog.TramBody);
                networkObject.FindProperty("tramRoof").objectReferenceValue = CitySurfaceBuilder.LoadMaterial(SurfaceCatalog.TramRoof);
                networkObject.FindProperty("tramDark").objectReferenceValue = CitySurfaceBuilder.LoadMaterial(SurfaceCatalog.TramDark);
                networkObject.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                if (exists)
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(root);
                    EditorSceneManager.ClosePreviewScene(preview);
                }
            }
        }

        private static Transform GetOrAddChild(Transform parent, string name, int siblingIndex)
        {
            Transform child = parent.Find(name);
            if (child == null)
            {
                child = new GameObject(name).transform;
                child.SetParent(parent, false);
            }
            child.gameObject.layer = 0;
            child.localPosition = Vector3.zero;
            child.localRotation = Quaternion.identity;
            child.localScale = Vector3.one;
            child.SetSiblingIndex(siblingIndex);
            return child;
        }

        private static void RemoveChildrenExcept(Transform parent, HashSet<string> keep)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform c = parent.GetChild(i);
                if (!keep.Contains(c.name))
                {
                    UnityEngine.Object.DestroyImmediate(c.gameObject);
                }
            }
        }

        // ------------------------------------------------------------------ summary

        private static string FormatSummary(string snapshotTime, CityClassification classification, List<string> overrideProblems,
            SurfaceResult surfaces, ObstacleResult obstacles, TramNetworkResult tram, ChunkGrid grid, int chunkCount, int meshCount, int rehomed, int unplaced)
        {
            var sb = new StringBuilder();
            sb.Append("Snapshot: ").Append(snapshotTime).Append('\n');
            sb.Append("Grid: ").Append(grid.Rows).Append(" x ").Append(grid.Cols).Append(" chunks (").Append(grid.Count)
                .Append("), chunks with geometry: ").Append(chunkCount).Append(", mesh assets: ").Append(meshCount).Append('\n');
            if (grid.Mask != null)
            {
                sb.Append("Area mask: included chunks ").Append(grid.Mask.IncludedCount.ToString(CultureInfo.InvariantCulture))
                    .Append(", excluded ").Append(grid.Mask.ExcludedCount.ToString(CultureInfo.InvariantCulture))
                    .Append(", cut ").Append(grid.Mask.CutCount.ToString(CultureInfo.InvariantCulture))
                    .Append(", re-homed pieces ").Append(rehomed.ToString(CultureInfo.InvariantCulture))
                    .Append(", unplaced pieces ").Append(unplaced.ToString(CultureInfo.InvariantCulture))
                    .Append(", polygon area ").Append(grid.Mask.PolygonArea.ToString("0.0", CultureInfo.InvariantCulture)).Append(" m2\n");
            }
            sb.Append('\n').Append("Elements per class\n");
            sb.Append(classification.FormatSummary().Replace("\r\n", "\n"));
            foreach (string p in overrideProblems) { sb.Append("Override problem: ").Append(p).Append('\n'); }

            sb.Append('\n').Append("Surface pieces per kind (").Append(surfaces.Pieces.Count).Append(", ")
                .Append(surfaces.TriangleCount).Append(" triangles)\n");
            foreach (var g in surfaces.Pieces.GroupBy(p => p.Kind).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                sb.Append("  ").Append(g.Key).Append(": ").Append(g.Count()).Append('\n');
            }
            sb.Append("Surface railings: ").Append(surfaces.Railings.Count).Append('\n');
            sb.Append("Tram beds: ").Append(surfaces.Pieces.Count(p => p.Kind == "tram"))
                .Append(", rails: ").Append(surfaces.Rails.Count).Append('\n');
            sb.Append("Surface dropped polygons: ").Append(surfaces.DroppedPolygons).Append(", fallback pieces: ").Append(surfaces.FallbackPieces).Append('\n');
            foreach (string p in surfaces.Problems) { sb.Append("Surface problem: ").Append(p).Append('\n'); }

            sb.Append('\n').Append("Tram routes: ").Append(tram.Routes.Count).Append('\n');
            for (int i = 0; i < tram.Routes.Count; i++)
            {
                TramRoute route = tram.Routes[i];
                MapPoint a = route.Points[0];
                MapPoint b = route.Points[route.Points.Count - 1];
                sb.Append("  route ").Append(i + 1).Append(": ").Append(route.Length.ToString("0.0", CultureInfo.InvariantCulture))
                    .Append(" m, entry (").Append(a.X.ToString("0.0", CultureInfo.InvariantCulture)).Append(", ")
                    .Append(a.Y.ToString("0.0", CultureInfo.InvariantCulture)).Append("), exit (")
                    .Append(b.X.ToString("0.0", CultureInfo.InvariantCulture)).Append(", ")
                    .Append(b.Y.ToString("0.0", CultureInfo.InvariantCulture)).Append("), ways ")
                    .Append(string.Join(" ", route.WayIds)).Append('\n');
            }
            foreach (string p in tram.Problems) { sb.Append("Tram problem: ").Append(p).Append('\n'); }

            sb.Append('\n').Append("Obstacle pieces per kind (").Append(obstacles.Pieces.Count).Append(", ")
                .Append(obstacles.TriangleCount).Append(" triangles)\n");
            foreach (var g in obstacles.Pieces.GroupBy(p => p.Kind).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                sb.Append("  ").Append(g.Key).Append(": ").Append(g.Count()).Append('\n');
            }
            sb.Append("Obstacle dropped polygons: ").Append(obstacles.DroppedPolygons).Append('\n');
            sb.Append("Skipped\n");
            foreach (var kv in obstacles.Skipped) { sb.Append("  ").Append(kv.Key).Append(": ").Append(kv.Value).Append('\n'); }
            foreach (string p in obstacles.Problems) { sb.Append("Obstacle problem: ").Append(p).Append('\n'); }
            return sb.ToString();
        }

        // ------------------------------------------------------------------ mesh builder

        /// <summary>Accumulates the geometry of one chunk and material group, in Unity world coordinates.</summary>
        private sealed class MeshBuilder
        {
            public readonly string Material;
            public readonly bool HasCollider;
            public readonly bool ColliderOnly;

            private readonly List<Vector3> positions = new List<Vector3>();
            private readonly List<Vector3> normals = new List<Vector3>();
            private readonly List<Vector4> tangents = new List<Vector4>();
            private readonly List<Vector2> uvs = new List<Vector2>();
            private readonly List<int> indices = new List<int>();

            public MeshBuilder(string material, bool hasCollider, bool colliderOnly = false)
            {
                Material = material;
                ColliderOnly = colliderOnly;
                HasCollider = hasCollider;
            }

            public int VertexCount => positions.Count;
            public int TriangleCount => indices.Count / 3;

            /// <summary>A flat face from a map-space triangle mesh at height z; up = front face points up, else down.</summary>
            public void AddTop(TriangleMesh mesh, double z, bool up, float tile)
            {
                if (mesh == null || mesh.Indices.Count < 3) { return; }
                int start = positions.Count;
                Vector3 normal = up ? Vector3.up : Vector3.down;
                // UV direction u = +x, v = +z; the bitangent (cross(normal, tangent) * w) must point to +z.
                var tangent = new Vector4(1f, 0f, 0f, up ? -1f : 1f);
                foreach (MapPoint v in mesh.Vertices)
                {
                    Vector3 p = GeoProjection.ToUnity(v, (float)z);
                    positions.Add(p);
                    normals.Add(normal);
                    tangents.Add(tangent);
                    uvs.Add(new Vector2(p.x / tile, p.z / tile));
                }
                for (int i = 0; i + 2 < mesh.Indices.Count; i += 3)
                {
                    AddTriangle(start + mesh.Indices[i], start + mesh.Indices[i + 1], start + mesh.Indices[i + 2], normal);
                }
            }

            /// <summary>
            /// A sloped face (ramp top): vertices at the profile height, smooth normals from the area-weighted triangle normals, front face up.
            /// Separate from <see cref="AddTop"/>, which stays the only path of flat pieces.
            /// </summary>
            public void AddSlopedTop(TriangleMesh mesh, SlopeProfile profile, float tile)
            {
                if (mesh == null || mesh.Indices.Count < 3) { return; }
                int start = positions.Count;
                foreach (MapPoint v in mesh.Vertices)
                {
                    Vector3 p = GeoProjection.ToUnity(v, (float)profile.HeightAt(v));
                    positions.Add(p);
                    normals.Add(Vector3.zero);
                    tangents.Add(Vector4.zero);
                    uvs.Add(new Vector2(p.x / tile, p.z / tile));
                }
                for (int i = 0; i + 2 < mesh.Indices.Count; i += 3)
                {
                    int firstIndex = indices.Count;
                    AddTriangle(start + mesh.Indices[i], start + mesh.Indices[i + 1], start + mesh.Indices[i + 2], Vector3.up);
                    int a = indices[firstIndex], b = indices[firstIndex + 1], c = indices[firstIndex + 2];
                    Vector3 area = Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]);
                    normals[a] += area;
                    normals[b] += area;
                    normals[c] += area;
                }
                for (int k = start; k < positions.Count; k++)
                {
                    Vector3 n = normals[k].sqrMagnitude > 1e-12f ? normals[k].normalized : Vector3.up;
                    normals[k] = n;
                    // u direction +x projected onto the face; the bitangent must point to +z (w = -1 as for a flat top).
                    Vector3 t = Vector3.right - n * Vector3.Dot(n, Vector3.right);
                    t = t.sqrMagnitude > 1e-12f ? t.normalized : Vector3.right;
                    tangents[k] = new Vector4(t.x, t.y, t.z, -1f);
                }
            }

            /// <summary>
            /// Side faces of a sloped piece: the top edge follows the profile, the bottom edge is the deck thickness below it (never
            /// below the wall's own bottom), so a ramp stays open underneath.
            /// </summary>
            public void AddSlopedWalls(List<SideWall> walls, SlopeProfile profile, float tile)
            {
                float along = 0f;
                foreach (SideWall w in walls)
                {
                    double dx = w.B.X - w.A.X, dy = w.B.Y - w.A.Y;
                    double len = Math.Sqrt(dx * dx + dy * dy);
                    if (len < 1e-6) { continue; }
                    double topA = profile.HeightAt(w.A), topB = profile.HeightAt(w.B);
                    double bottomA = Math.Max(w.BottomZ, topA - SurfaceHeights.DeckThickness);
                    double bottomB = Math.Max(w.BottomZ, topB - SurfaceHeights.DeckThickness);
                    bool flatA = topA - bottomA < 1e-6, flatB = topB - bottomB < 1e-6;
                    if (flatA && flatB) { continue; }
                    Vector3 outward = GeoProjection.ToUnity(new MapPoint(dy / len, -dx / len), 0f);
                    Vector3 dir = GeoProjection.ToUnity(new MapPoint(dx / len, dy / len), 0f);
                    float handed = Vector3.Dot(Vector3.Cross(outward, dir), Vector3.up) >= 0f ? 1f : -1f;
                    var tangent = new Vector4(dir.x, dir.y, dir.z, handed);
                    float u0 = along / tile, u1 = (along + (float)len) / tile;

                    int start = positions.Count;
                    AddWallVertex(GeoProjection.ToUnity(w.A, (float)bottomA), outward, tangent, new Vector2(u0, (float)bottomA / tile));
                    AddWallVertex(GeoProjection.ToUnity(w.B, (float)bottomB), outward, tangent, new Vector2(u1, (float)bottomB / tile));
                    AddWallVertex(GeoProjection.ToUnity(w.B, (float)topB), outward, tangent, new Vector2(u1, (float)topB / tile));
                    AddWallVertex(GeoProjection.ToUnity(w.A, (float)topA), outward, tangent, new Vector2(u0, (float)topA / tile));
                    if (flatA)
                    {
                        AddTriangle(start + 1, start + 2, start + 3, outward);      // A has no height: one triangle (B bottom, B top, A)
                    }
                    else if (flatB)
                    {
                        AddTriangle(start, start + 1, start + 3, outward);          // B has no height: one triangle (A bottom, B, A top)
                    }
                    else
                    {
                        AddTriangle(start, start + 1, start + 2, outward);
                        AddTriangle(start, start + 2, start + 3, outward);
                    }
                    along += (float)len;
                }
            }

            /// <summary>Vertical faces; the outside is on the right of A to B (map coordinates).</summary>
            public void AddWalls(List<SideWall> walls, float tile)
            {
                float along = 0f;
                foreach (SideWall w in walls)
                {
                    double dx = w.B.X - w.A.X, dy = w.B.Y - w.A.Y;
                    double len = Math.Sqrt(dx * dx + dy * dy);
                    if (len < 1e-6 || w.TopZ - w.BottomZ < 1e-9) { continue; }
                    // Right-hand normal in map coordinates, converted as a direction.
                    Vector3 outward = GeoProjection.ToUnity(new MapPoint(dy / len, -dx / len), 0f);
                    Vector3 dir = GeoProjection.ToUnity(new MapPoint(dx / len, dy / len), 0f);
                    // Bitangent is +y (v = height); w follows from cross(normal, tangent).
                    float handed = Vector3.Dot(Vector3.Cross(outward, dir), Vector3.up) >= 0f ? 1f : -1f;
                    var tangent = new Vector4(dir.x, dir.y, dir.z, handed);

                    int start = positions.Count;
                    float u0 = along / tile, u1 = (along + (float)len) / tile;
                    float v0 = (float)w.BottomZ / tile, v1 = (float)w.TopZ / tile;
                    AddWallVertex(GeoProjection.ToUnity(w.A, (float)w.BottomZ), outward, tangent, new Vector2(u0, v0));
                    AddWallVertex(GeoProjection.ToUnity(w.B, (float)w.BottomZ), outward, tangent, new Vector2(u1, v0));
                    AddWallVertex(GeoProjection.ToUnity(w.B, (float)w.TopZ), outward, tangent, new Vector2(u1, v1));
                    AddWallVertex(GeoProjection.ToUnity(w.A, (float)w.TopZ), outward, tangent, new Vector2(u0, v1));
                    AddTriangle(start, start + 1, start + 2, outward);
                    AddTriangle(start, start + 2, start + 3, outward);
                    along += (float)len;
                }
            }

            private void AddWallVertex(Vector3 p, Vector3 normal, Vector4 tangent, Vector2 uv)
            {
                positions.Add(p);
                normals.Add(normal);
                tangents.Add(tangent);
                uvs.Add(uv);
            }

            /// <summary>Adds a triangle whose front face (Unity: clockwise seen from the front, cross(b - a, c - a) points to the viewer) faces the wanted direction.</summary>
            private void AddTriangle(int a, int b, int c, Vector3 wanted)
            {
                Vector3 n = Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]);
                if (Vector3.Dot(n, wanted) < 0f)
                {
                    int t = b; b = c; c = t;
                }
                indices.Add(a);
                indices.Add(b);
                indices.Add(c);
            }

            /// <summary>Fills the (existing or new) mesh in place.</summary>
            public Mesh WriteTo(Mesh existing, string name, out bool isNew)
            {
                isNew = existing == null;
                Mesh mesh = existing != null ? existing : new Mesh();
                mesh.Clear();
                mesh.name = name;
                mesh.indexFormat = positions.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                mesh.SetVertices(positions);
                mesh.SetNormals(normals);
                mesh.SetTangents(tangents);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(indices, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
