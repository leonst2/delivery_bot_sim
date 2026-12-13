using System.IO;
using DeliveryBot.CitySurfaces;
using UnityEditor;
using UnityEngine;

namespace DeliveryBot.Editor
{
    /// <summary>
    /// Tools > City > Build Surfaces: generates the street and sidewalk textures, materials and physics materials under
    /// Assets/City/Surfaces and assigns them by object name in Assets/City/City.prefab. Assets are loaded and updated in
    /// place (stable GUIDs), so a second run changes nothing. Colliders' shapes and layers are never touched.
    /// </summary>
    public static class CitySurfaceBuilder
    {
        public const string SurfaceFolder = "Assets/City/Surfaces";
        public const string CityPrefabPath = "Assets/City/City.prefab";
        const int k_TextureSize = SurfacePatterns.DefaultSize;
        const int k_Seed = 1;
        const float k_Smoothness = 0.1f;
        const float k_PaintSmoothness = 0.2f;
        const string k_ShaderName = "Universal Render Pipeline/Lit";

        [MenuItem("Tools/City/Build Surfaces")]
        public static void Build()
        {
            if (Shader.Find(k_ShaderName) == null)
            {
                Debug.LogError("CitySurfaceBuilder: URP Lit shader not found ('" + k_ShaderName + "'); nothing was built.");
                return;
            }

            if (!AssetDatabase.IsValidFolder(SurfaceFolder))
                AssetDatabase.CreateFolder("Assets/City", "Surfaces");

            var paving = SurfacePatterns.GeneratePavingBricks(k_TextureSize, k_Seed);
            var cobble = SurfacePatterns.GenerateCobblestone(k_TextureSize, k_Seed);
            var pavingAlbedo = WriteTexture("PavingBricks_Albedo.png", paving.Size, paving.Albedo, false);
            var pavingNormal = WriteTexture("PavingBricks_Normal.png", paving.Size, paving.NormalMap, true);
            var cobbleAlbedo = WriteTexture("Cobblestone_Albedo.png", cobble.Size, cobble.Albedo, false);
            var cobbleNormal = WriteTexture("Cobblestone_Normal.png", cobble.Size, cobble.NormalMap, true);

            var pavingMat = BuildMaterial("PavingBricks.mat", pavingAlbedo, pavingNormal,
                SurfaceTiling.TilingFor(SurfaceTiling.BlockTopSize, SurfaceTiling.PavingTileWorldSize));
            var cobbleMat = BuildMaterial("Cobblestone.mat", cobbleAlbedo, cobbleNormal,
                SurfaceTiling.TilingFor(SurfaceTiling.StreetPlaneSize, SurfaceTiling.CobblestoneTileWorldSize));
            var paintMat = BuildPaintMaterial("CrosswalkPaint.mat");
            var pavingPhys = BuildPhysicsMaterial("PavingBricks.physicMaterial", 0.75f, 0.7f);
            var cobblePhys = BuildPhysicsMaterial("Cobblestone.physicMaterial", 0.65f, 0.6f);

            AssetDatabase.SaveAssets();
            bool complete = AssignToCity(pavingMat, cobbleMat, paintMat, pavingPhys, cobblePhys);
            AssetDatabase.SaveAssets();
            if (complete)
                Debug.Log("City surfaces built in " + SurfaceFolder + " and assigned in " + CityPrefabPath);
            else
                Debug.LogWarning("City surfaces built in " + SurfaceFolder + ", but some objects in " + CityPrefabPath +
                                 " were missing or incomplete; see the errors above.");
        }

        static Texture2D WriteTexture(string fileName, int size, Color32[] pixels, bool normalMap)
        {
            string path = SurfaceFolder + "/" + fileName;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            tex.SetPixels32(pixels);
            tex.Apply();
            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);

            bool changed = !File.Exists(path) || !FilesEqual(path, png);
            if (changed)
            {
                File.WriteAllBytes(path, png);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer == null)
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                importer = (TextureImporter)AssetImporter.GetAtPath(path);
            }

            bool dirty = false;
            var type = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (importer.textureType != type) { importer.textureType = type; dirty = true; }
            if (importer.sRGBTexture != !normalMap) { importer.sRGBTexture = !normalMap; dirty = true; }
            if (importer.wrapMode != TextureWrapMode.Repeat) { importer.wrapMode = TextureWrapMode.Repeat; dirty = true; }
            if (importer.filterMode != FilterMode.Trilinear) { importer.filterMode = FilterMode.Trilinear; dirty = true; }
            if (importer.anisoLevel != 8) { importer.anisoLevel = 8; dirty = true; }
            if (!importer.mipmapEnabled) { importer.mipmapEnabled = true; dirty = true; }
            if (importer.npotScale != TextureImporterNPOTScale.None) { importer.npotScale = TextureImporterNPOTScale.None; dirty = true; }
            if (dirty) importer.SaveAndReimport();

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static bool FilesEqual(string path, byte[] bytes)
        {
            var existing = File.ReadAllBytes(path);
            if (existing.Length != bytes.Length) return false;
            for (int i = 0; i < bytes.Length; i++)
                if (existing[i] != bytes[i]) return false;
            return true;
        }

        static Material LoadOrCreateMaterial(string fileName)
        {
            string path = SurfaceFolder + "/" + fileName;
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;

            var shader = Shader.Find(k_ShaderName);
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static Material BuildMaterial(string fileName, Texture2D albedo, Texture2D normal, float tiling)
        {
            var mat = LoadOrCreateMaterial(fileName);
            var scale = new Vector2(tiling, tiling);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BaseMap", albedo);
            mat.SetTextureScale("_BaseMap", scale);
            mat.SetTextureOffset("_BaseMap", Vector2.zero);
            mat.SetTexture("_BumpMap", normal);
            mat.SetTextureScale("_BumpMap", scale);
            mat.SetTextureOffset("_BumpMap", Vector2.zero);
            mat.SetFloat("_BumpScale", 1f);
            mat.SetFloat("_Smoothness", k_Smoothness);
            mat.SetFloat("_Metallic", 0f);
            mat.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material BuildPaintMaterial(string fileName)
        {
            var mat = LoadOrCreateMaterial(fileName);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", k_PaintSmoothness);
            mat.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static PhysicsMaterial BuildPhysicsMaterial(string fileName, float staticFriction, float dynamicFriction)
        {
            string path = SurfaceFolder + "/" + fileName;
            var mat = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (mat == null)
            {
                mat = new PhysicsMaterial(Path.GetFileNameWithoutExtension(fileName));
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.staticFriction = staticFriction;
            mat.dynamicFriction = dynamicFriction;
            mat.bounciness = 0f;
            mat.frictionCombine = PhysicsMaterialCombine.Average;
            mat.bounceCombine = PhysicsMaterialCombine.Average;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static bool AssignToCity(Material paving, Material cobble, Material paint, PhysicsMaterial pavingPhys,
            PhysicsMaterial cobblePhys)
        {
            bool ok = true;
            var root = PrefabUtility.LoadPrefabContents(CityPrefabPath);
            try
            {
                var all = root.GetComponentsInChildren<Transform>(true);
                var plane = FindByName(all, "Plane");
                if (plane == null)
                {
                    Debug.LogError("CitySurfaceBuilder: 'Plane' not found in " + CityPrefabPath);
                    ok = false;
                }
                else
                {
                    ok &= SetRenderer(plane, cobble);
                    ok &= SetCollider<MeshCollider>(plane, cobblePhys);
                }

                for (int i = 0; i < 4; i++)
                {
                    string name = "Block_" + i;
                    var block = FindByName(all, name);
                    if (block == null)
                    {
                        Debug.LogError("CitySurfaceBuilder: '" + name + "' not found in " + CityPrefabPath);
                        ok = false;
                        continue;
                    }
                    ok &= SetRenderer(block, paving);
                    ok &= SetCollider<BoxCollider>(block, pavingPhys);
                }

                int crosswalks = 0;
                foreach (var t in all)
                {
                    if (t.name != "Crosswalk" && !t.name.StartsWith("Crosswalk (")) continue;
                    ok &= SetRenderer(t, paint);
                    crosswalks++;
                }
                if (crosswalks != 4)
                {
                    Debug.LogError("CitySurfaceBuilder: expected 4 Crosswalk objects in " + CityPrefabPath + ", found " + crosswalks);
                    ok = false;
                }

                PrefabUtility.SaveAsPrefabAsset(root, CityPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            return ok;
        }

        static Transform FindByName(Transform[] all, string name)
        {
            foreach (var t in all)
                if (t.name == name) return t;
            return null;
        }

        static bool SetRenderer(Transform t, Material mat)
        {
            var r = t.GetComponent<Renderer>();
            if (r == null) { Debug.LogError("CitySurfaceBuilder: no Renderer on '" + t.name + "'"); return false; }
            r.sharedMaterial = mat;
            return true;
        }

        static bool SetCollider<T>(Transform t, PhysicsMaterial mat) where T : Collider
        {
            var c = t.GetComponent<T>();
            if (c == null) { Debug.LogError("CitySurfaceBuilder: no " + typeof(T).Name + " on '" + t.name + "'"); return false; }
            c.sharedMaterial = mat;
            return true;
        }
    }
}
