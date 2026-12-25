using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using DeliveryBot.Drive;
using Unity.Robotics.UrdfImporter;
using Unity.Robotics.UrdfImporter.Control;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryBot.Editor
{
    /// <summary>
    /// Tools > Delivery Bot > Setup
    ///  1. Project settings (tags, Robot layer, physics timestep).
    ///  2. Drive test scene with a walled test ground (the main scene is CitySim.unity, which this window doesn't touch).
    ///  3. URDF import (Y-axis) + robot configuration (drive, keyboard control, sensor mounts), saved as a prefab.
    /// </summary>
    public class DeliveryBotSetupWindow : EditorWindow
    {
        public const string Root = "Assets/DeliveryBot";
        public const string TestScenePath = Root + "/Scenes/DriveTest.unity";
        public const string RobotPrefabPath = Root + "/Prefabs/DeliveryBot.prefab";
        public const string DefaultUrdfPath = "Assets/URDF/delivery_bot/urdf/delivery_bot.urdf";
        public const string RobotLayer = "Robot";
        // Moving objects (cyclists, pedestrians, …). The occupancy map export ignores this layer.
        public const string DynamicLayer = "Dynamic";
        public const string ObstacleTag = "Obstacle";
        public const string WallTag = "Wall";
        public const string TestGroundName = "TestGround";
        const float TestGroundSize = 20f;

        // Wheel links whose importer mesh hulls become spheres (see ConfigureWheelColliders).
        static readonly string[] WheelLinks = { "front_left_wheel", "front_right_wheel", "rear_left_wheel", "rear_right_wheel" };

        // Sensor frames from the URDF that get a mount object (sensors can't sit on the ArticulationBody links).
        static readonly (string link, string mount)[] SensorMounts =
        {
            ("lidar_link", "LidarSensor"),
            ("radar_left_link", "RadarSensor"),
            ("radar_right_link", "RadarSensor"),
            ("stereo_left_camera", "CameraSensor"),
            ("stereo_right_camera", "CameraSensor"),
            ("mono_left_camera", "CameraSensor"),
            ("mono_right_camera", "CameraSensor"),
        };

        // base_link inertial from delivery_bot.urdf (FLU). UrdfInertial stores no mass, so the payload is always added
        // to these constants, never to what is on the robot; that keeps Configure idempotent.
        const float BaseMass = 15.497f;
        static readonly Vector3 BaseCenterOfMass = new Vector3(0.2364f, 0.0095f, 0.2697f);
        static readonly Vector3 BaseInertiaDiagonal = new Vector3(0.63925f, 0.82522f, 0.93912f);
        const float MaxPayloadKg = 10f;
        // Camera rates: the raw images go through the single-threaded TCP endpoint; 10 Hz saturated it and caused watchdog stops.
        const float StereoCameraRateHz = 5f;
        const float SideCameraRateHz = 2f;

        [SerializeField] string m_UrdfPath = DefaultUrdfPath;
        [SerializeField] float m_PayloadKg;

        [MenuItem("Tools/Delivery Bot/Setup", priority = 0)]
        static void Open() => GetWindow<DeliveryBotSetupWindow>("Delivery Bot Setup");

        void OnGUI()
        {
            EditorGUILayout.LabelField("1. Project", EditorStyles.boldLabel);
            if (GUILayout.Button("Apply tags, layer and physics settings"))
                ApplyProjectSettings();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("2. Scene", EditorStyles.boldLabel);
            if (GUILayout.Button("Create / open drive test scene"))
                OpenOrCreateTestScene();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("3. Robot", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                m_UrdfPath = EditorGUILayout.TextField("URDF", m_UrdfPath);
                if (GUILayout.Button("…", GUILayout.Width(24)))
                {
                    string picked = EditorUtility.OpenFilePanel("URDF file", "Assets", "urdf");
                    if (!string.IsNullOrEmpty(picked))
                        m_UrdfPath = ToAssetPath(picked);
                }
            }
            m_PayloadKg = Mathf.Clamp(EditorGUILayout.FloatField(new GUIContent("Payload (kg)", "Uniform box in the cargo bay, 0 to 10 kg"), m_PayloadKg), 0f, MaxPayloadKg);
            if (GUILayout.Button("Import URDF and configure robot"))
                ImportAndConfigure();
            if (GUILayout.Button("Configure selected robot (already imported)"))
            {
                var selected = Selection.activeGameObject;
                if (selected == null || selected.GetComponentInParent<UrdfRobot>() == null)
                    EditorUtility.DisplayDialog("Delivery Bot", "Select the imported robot (the object with UrdfRobot).", "OK");
                else
                    ConfigureRobot(selected.GetComponentInParent<UrdfRobot>().gameObject);
            }
        }

        // ---------------------------------------------------------------- project settings

        public static void ApplyProjectSettings()
        {
            EnsureTag(ObstacleTag);
            EnsureTag(WallTag);
            int layer = EnsureLayer(RobotLayer);
            if (layer >= 0)
                Physics.IgnoreLayerCollision(layer, layer, true);
            EnsureLayer(DynamicLayer);

            // The physics rate is deliberately not set here: ProjectSettings/TimeManager.asset is the only place for it.
            Time.maximumDeltaTime = 0.1f;
            Physics.defaultSolverIterations = 12;
            Physics.defaultSolverVelocityIterations = 4;
            AssetDatabase.SaveAssets();
            Debug.Log("[DeliveryBot] Project settings applied (tags, Robot/Dynamic layers, solver iterations).");
        }

        static void EnsureTag(string tag)
        {
            if (UnityEditorInternal.InternalEditorUtility.tags.Contains(tag)) return;
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var tags = tagManager.FindProperty("tags");
            tags.InsertArrayElementAtIndex(tags.arraySize);
            tags.GetArrayElementAtIndex(tags.arraySize - 1).stringValue = tag;
            tagManager.ApplyModifiedPropertiesWithoutUndo();
        }

        static int EnsureLayer(string layerName)
        {
            int existing = LayerMask.NameToLayer(layerName);
            if (existing >= 0) return existing;
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tagManager.FindProperty("layers");
            for (int i = 8; i < layers.arraySize; i++)
            {
                var element = layers.GetArrayElementAtIndex(i);
                if (string.IsNullOrEmpty(element.stringValue))
                {
                    element.stringValue = layerName;
                    tagManager.ApplyModifiedPropertiesWithoutUndo();
                    return i;
                }
            }
            Debug.LogError("[DeliveryBot] No free user layer for '" + layerName + "'.");
            return -1;
        }

        // ---------------------------------------------------------------- scene

        public static void OpenOrCreateTestScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            if (File.Exists(TestScenePath))
            {
                EditorSceneManager.OpenScene(TestScenePath);
                return;
            }

            ApplyProjectSettings();
            EnsureFolder(Root + "/Scenes");
            EnsureFolder(Root + "/Materials");

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var cam = Camera.main;
            if (cam != null)
            {
                cam.transform.position = new Vector3(0f, 18f, -16f);
                cam.transform.rotation = Quaternion.Euler(50f, 0f, 0f);
            }

            CreateTestGround(Vector3.zero);
            // Not added to Build Settings: CitySim.unity is the only build scene.
            EditorSceneManager.SaveScene(scene, TestScenePath);
            Debug.Log($"[DeliveryBot] Drive test scene created at {TestScenePath}.");
        }

        /// <summary>Flat floor with walls for drive tests. Replaced by the city scene later.</summary>
        static GameObject CreateTestGround(Vector3 position)
        {
            var groundGo = new GameObject(TestGroundName);
            groundGo.transform.position = position;

            var groundMat = GetMaterial("Ground", new Color(0.55f, 0.55f, 0.52f));
            var wallMat = GetMaterial("Wall", new Color(0.35f, 0.4f, 0.5f));

            const float size = TestGroundSize;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.SetParent(groundGo.transform, false);
            floor.transform.localPosition = new Vector3(0f, -0.05f, 0f);
            floor.transform.localScale = new Vector3(size + 1f, 0.1f, size + 1f);
            floor.GetComponent<Renderer>().sharedMaterial = groundMat;
            floor.GetComponent<Collider>().sharedMaterial = GetPhysicsMaterial();

            const float wallHeight = 1f, wallThickness = 0.2f;
            for (int i = 0; i < 4; i++)
            {
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.name = $"Wall_{i}";
                wall.tag = WallTag;
                wall.transform.SetParent(groundGo.transform, false);
                bool alongX = i < 2;
                float offset = (size + wallThickness) * 0.5f * (i % 2 == 0 ? 1f : -1f);
                wall.transform.localPosition = alongX ? new Vector3(0f, wallHeight * 0.5f, offset) : new Vector3(offset, wallHeight * 0.5f, 0f);
                wall.transform.localScale = alongX
                    ? new Vector3(size + 2f * wallThickness, wallHeight, wallThickness)
                    : new Vector3(wallThickness, wallHeight, size);
                wall.GetComponent<Renderer>().sharedMaterial = wallMat;
            }

            Undo.RegisterCreatedObjectUndo(groundGo, "Create Test Ground");
            return groundGo;
        }

        static Material GetMaterial(string name, Color color)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(shader);
            mat.SetColor("_BaseColor", color);
            mat.color = color;
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static PhysicsMaterial GetPhysicsMaterial()
        {
            string path = $"{Root}/Materials/Floor.physicMaterial";
            var mat = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (mat != null) return mat;
            mat = new PhysicsMaterial("Floor")
            {
                staticFriction = 0.8f,
                dynamicFriction = 0.75f,
                bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Average,
            };
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        /// <summary>
        /// Wheel rubber (static 1.0, dynamic 1.0, Multiply). PhysX picks the highest-priority combine mode of the two
        /// materials (Multiply wins over Average), so on the Floor (0.8 / 0.75) the effective friction is
        /// 1.0 * 0.8 = 0.8 static and 1.0 * 0.75 = 0.75 dynamic, as before with the old default wheel material.
        /// </summary>
        static PhysicsMaterial GetRubberMaterial()
        {
            string path = $"{Root}/Materials/Rubber.physicMaterial";
            var mat = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (mat != null) return mat;
            mat = new PhysicsMaterial("Rubber")
            {
                staticFriction = 1.0f,
                dynamicFriction = 1.0f,
                bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Multiply,
            };
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        // ---------------------------------------------------------------- URDF import

        void ImportAndConfigure()
        {
            if (!File.Exists(m_UrdfPath))
            {
                EditorUtility.DisplayDialog("Delivery Bot",
                    $"URDF not found at\n{m_UrdfPath}\n\nCopy the whole delivery_bot folder to Assets/URDF/ (or pick the file with …).", "OK");
                return;
            }
            if (SceneManager.GetActiveScene().path != TestScenePath)
                OpenOrCreateTestScene();

            var robot = ImportUrdf(m_UrdfPath);
            if (robot != null)
                ConfigureRobot(robot);
        }

        public static GameObject ImportUrdf(string urdfPath)
        {
            string importPath = PrepareUrdfForImport(urdfPath);

            var settings = new ImportSettings
            {
                chosenAxis = ImportSettings.axisType.yAxis,
                convexMethod = ImportSettings.convexDecomposer.unity,
            };

            Selection.activeObject = null; // the importer parents the robot to the selection
            GameObject robot = null;
            var routine = UrdfRobotExtensions.Create(importPath, settings, false, false);
            while (routine.MoveNext())
                robot = routine.Current ?? robot;

            if (robot == null)
                Debug.LogError($"[DeliveryBot] URDF import failed: {importPath}");
            else
                Debug.Log($"[DeliveryBot] Imported {robot.name} from {importPath}");
            return robot;
        }

        /// <summary>
        /// The importer resolves "package://pkg/..." relative to the folder that contains the .urdf file.
        /// With the ROS layout pkg/urdf/robot.urdf that points to pkg/urdf/pkg/..., so we write a copy of the
        /// URDF next to the package folder, where both package:// and relative paths resolve.
        /// </summary>
        static string PrepareUrdfForImport(string urdfPath)
        {
            string text = File.ReadAllText(urdfPath);
            var match = Regex.Match(text, "filename\\s*=\\s*\"package://([^/\"]+)/");
            if (!match.Success)
                return urdfPath;

            string package = match.Groups[1].Value;
            string dir = Path.GetDirectoryName(urdfPath)?.Replace('\\', '/');
            string packageDir = dir;
            while (!string.IsNullOrEmpty(packageDir) && Path.GetFileName(packageDir) != package)
                packageDir = Path.GetDirectoryName(packageDir)?.Replace('\\', '/');

            if (string.IsNullOrEmpty(packageDir))
            {
                Debug.LogWarning($"[DeliveryBot] URDF references package '{package}' but no parent folder has that name; importing as is.");
                return urdfPath;
            }

            string root = Path.GetDirectoryName(packageDir)?.Replace('\\', '/');
            if (root == dir)
                return urdfPath;

            string copy = $"{root}/{Path.GetFileNameWithoutExtension(urdfPath)}.import.urdf";
            File.WriteAllText(copy, text);
            AssetDatabase.ImportAsset(copy);
            Debug.Log($"[DeliveryBot] Wrote {copy} so package://{package}/ resolves to {packageDir}/.");
            return copy;
        }

        // ---------------------------------------------------------------- robot configuration

        public void ConfigureRobot(GameObject robot)
        {
            ApplyProjectSettings();
            Undo.RegisterFullObjectHierarchyUndo(robot, "Configure Delivery Bot");

            // The importer's keyboard joint controller fights our drives.
            foreach (var controller in robot.GetComponentsInChildren<Controller>(true))
                Object.DestroyImmediate(controller);

            int layer = LayerMask.NameToLayer(RobotLayer);
            foreach (var t in robot.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = layer;

            // Frame-only links (sensors, optical frames) have no <inertial>; Unity would give each 1 kg.
            foreach (var body in robot.GetComponentsInChildren<ArticulationBody>(true))
            {
                if (body.GetComponent<UrdfInertial>() != null) continue;
                body.mass = 0.01f;
                body.automaticInertiaTensor = false;
                body.inertiaTensor = Vector3.one * 1e-5f;
            }

            ConfigureWheelColliders(robot);
            ApplyPayload(robot, Mathf.Clamp(m_PayloadKg, 0f, MaxPayloadKg));

            GetOrAdd<DeliveryBotDrive>(robot);
            GetOrAdd<DeliveryBotKeyboardDrive>(robot);
            // /imu at base_link: on the root next to the drive, which raises PoseReset on teleports.
            GetOrAdd<ImuPublisher>(robot);

            foreach (var (linkName, mountName) in SensorMounts)
            {
                var link = FindLink(robot, linkName);
                if (link != null)
                    Mount(link, mountName);
            }
            // Add their cameras to the stereo and mono (side) CameraSensor mounts at runtime.
            GetOrAdd<StereoCameraPublisher>(robot).rateHz = StereoCameraRateHz;
            GetOrAdd<SideCameraPublisher>(robot).rateHz = SideCameraRateHz;

            // Put the robot onto the test ground of the open scene.
            var ground = GameObject.Find(TestGroundName);
            if (ground != null && robot.transform.parent == null)
            {
                robot.transform.SetParent(ground.transform, false);
                robot.transform.localPosition = new Vector3(0f, 0.02f, 0f);
                robot.transform.localRotation = Quaternion.identity;
            }

            EnsureFolder(Root + "/Prefabs");
            // Re-running: if the robot is nested inside another prefab instance, unpack that first, because Unity
            // can't save a nested part of a prefab instance as its own prefab.
            var outermost = PrefabUtility.GetOutermostPrefabInstanceRoot(robot);
            if (outermost != null && outermost != robot)
                PrefabUtility.UnpackPrefabInstance(outermost, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            PrefabUtility.SaveAsPrefabAssetAndConnect(robot, RobotPrefabPath, InteractionMode.AutomatedAction);

            EditorSceneManager.MarkSceneDirty(robot.scene);
            EditorSceneManager.SaveScene(robot.scene);
            Selection.activeGameObject = robot;
            float totalMass = robot.GetComponentsInChildren<ArticulationBody>(true).Sum(b => b.mass);
            Debug.Log($"[DeliveryBot] Total robot mass: {totalMass:F3} kg (payload {m_PayloadKg:F2} kg).");
            Debug.Log($"[DeliveryBot] Robot configured: wheelbase/track/radius are measured at Play. Prefab: {RobotPrefabPath}");
        }

        /// <summary>
        /// Replaces each wheel's convex mesh hull with a sphere of the wheel radius. PhysX simplifies the hull to a
        /// polygon, and the wheels ride up on its facets as speed rises: at 1 m/s the encoders under-read by 2.4 %,
        /// at 1.5 m/s by up to 4 %. A sphere rolls exactly round (within 0.1 % at 0.3–1.5 m/s,
        /// .forge/sessions/81-wheel-underread/research.md). The mesh collider is removed rather than disabled,
        /// because DeliveryBotDrive measures the wheel radius from the collider bounds. Idempotent.
        /// </summary>
        static void ConfigureWheelColliders(GameObject robot)
        {
            var rubber = GetRubberMaterial();
            foreach (var linkName in WheelLinks)
            {
                var link = FindLink(robot, linkName);
                if (link == null) continue;
                // Wheels that are already spheres (re-run) still get the rubber material.
                foreach (var existing in link.GetComponentsInChildren<SphereCollider>(true))
                    existing.sharedMaterial = rubber;
                foreach (var mesh in link.GetComponentsInChildren<MeshCollider>(true))
                {
                    if (mesh.sharedMesh == null) continue;
                    var go = mesh.gameObject;
                    if (!go.TryGetComponent(out SphereCollider sphere)) sphere = go.AddComponent<SphereCollider>();
                    Bounds bounds = mesh.sharedMesh.bounds;
                    sphere.radius = WheelContact.SphereRadius(bounds.extents, go.transform.lossyScale, out float worldRadius);
                    sphere.center = bounds.center;
                    sphere.sharedMaterial = rubber;
                    Object.DestroyImmediate(mesh);
                    Debug.Log($"[DeliveryBot] {linkName}: wheel contact is a sphere, r = {worldRadius:F4} m.");
                }
            }
        }

        /// <summary>
        /// Gives base_link the URDF mass properties plus a uniform box payload in the cargo bay. The combined values
        /// (FLU, about the combined centre of mass) go through the importer's own <c>UrdfInertial.Create</c> on a
        /// throwaway object, so the FLU to RUF conversion, the eigen-decomposition (which handles the products of
        /// inertia) and the axis rotation are exactly the importer's. The result is copied to the ArticulationBody and
        /// to the UrdfInertial fields, because UrdfInertial.Start re-applies those at Play. At 0 kg it is the importer's
        /// own result. Idempotent: the inputs are the URDF constants, not the current robot values.
        /// </summary>
        static void ApplyPayload(GameObject robot, float payloadKg)
        {
            var link = FindLink(robot, "base_link");
            if (link == null) return;
            var body = link.GetComponent<ArticulationBody>();
            var inertial = link.GetComponent<UrdfInertial>();
            if (body == null || inertial == null)
            {
                Debug.LogWarning("[DeliveryBot] base_link has no ArticulationBody/UrdfInertial; payload skipped.");
                return;
            }

            var r = PayloadMass.Combine(BaseMass, BaseCenterOfMass, BaseInertiaDiagonal, payloadKg,
                PayloadMass.CargoCenter, PayloadMass.CargoSize);
            var urdf = new Link.Inertial(r.Mass,
                new Origin(new double[] { r.CenterOfMass.x, r.CenterOfMass.y, r.CenterOfMass.z }, new double[] { 0, 0, 0 }),
                new Link.Inertial.Inertia(r.Diagonal.x, r.Products.x, r.Products.y, r.Diagonal.y, r.Products.z, r.Diagonal.z));

            var temp = new GameObject("PayloadInertialTemp") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                UrdfInertial.Create(temp, urdf);
                var tempBody = temp.GetComponent<ArticulationBody>();
                var tempInertial = temp.GetComponent<UrdfInertial>();

                body.mass = tempBody.mass;
                body.centerOfMass = tempBody.centerOfMass;
                body.inertiaTensor = tempBody.inertiaTensor;
                body.inertiaTensorRotation = tempBody.inertiaTensorRotation;

                inertial.useUrdfData = true;
                inertial.centerOfMass = tempInertial.centerOfMass;
                inertial.inertiaTensor = tempInertial.inertiaTensor;
                inertial.inertiaTensorRotation = tempInertial.inertiaTensorRotation;
                inertial.inertialAxisRotation = tempInertial.inertialAxisRotation;
            }
            finally
            {
                Object.DestroyImmediate(temp);
            }
            EditorUtility.SetDirty(inertial);
            Debug.Log($"[DeliveryBot] base_link: {r.Mass:F3} kg incl. {payloadKg:F2} kg payload.");
        }

        static GameObject Mount(Transform link, string name)
        {
            var existing = link.Find(name);
            if (existing != null) return existing.gameObject;
            var mount = new GameObject(name) { layer = link.gameObject.layer };
            mount.transform.SetParent(link, false);
            mount.AddComponent<SensorPoseRandomizer>();
            return mount;
        }

        static Transform FindLink(GameObject robot, string linkName)
        {
            var link = robot.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == linkName);
            if (link == null)
                Debug.LogWarning($"[DeliveryBot] Link '{linkName}' not found; sensor skipped.");
            return link;
        }

        static T GetOrAdd<T>(GameObject go) where T : Component
        {
            return go.TryGetComponent(out T component) ? component : go.AddComponent<T>();
        }

        // ---------------------------------------------------------------- utilities

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static string ToAssetPath(string absolute)
        {
            string project = Path.GetFullPath(Application.dataPath + "/..").Replace('\\', '/') + "/";
            absolute = absolute.Replace('\\', '/');
            return absolute.StartsWith(project) ? absolute.Substring(project.Length) : absolute;
        }
    }
}
