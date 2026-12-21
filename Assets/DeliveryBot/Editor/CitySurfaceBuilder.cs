using System.Collections.Generic;
using System.IO;
using DeliveryBot.CitySurfaces;
using UnityEditor;
using UnityEngine;

namespace DeliveryBot.Editor
{
    /// <summary>
    /// Tools > City > Build Surfaces: generates the asphalt and concrete slab textures, materials and physics materials under
    /// Assets/City/Surfaces and assigns them by object name in Assets/City/City.prefab. Assets are loaded and updated in
    /// place (stable GUIDs), so a second run changes nothing. Colliders' shapes and layers are never touched.
    /// </summary>
    public static class CitySurfaceBuilder
    {
        public const string SurfaceFolder = "Assets/City/Surfaces";
        public const string CityPrefabPath = "Assets/City/City.prefab";
        const int k_Seed = 1;
        const float k_SlabSmoothness = 0.15f;
        const float k_AsphaltSmoothness = 0.1f;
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

            var slabs = SurfacePatterns.GenerateConcreteSlabs(SurfacePatterns.SlabDefaultSize, k_Seed);
            var asphalt = SurfacePatterns.GenerateAsphalt(SurfacePatterns.AsphaltDefaultSize, k_Seed);
            var slabAlbedo = WriteTexture("ConcreteSlabs_Albedo.png", slabs.Size, slabs.Albedo, false);
            var slabNormal = WriteTexture("ConcreteSlabs_Normal.png", slabs.Size, slabs.NormalMap, true);
            var asphaltAlbedo = WriteTexture("Asphalt_Albedo.png", asphalt.Size, asphalt.Albedo, false);
            var asphaltNormal = WriteTexture("Asphalt_Normal.png", asphalt.Size, asphalt.NormalMap, true);

            var slabMat = BuildMaterial("ConcreteSlabs.mat", slabAlbedo, slabNormal,
                SurfaceTiling.TilingFor(SurfaceTiling.BlockTopSize, SurfaceTiling.ConcreteSlabTileWorldSize), k_SlabSmoothness);
            var asphaltMat = BuildMaterial("Asphalt.mat", asphaltAlbedo, asphaltNormal,
                SurfaceTiling.TilingFor(SurfaceTiling.StreetPlaneSize, SurfaceTiling.AsphaltTileWorldSize), k_AsphaltSmoothness);
            var paintMat = BuildPaintMaterial("CrosswalkPaint.mat");
            var slabPhys = BuildPhysicsMaterial("ConcreteSlabs.physicMaterial", 0.7f, 0.65f);
            var asphaltPhys = BuildPhysicsMaterial("Asphalt.physicMaterial", 0.75f, 0.7f);

            BuildCatalogAssets();

            AssetDatabase.SaveAssets();
            bool complete = AssignToCity(slabMat, asphaltMat, paintMat, slabPhys, asphaltPhys);
            AssetDatabase.SaveAssets();
            if (complete)
            {
                DeleteObsoleteAssets();
                Debug.Log("City surfaces built in " + SurfaceFolder + " and assigned in " + CityPrefabPath);
            }
            else
            {
                Debug.LogWarning("City surfaces built in " + SurfaceFolder + ", but some objects in " + CityPrefabPath +
                                 " were missing or incomplete; see the errors above. The obsolete PavingBricks and " +
                                 "Cobblestone assets were kept until a successful run.");
            }
        }

        /// <summary>
        /// The visual material of a catalog entry (<see cref="SurfaceCatalog"/>), for the importer: UVs in tile units
        /// (metres / TileWorldSize), tiling 1. Builds the catalog assets first when one is missing (idempotent, so it is safe
        /// to call at any time; run Tools > City > Build Surfaces once to have them committed).
        /// </summary>
        public static Material LoadMaterial(string catalogName)
        {
            var spec = SurfaceCatalog.Get(catalogName);
            string path = SurfaceFolder + "/" + spec.MaterialName + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                BuildCatalogAssets();
                AssetDatabase.SaveAssets();
                mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            }
            return mat;
        }

        /// <summary>The physics material of a catalog entry (null for Water, which has no collider). Builds missing assets like
        /// <see cref="LoadMaterial"/>.</summary>
        public static PhysicsMaterial LoadPhysicsMaterial(string catalogName)
        {
            var spec = SurfaceCatalog.Get(catalogName);
            if (!spec.HasPhysics) return null;
            string path = SurfaceFolder + "/" + spec.Name + ".physicMaterial";
            var mat = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (mat == null)
            {
                BuildCatalogAssets();
                AssetDatabase.SaveAssets();
                mat = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            }
            return mat;
        }

        /// <summary>Builds the textures, materials and physics materials of every catalog entry in place. The hand-built city's
        /// ConcreteSlabs.mat / Asphalt.mat / CrosswalkPaint.mat keep their own tiling (see BuildMaterial calls in Build).</summary>
        static void BuildCatalogAssets()
        {
            if (!AssetDatabase.IsValidFolder(SurfaceFolder))
                AssetDatabase.CreateFolder("Assets/City", "Surfaces");

            var textures = new Dictionary<SurfaceTextureKind, (Texture2D albedo, Texture2D normal)>();
            foreach (var spec in SurfaceCatalog.All)
            {
                if (spec.Texture != SurfaceTextureKind.None && !textures.ContainsKey(spec.Texture))
                    textures[spec.Texture] = BuildTextures(spec.Texture);
            }

            foreach (var spec in SurfaceCatalog.All)
            {
                if (spec.MaterialName != "CrosswalkPaint")
                {
                    string file = spec.MaterialName + ".mat";
                    if (spec.Texture == SurfaceTextureKind.None)
                    {
                        var mat = LoadOrCreateMaterial(file);
                        mat.SetColor("_BaseColor", spec.Color);
                        mat.SetFloat("_Smoothness", spec.Smoothness);
                        mat.SetFloat("_Metallic", 0f);
                        EditorUtility.SetDirty(mat);
                    }
                    else
                    {
                        var t = textures[spec.Texture];
                        BuildMaterial(file, t.albedo, t.normal, 1f, spec.Smoothness);
                    }
                }
                if (spec.HasPhysics)
                    BuildPhysicsMaterial(spec.Name + ".physicMaterial", spec.StaticFriction, spec.DynamicFriction);
            }
        }

        static (Texture2D, Texture2D) BuildTextures(SurfaceTextureKind kind)
        {
            SurfaceTexture tex;
            string prefix;
            switch (kind)
            {
                case SurfaceTextureKind.Slabs: tex = SurfacePatterns.GenerateConcreteSlabs(SurfacePatterns.SlabDefaultSize, k_Seed); prefix = "ConcreteSlabs"; break;
                case SurfaceTextureKind.Asphalt: tex = SurfacePatterns.GenerateAsphalt(SurfacePatterns.AsphaltDefaultSize, k_Seed); prefix = "Asphalt"; break;
                case SurfaceTextureKind.Sett: tex = SurfacePatterns.GenerateSett(SurfacePatterns.SettDefaultSize, k_Seed); prefix = "Sett"; break;
                case SurfaceTextureKind.Grass: tex = SurfacePatterns.GenerateGrass(SurfacePatterns.GrassDefaultSize, k_Seed); prefix = "Grass"; break;
                case SurfaceTextureKind.Ground: tex = SurfacePatterns.GenerateGround(SurfacePatterns.GroundDefaultSize, k_Seed); prefix = "Ground"; break;
                case SurfaceTextureKind.Water: tex = SurfacePatterns.GenerateWater(SurfacePatterns.WaterDefaultSize, k_Seed); prefix = "Water"; break;
                case SurfaceTextureKind.Facade: tex = SurfacePatterns.GenerateFacade(SurfacePatterns.FacadeDefaultSize, k_Seed); prefix = "Facade"; break;
                case SurfaceTextureKind.Roof: tex = SurfacePatterns.GenerateRoof(SurfacePatterns.RoofDefaultSize, k_Seed); prefix = "Roof"; break;
                case SurfaceTextureKind.TramBody: tex = SurfacePatterns.GenerateTramBody(SurfacePatterns.TramBodyDefaultSize, k_Seed); prefix = "TramBody"; break;
                case SurfaceTextureKind.TramRoof: tex = SurfacePatterns.GenerateTramRoof(SurfacePatterns.TramRoofDefaultSize, k_Seed); prefix = "TramRoof"; break;
                case SurfaceTextureKind.TramBed: tex = SurfacePatterns.GenerateTramBed(SurfacePatterns.TramBedDefaultSize, k_Seed); prefix = "TramBed"; break;
                case SurfaceTextureKind.Rail: tex = SurfacePatterns.GenerateRail(SurfacePatterns.RailDefaultSize, k_Seed); prefix = "Rail"; break;
                default: throw new System.ArgumentOutOfRangeException(nameof(kind), kind, "No generator for this texture kind");
            }
            return (WriteTexture(prefix + "_Albedo.png", tex.Size, tex.Albedo, false),
                    WriteTexture(prefix + "_Normal.png", tex.Size, tex.NormalMap, true));
        }

        static void DeleteObsoleteAssets()
        {
            string[] obsolete =
            {
                "PavingBricks_Albedo.png", "PavingBricks_Normal.png", "PavingBricks.mat", "PavingBricks.physicMaterial",
                "Cobblestone_Albedo.png", "Cobblestone_Normal.png", "Cobblestone.mat", "Cobblestone.physicMaterial"
            };
            foreach (var name in obsolete)
            {
                string path = SurfaceFolder + "/" + name;
                if (AssetDatabase.LoadMainAssetAtPath(path) != null && !AssetDatabase.DeleteAsset(path))
                    Debug.LogWarning("CitySurfaceBuilder: could not delete obsolete asset " + path);
            }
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

        static Material BuildMaterial(string fileName, Texture2D albedo, Texture2D normal, float tiling, float smoothness)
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
            mat.SetFloat("_Smoothness", smoothness);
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

        static bool AssignToCity(Material slabs, Material asphalt, Material paint, PhysicsMaterial slabPhys,
            PhysicsMaterial asphaltPhys)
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
                    ok &= SetRenderer(plane, asphalt);
                    ok &= SetCollider<MeshCollider>(plane, asphaltPhys);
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
                    ok &= SetRenderer(block, slabs);
                    ok &= SetCollider<BoxCollider>(block, slabPhys);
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
