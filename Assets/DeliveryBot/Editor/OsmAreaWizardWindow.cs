using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DeliveryBot.CityImport;
using DeliveryBot.MapExport;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryBot.Editor
{
    /// <summary>
    /// Tools > City > New Map from GeoJSON: GeoJSON (geojson.io) → area folder → Overpass fetch → snapshot → city import →
    /// chunked occupancy map export, in one button. The run is a state machine driven from <c>EditorApplication.update</c>
    /// (the fetch is polled, everything else runs on the main thread). A failed step stops the run and names the step; earlier
    /// output stays. Scene, spawn/goal locations and the core map PR stay manual (printed checklist).
    /// </summary>
    public sealed class OsmAreaWizardWindow : EditorWindow
    {
        private const string QueryTemplatePath = "Assets/City/Osm/augsburg/query.overpassql";
        private const string AreaRoot = "Assets/City/Osm";
        private const string LastDirPref = "DeliveryBot.OsmWizard.LastDir";

        [SerializeField] private string m_GeoJsonPath = "";
        [SerializeField] private string m_Name = "";
        [SerializeField] private bool m_Overwrite;
        [SerializeField] private string m_ExportDir = "";
        [SerializeField] private Vector2 m_Scroll;

        private string m_PreviewKey;
        private GeoJsonArea m_Area;
        private string m_ReadError;
        private int m_ChunkCount;
        private int m_IncludedCount;
        private double m_PolygonArea;

        // ------------------------------------------------------------------ run state (static: the run outlives the window)

        private enum Step { Idle, Fetching, Cancelling }

        private static Step s_Step = Step.Idle;
        private static Options s_Options;
        private static CancellationTokenSource s_Cancel;
        private static Task<string> s_Fetch;
        private static DateTime s_FetchStart;
        private static string s_CurrentStep = "";
        private static string s_Status = "idle";
        private static string s_Summary = "";
        private static bool s_Failed;

        private sealed class Options
        {
            public string Name, AreaFolder, ExportDir, Description;
            public GeoJsonArea Area;
            public int IncludedChunks, BboxChunks;
            public bool Cli;
        }

        [MenuItem("Tools/City/New Map from GeoJSON")]
        public static void Open()
        {
            var window = GetWindow<OsmAreaWizardWindow>("New Map from GeoJSON");
            window.minSize = new Vector2(480, 420);
        }

        // ------------------------------------------------------------------ automation

        /// <summary>
        /// Starts the whole run without the GUI and returns at once (the fetch is polled from the update loop); read
        /// <see cref="CliStatus"/> until it starts with "done" or "failed". <paramref name="exportDir"/> may be empty (Build/maps/name).
        /// With a modified scene the run fails instead of asking to save. Warnings (side over 1.5 km) are logged, not asked.
        /// </summary>
        public static void RunFromCli(string geoJsonPath, string name, bool overwrite, string exportDir)
        {
            if (s_Step != Step.Idle) { Debug.LogError("[OsmAreaWizard] A run is already active."); return; }
            s_Failed = false;
            s_Summary = "";
            s_CurrentStep = "";
            try
            {
                if (!File.Exists(geoJsonPath)) throw new FileNotFoundException("GeoJSON file not found: " + geoJsonPath);
                GeoJsonArea area = GeoJsonArea.Parse(File.ReadAllText(geoJsonPath));
                StartRun(area, name, overwrite, exportDir, true);
            }
            catch (Exception e)
            {
                Fail(s_CurrentStep, e.Message);
            }
        }

        /// <summary>"idle", "running: &lt;step&gt;", "done: &lt;summary&gt;" or "failed: &lt;step&gt;: &lt;message&gt;".</summary>
        public static string CliStatus()
        {
            return s_Status;
        }

        // ------------------------------------------------------------------ GUI

        private void OnEnable()
        {
            EditorApplication.update += OnEditorUpdate;
        }

        private string m_LastStatus;

        private void OnEditorUpdate()
        {
            if (s_Step != Step.Idle || m_LastStatus != s_Status)
            {
                m_LastStatus = s_Status;
                Repaint();
            }
        }

        private void OnDisable()
        {
            EditorApplication.update -= OnEditorUpdate;
        }

        private void OnGUI()
        {
            m_Scroll = EditorGUILayout.BeginScrollView(m_Scroll);
            EditorGUILayout.HelpBox("Pick a GeoJSON from geojson.io. One button writes the area folder, fetches OSM, imports the city and exports the occupancy map.", MessageType.Info);

            using (new EditorGUILayout.HorizontalScope())
            {
                string before = m_GeoJsonPath;
                m_GeoJsonPath = EditorGUILayout.TextField("GeoJSON file", m_GeoJsonPath);
                if (GUILayout.Button("Browse", GUILayout.Width(70)))
                {
                    string dir = EditorPrefs.GetString(LastDirPref, "");
                    string picked = EditorUtility.OpenFilePanel("GeoJSON from geojson.io", dir, "geojson,json");
                    if (!string.IsNullOrEmpty(picked))
                    {
                        m_GeoJsonPath = picked;
                        EditorPrefs.SetString(LastDirPref, Path.GetDirectoryName(picked));
                        m_Name = SuggestName(picked);
                        GUI.FocusControl(null);
                    }
                }
                if (before != m_GeoJsonPath && string.IsNullOrEmpty(m_Name) && File.Exists(m_GeoJsonPath)) m_Name = SuggestName(m_GeoJsonPath);
            }
            m_Name = EditorGUILayout.TextField("Map name", m_Name);
            m_Overwrite = EditorGUILayout.Toggle(new GUIContent("Overwrite existing", "Replace an existing area folder and import."), m_Overwrite);
            m_ExportDir = EditorGUILayout.TextField(new GUIContent("Export folder", "Empty = Build/maps/<name>"), m_ExportDir);
            EditorGUILayout.LabelField("", ExportDirFor(m_Name, m_ExportDir), EditorStyles.miniLabel);

            RefreshPreview();
            DrawPreview();

            bool busy = s_Step != Step.Idle;
            bool blocked = EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling;
            string nameError = AreaFolderWriter.ValidateName(m_Name);
            if (blocked) EditorGUILayout.HelpBox("Not available in Play mode or while compiling.", MessageType.Warning);
            if (nameError != null && !string.IsNullOrEmpty(m_GeoJsonPath)) EditorGUILayout.HelpBox(nameError, MessageType.Error);

            using (new EditorGUI.DisabledScope(busy || blocked || nameError != null || m_Area == null || !m_Area.IsValid || MaskIsEmpty()))
            {
                if (GUILayout.Button("Create map", GUILayout.Height(30))) OnCreateClicked();
            }
            if (busy) EditorGUILayout.LabelField("Running: " + s_CurrentStep);

            if (!string.IsNullOrEmpty(s_Summary))
            {
                EditorGUILayout.Space();
                EditorGUILayout.HelpBox(s_Status.StartsWith("failed") ? s_Status : "Done", s_Failed ? MessageType.Error : MessageType.Info);
                EditorGUILayout.SelectableLabel(s_Summary, EditorStyles.textArea, GUILayout.MinHeight(220));
                string exportDir = s_Options != null ? s_Options.ExportDir : null;
                if (!s_Failed && exportDir != null && GUILayout.Button("Reveal export folder")) EditorUtility.RevealInFinder(exportDir);
            }
            EditorGUILayout.EndScrollView();
        }

        private void DrawPreview()
        {
            if (!string.IsNullOrEmpty(m_ReadError)) EditorGUILayout.HelpBox(m_ReadError, MessageType.Error);
            if (m_Area == null) return;
            foreach (string e in m_Area.Errors) EditorGUILayout.HelpBox(e, MessageType.Error);
            foreach (string w in m_Area.Warnings) EditorGUILayout.HelpBox(w, MessageType.Warning);
            if (!m_Area.IsValid) return;
            EditorGUILayout.LabelField("Bounding box (S, W, N, E)", string.Format(CultureInfo.InvariantCulture,
                "{0:0.#####}, {1:0.#####}, {2:0.#####}, {3:0.#####}", m_Area.South, m_Area.West, m_Area.North, m_Area.East));
            EditorGUILayout.LabelField("Size", string.Format(CultureInfo.InvariantCulture, "{0:0} x {1:0} m", m_Area.WidthMetres, m_Area.HeightMetres));
            if (m_Area.HasPolygon)
            {
                if (m_ChunkCount > 0) EditorGUILayout.LabelField("Chunks (50 m)", ChunkLine(m_IncludedCount, m_ChunkCount, m_PolygonArea));
                else EditorGUILayout.LabelField("Chunks (50 m)", "?");
                if (MaskIsEmpty()) EditorGUILayout.HelpBox(EmptyMaskMessage, MessageType.Error);
            }
            else
            {
                EditorGUILayout.LabelField("Chunks (50 m)", m_ChunkCount > 0 ? m_ChunkCount.ToString(CultureInfo.InvariantCulture) : "?");
            }
        }

        private const string EmptyMaskMessage = "The polygon includes no 50 m chunk, so there is nothing to map. Draw a larger polygon.";

        private bool MaskIsEmpty()
        {
            return m_Area != null && m_Area.IsValid && m_Area.HasPolygon && m_ChunkCount > 0 && m_IncludedCount == 0;
        }

        /// <summary>"828 of 1440 in the bbox (2.07 km², 93 % of the polygon)", invariant culture.</summary>
        internal static string ChunkLine(int included, int bboxCount, double polygonAreaSquareMetres)
        {
            double covered = included * ChunkGrid.ChunkSize * ChunkGrid.ChunkSize;
            string share = polygonAreaSquareMetres > 0
                ? string.Format(CultureInfo.InvariantCulture, ", {0:0} % of the polygon", 100.0 * covered / polygonAreaSquareMetres)
                : "";
            return string.Format(CultureInfo.InvariantCulture, "{0} of {1} in the bbox ({2:0.00} km\u00B2{3})",
                included, bboxCount, covered / 1e6, share);
        }

        private void RefreshPreview()
        {
            if (string.IsNullOrEmpty(m_GeoJsonPath)) { m_Area = null; m_ReadError = null; m_PreviewKey = null; return; }
            string key = m_GeoJsonPath;
            try
            {
                if (File.Exists(m_GeoJsonPath)) key += "|" + File.GetLastWriteTimeUtc(m_GeoJsonPath).Ticks;
            }
            catch (IOException) { }
            if (key == m_PreviewKey) return;
            m_PreviewKey = key;
            m_Area = null;
            m_ReadError = null;
            m_ChunkCount = 0;
            m_IncludedCount = 0;
            m_PolygonArea = 0;
            if (!File.Exists(m_GeoJsonPath)) { m_ReadError = "File not found."; return; }
            try
            {
                m_Area = GeoJsonArea.Parse(File.ReadAllText(m_GeoJsonPath));
                if (m_Area.IsValid)
                {
                    AreaDefinition def = AreaDefinition.Parse(AreaFolderWriter.BuildAreaJson("preview", "", m_Area));
                    ChunkGrid grid = ChunkGrid.FromArea(def, def.CreateProjection());
                    m_ChunkCount = grid.Count;
                    m_IncludedCount = grid.IncludedCount;
                    m_PolygonArea = grid.Mask != null ? grid.Mask.PolygonArea : 0;
                }
            }
            catch (Exception e)
            {
                m_ReadError = e.Message;
            }
        }

        private void OnCreateClicked()
        {
            if (MaskIsEmpty()) return;
            if (m_Area.Warnings.Count > 0 && m_Area.WidthMetres + m_Area.HeightMetres > 0 &&
                Math.Max(m_Area.WidthMetres, m_Area.HeightMetres) > GeoJsonArea.LongSideWarningMetres)
            {
                if (!EditorUtility.DisplayDialog("Large area", string.Join("\n", m_Area.Warnings) + "\n\nContinue anyway?", "Continue", "Cancel")) return;
            }
            try
            {
                s_Failed = false;
                s_Summary = "";
                s_CurrentStep = "";
                StartRun(m_Area, m_Name, m_Overwrite, m_ExportDir, false);
            }
            catch (Exception e)
            {
                Fail(s_CurrentStep, e.Message);
            }
        }

        // ------------------------------------------------------------------ run

        private static void StartRun(GeoJsonArea area, string name, bool overwrite, string exportDir, bool cli)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                throw new InvalidOperationException("Not available in Play mode or while compiling.");
            if (area == null || !area.IsValid) throw new InvalidOperationException("The GeoJSON is not valid: " + (area == null ? "" : string.Join(" ", area.Errors)));
            string nameError = AreaFolderWriter.ValidateName(name);
            if (nameError != null) throw new InvalidOperationException(nameError);
            int bboxChunks = 0, includedChunks = 0;
            if (area.HasPolygon)
            {
                AreaDefinition def = AreaDefinition.Parse(AreaFolderWriter.BuildAreaJson(name, "", area));
                ChunkGrid grid = ChunkGrid.FromArea(def, def.CreateProjection());
                bboxChunks = grid.Count;
                includedChunks = grid.IncludedCount;
                if (includedChunks == 0) throw new InvalidOperationException(EmptyMaskMessage);
            }
            string areaFolder = AreaRoot + "/" + name;
            if (AreaFolderWriter.AreaExists(areaFolder) && !overwrite)
                throw new InvalidOperationException(areaFolder + " already exists. Enable Overwrite to replace it.");
            if (cli && HasDirtyScene())
                throw new InvalidOperationException("A scene has unsaved changes; save or discard them first (CLI mode does not ask).");
            foreach (string w in area.Warnings) Debug.LogWarning("[OsmAreaWizard] " + w);

            var options = new Options
            {
                Name = name,
                AreaFolder = areaFolder,
                ExportDir = Path.GetFullPath(ExportDirFor(name, exportDir)),
                Description = AreaFolderWriter.DefaultDescription(area),
                Area = area,
                IncludedChunks = includedChunks,
                BboxChunks = bboxChunks,
                Cli = cli,
            };
            s_Options = options;

            SetStep("Write area folder");
            AreaFolderWriter.Write(areaFolder, name, options.Description, area, File.ReadAllText(QueryTemplatePath));
            AssetDatabase.Refresh();

            string template = File.ReadAllText(Path.Combine(areaFolder, AreaFolderWriter.QueryFileName));
            if (!template.Contains("{{bbox}}"))
                throw new InvalidOperationException("The query template " + QueryTemplatePath + " has no {{bbox}} placeholder.");
            string query = template.Replace("{{bbox}}", string.Join(",", Num(area.South), Num(area.West), Num(area.North), Num(area.East)));
            SetStep("Fetch from Overpass");
            s_Cancel = new CancellationTokenSource();
            s_FetchStart = DateTime.UtcNow;
            s_Fetch = OverpassClient.FetchAsync(query, s_Cancel.Token);
            s_Step = Step.Fetching;
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            try
            {
                if (s_Step == Step.Idle) return;
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    s_Cancel?.Cancel();
                    EndRun();
                    Fail(s_CurrentStep, "Play mode started, run aborted.");
                    return;
                }
                if (!s_Fetch.IsCompleted)
                {
                    double seconds = (DateTime.UtcNow - s_FetchStart).TotalSeconds;
                    float t = (float)Math.Min(1.0, seconds / OverpassClient.TotalSeconds);
                    string info = $"Fetching OSM data ({seconds:0} s): {OverpassClient.Progress}";
                    if (EditorUtility.DisplayCancelableProgressBar("New Map from GeoJSON", info, t) && s_Step == Step.Fetching)
                    {
                        s_Step = Step.Cancelling;
                        s_Cancel.Cancel();
                    }
                    return;
                }

                Options options = s_Options;
                Task<string> fetch = s_Fetch;
                EndRun();
                if (fetch.IsCanceled || (fetch.IsFaulted && fetch.Exception.GetBaseException() is OperationCanceledException))
                {
                    Abort("Fetch from Overpass", "cancelled, no new snapshot written (an older one may remain). The area folder " + options.AreaFolder + " stays.");
                    return;
                }
                if (fetch.IsFaulted) { Fail("Fetch from Overpass", fetch.Exception.GetBaseException().Message); return; }
                Finish(options, fetch.Result);
            }
            catch (Exception e)
            {
                EndRun();
                Fail(s_CurrentStep, e.Message);
                Debug.LogException(e);
            }
        }

        private static void EndRun()
        {
            EditorApplication.update -= Tick;
            EditorUtility.ClearProgressBar();
            s_Step = Step.Idle;
            s_Cancel?.Dispose();
            s_Cancel = null;
            s_Fetch = null;
        }

        private static void Finish(Options o, string overpassJson)
        {
            SetStep("Write snapshot");
            OsmSnapshotWriter.Result snapshot = OsmSnapshotWriter.Build(overpassJson);
            // UTF-8 without BOM; WriteAllText does no newline translation.
            File.WriteAllText(Path.Combine(o.AreaFolder, "snapshot.osm.json"), snapshot.Text, new UTF8Encoding(false));
            AssetDatabase.Refresh();

            SetStep("Import city");
            EditorPrefs.SetString(OsmCityImporter.AreaFolderPrefKey, o.AreaFolder);
            string cityFolder = OsmCityImporter.Import(o.AreaFolder);
            if (cityFolder == null) { Fail("Import city", "the importer failed, see the console."); return; }
            string prefabPath = cityFolder + "/" + Path.GetFileName(cityFolder) + "City.prefab";

            SetStep("Export occupancy map");
            if (!o.Cli && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                Abort("Export occupancy map", "cancelled at the save prompt. The import in " + cityFolder + " stays.");
                return;
            }
            if (o.Cli && HasDirtyScene()) { Fail("Export occupancy map", "a scene has unsaved changes."); return; }

            ChunkedExportResult export = ExportWithTempScene(o, prefabPath);
            if (export == null) { Abort("Export occupancy map", "cancelled. The import stays."); return; }

            string summary = BuildSummary(o, snapshot, cityFolder, export);
            s_Failed = false;
            s_Summary = summary;
            s_Status = "done: " + summary.Replace('\n', ' ');
            Debug.Log("[OsmAreaWizard] " + summary);
        }

        private static ChunkedExportResult ExportWithTempScene(Options o, string prefabPath)
        {
            SceneSetup[] setup = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (prefab == null) throw new FileNotFoundException("City prefab not found: " + prefabPath);
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

                var settings = new RasterSettings();
                string comment = ChunkedMapExport.BuildComment(settings, new[] { prefabPath + " (temporary empty scene)" },
                    "Tools > City > New Map from GeoJSON");
                return ChunkedMapExport.ExportArea(settings, o.AreaFolder, o.ExportDir, true, comment,
                    (t, text) => EditorUtility.DisplayCancelableProgressBar("Export occupancy map", text, t));
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                RestoreScenes(setup);
            }
        }

        private static void RestoreScenes(SceneSetup[] setup)
        {
            try
            {
                bool anyPath = false;
                if (setup != null)
                    foreach (SceneSetup entry in setup)
                        if (!string.IsNullOrEmpty(entry.path)) anyPath = true;
                if (!anyPath)
                {
                    EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
                    return;
                }
                EditorSceneManager.RestoreSceneManagerSetup(setup);
            }
            catch (Exception e)
            {
                Debug.LogError("[OsmAreaWizard] Could not restore the previous scenes: " + e);
            }
        }

        private static string BuildSummary(Options o, OsmSnapshotWriter.Result snapshot, string cityFolder, ChunkedExportResult export)
        {
            string city = Path.GetFileName(cityFolder);
            var sb = new StringBuilder();
            sb.Append("Map ").Append(o.Name).Append(" created\n");
            sb.Append("OSM elements: ").Append(snapshot.ElementCount).Append(", OSM base ").Append(snapshot.OsmBase).Append('\n');
            sb.Append("Area folder: ").Append(o.AreaFolder).Append('\n');
            sb.Append("Imported city: ").Append(cityFolder).Append('\n');
            if (o.Area != null && o.Area.HasPolygon)
                sb.Append("Area mask: ").Append(o.IncludedChunks).Append(" of ").Append(o.BboxChunks).Append(" bbox chunks included\n");
            sb.Append("Chunks written: ").Append(export.WrittenChunks.Count).Append('/').Append(export.TotalChunks).Append('\n');
            sb.Append("Export: ").Append(o.ExportDir).Append('\n');
            sb.Append("\nStill manual:\n");
            sb.Append("1. Scene: put ").Append(city).Append("City.prefab in a scene at the origin; set the SimMapLoader map name to \"").Append(o.Name).Append("\".\n");
            sb.Append("2. Spawn and goal locations for the new map.\n");
            sb.Append("3. Assets/City/LICENSES.md: list the new OSM extract (ODbL) and attribute the map.\n");
            sb.Append("4. Copy ").Append(o.ExportDir).Append(" to maps/").Append(o.Name).Append("/ in the delivery_bot_core repo.\n");
            sb.Append("5. Core PR with the map, then bump the submodule pin here.");
            return sb.ToString();
        }

        // ------------------------------------------------------------------ helpers

        private static void SetStep(string step)
        {
            s_CurrentStep = step;
            s_Status = "running: " + step;
        }

        private static void Fail(string step, string message)
        {
            if (string.IsNullOrEmpty(step)) step = "Start";
            EditorUtility.ClearProgressBar();
            s_Failed = true;
            s_Status = "failed: " + step + ": " + message;
            s_Summary = "Failed at step \"" + step + "\": " + message + "\nEarlier output stays on disk.";
            Debug.LogError("[OsmAreaWizard] " + s_Summary);
        }

        private static void Abort(string step, string message)
        {
            Fail(step, message);
        }

        private static bool HasDirtyScene()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) return true;
            return false;
        }

        private static string ExportDirFor(string name, string custom)
        {
            return string.IsNullOrWhiteSpace(custom) ? "Build/maps/" + name : custom.Trim();
        }

        private static string Num(double v)
        {
            return v.ToString("R", CultureInfo.InvariantCulture);
        }

        private static string SuggestName(string path)
        {
            string stem = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            var sb = new StringBuilder();
            foreach (char c in stem) sb.Append(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' ? c : '_');
            string name = sb.ToString().Trim('_');
            if (name.Length == 0 || !(name[0] >= 'a' && name[0] <= 'z')) name = "map_" + name;
            return name.TrimEnd('_');
        }
    }
}
