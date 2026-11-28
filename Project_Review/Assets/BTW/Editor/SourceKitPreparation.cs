using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BTW.EditorTools
{
    public static class SourceKitPreparation
    {
        public const string SourcePath = "Assets/BTW/Art/SourceKit";
        public const string PrefabPath = "Assets/BTW/Prefabs/SourceKit";
        public const string MaterialPath = "Assets/BTW/Art/Materials/SourceKit";

        [Serializable] public class Catalog { public Asset[] assets; public int count; }
        [Serializable] public class Asset
        {
            public string name;
            public string fbx;
            public float[] size_unity_m;
            public int vertices;
            public int triangles;
            public string[] materials;
            public LodAsset[] lods;
        }
        [Serializable] public class LodAsset { public int level; public float ratio; public string file; public int vertices; public int triangles; }
        [Serializable] public class MaterialManifest { public MaterialInfo[] materials; }
        [Serializable] public class MaterialInfo
        {
            public string name;
            public float[] color;
            public float roughness;
            public float metallic;
            public float alpha = 1;
            public float transmission;
            public float[] emission;
            public float emissionStrength;
            public TextureInfo[] textures;
        }
        [Serializable] public class TextureInfo { public string node; public string file; }
        [Serializable] public class PreparationReport
        {
            public int sourceAssets;
            public int preparedMaterials;
            public int prefabs;
            public int lodGroups;
            public string[] dimensionWarnings;
            public string sourceCatalog;
        }

        public static Dictionary<string, Material> PreparedMaterials { get; private set; } = new Dictionary<string, Material>();

        [MenuItem("Beyond The Walls/Prepare Blender Source Kit")]
        public static void Prepare()
        {
            Directory.CreateDirectory(SourcePath);
            Directory.CreateDirectory(PrefabPath);
            Directory.CreateDirectory(MaterialPath);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            string catalogFile = SourcePath + "/AssetCatalog.json";
            string manifestFile = SourcePath + "/UnityMaterialManifest.json";
            if (!File.Exists(catalogFile) || !File.Exists(manifestFile))
                throw new FileNotFoundException("Blender SourceKit AssetCatalog.json and UnityMaterialManifest.json are required.");

            Catalog catalog = JsonUtility.FromJson<Catalog>(File.ReadAllText(catalogFile).TrimStart('\uFEFF'));
            MaterialManifest manifest = JsonUtility.FromJson<MaterialManifest>(File.ReadAllText(manifestFile).TrimStart('\uFEFF'));
            var ownTextures = Directory.Exists(SourcePath + "/Textures")
                ? Directory.GetFiles(SourcePath + "/Textures").Where(IsTextureFile).Select(p => p.Replace('\\', '/')).ToArray()
                : Array.Empty<string>();
            foreach (string path in ownTextures) PrepareTexture(path);
            var texturePaths = AssetDatabase.FindAssets("t:Texture2D", new[] { SourcePath, "Assets/BTW/ThirdParty/PolyHaven" }).Select(AssetDatabase.GUIDToAssetPath).ToArray();
            PreparedMaterials.Clear();
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException("Universal Render Pipeline/Lit shader is unavailable.");
            foreach (MaterialInfo info in manifest.materials ?? Array.Empty<MaterialInfo>())
                PreparedMaterials[info.name] = PrepareMaterial(info, shader, texturePaths);

            var warnings = new List<string>();
            int prefabs = 0;
            int lodGroups = 0;
            foreach (Asset asset in catalog.assets ?? Array.Empty<Asset>())
            {
                string basePath = SourcePath + "/" + asset.name + ".fbx";
                PrepareModel(basePath);
                GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(basePath);
                if (model == null) { warnings.Add("Missing FBX: " + asset.name); continue; }
                GameObject root = new GameObject(asset.name);
                try
                {
                    GameObject lod0 = CreateModelChild(model, root.transform, "LOD0", asset);
                    var lodList = new List<LOD> { new LOD(asset.lods != null && asset.lods.Length > 0 ? 0.60f : 0.015f, lod0.GetComponentsInChildren<Renderer>()) };
                    if (asset.lods != null)
                    {
                        foreach (LodAsset lod in asset.lods.OrderBy(l => l.level))
                        {
                            string lodPath = SourcePath + "/" + asset.name + "_LOD" + lod.level + ".fbx";
                            PrepareModel(lodPath);
                            GameObject lodModel = AssetDatabase.LoadAssetAtPath<GameObject>(lodPath);
                            if (lodModel == null) continue;
                            GameObject child = CreateModelChild(lodModel, root.transform, "LOD" + lod.level, asset);
                            lodList.Add(new LOD(lod.level == 1 ? 0.22f : 0.025f, child.GetComponentsInChildren<Renderer>()));
                        }
                    }
                    if (lodList.Count > 1)
                    {
                        LODGroup group = root.AddComponent<LODGroup>();
                        group.fadeMode = LODFadeMode.None;
                        group.SetLODs(lodList.ToArray());
                        group.RecalculateBounds();
                        lodGroups++;
                    }
                    Bounds bounds = CombinedBounds(lod0.GetComponentsInChildren<Renderer>());
                    if (SuitableBoxCollision(asset.name))
                    {
                        BoxCollider collider = root.AddComponent<BoxCollider>();
                        collider.center = root.transform.InverseTransformPoint(bounds.center);
                        collider.size = bounds.size;
                    }
                    if (asset.size_unity_m != null && asset.size_unity_m.Length == 3)
                    {
                        Vector3 expected = new Vector3(asset.size_unity_m[0], asset.size_unity_m[1], asset.size_unity_m[2]);
                        if ((bounds.size - expected).magnitude > Mathf.Max(0.02f, expected.magnitude * 0.02f))
                            warnings.Add(asset.name + " expected " + expected.ToString("F3") + "m, imported " + bounds.size.ToString("F3") + "m");
                    }
                    PrefabUtility.SaveAsPrefabAsset(root, PrefabPath + "/" + asset.name + ".prefab");
                    prefabs++;
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            }
            AssetDatabase.SaveAssets();
            var report = new PreparationReport { sourceAssets = catalog.count, preparedMaterials = PreparedMaterials.Count, prefabs = prefabs, lodGroups = lodGroups, dimensionWarnings = warnings.ToArray(), sourceCatalog = catalogFile };
            Directory.CreateDirectory("Assets/BTW/Documentation");
            File.WriteAllText("Assets/BTW/Documentation/SourceKitPreparation.json", JsonUtility.ToJson(report, true));
            AssetDatabase.Refresh();
            Debug.Log("BTW SourceKit prepared: " + prefabs + " prefabs, " + lodGroups + " LOD groups, " + PreparedMaterials.Count + " shared materials; " + warnings.Count + " dimension warnings.");
            foreach (string warning in warnings) Debug.LogWarning(warning);
        }

        static void PrepareTexture(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return;
            string lower = Path.GetFileName(path).ToLowerInvariant();
            bool normal = lower.Contains("_nor_") || lower.Contains("_normal");
            bool linear = normal || lower.Contains("_rough") || lower.Contains("_disp") || lower.Contains("_alpha") || lower.Contains("_metal") || lower.Contains("_ao");
            TextureImporterType type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            bool dirty = importer.textureType != type || importer.sRGBTexture == linear || importer.maxTextureSize != 2048 || !importer.mipmapEnabled;
            importer.textureType = type;
            importer.sRGBTexture = !linear;
            importer.maxTextureSize = 2048;
            importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.Compressed;
            importer.isReadable = false;
            if (dirty) importer.SaveAndReimport();
        }

        static void PrepareModel(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) return;
            bool dirty = importer.importTangents != ModelImporterTangents.CalculateMikk || importer.importCameras || importer.importLights || importer.importAnimation || importer.addCollider;
            importer.globalScale = 1;
            importer.useFileScale = true;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importAnimation = false;
            importer.addCollider = false;
            importer.isReadable = false;
            importer.meshCompression = ModelImporterMeshCompression.Low;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            if (dirty) importer.SaveAndReimport();
        }

        static Material PrepareMaterial(MaterialInfo info, Shader shader, string[] textures)
        {
            string path = MaterialPath + "/" + Safe(info.name) + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) { material = new Material(shader); AssetDatabase.CreateAsset(material, path); }
            material.shader = shader;
            material.name = info.name;
            material.enableInstancing = true;
            Color color = ToColor(info.color, Color.gray);
            string diffuse = ResolveTexture(info, textures, "diff");
            string normal = ResolveTexture(info, textures, "nor");
            string alpha = ResolveTexture(info, textures, "alpha");
            bool cutoutLeaf = alpha != null && (info.name.Contains("leaves") || info.name.Contains("grass") || info.name.Contains("shrub") || info.name.Contains("weed"));
            if (cutoutLeaf && diffuse != null) diffuse = PackLeafAlpha(diffuse, alpha);
            // Scanned albedo already carries its color; recorded procedural tint is retained on source-only materials.
            bool scanned = info.name.StartsWith("V4_SCAN_", StringComparison.Ordinal);
            material.SetColor("_BaseColor", scanned && diffuse != null ? Color.white : color);
            material.SetFloat("_Smoothness", Mathf.Clamp01(1 - info.roughness));
            material.SetFloat("_Metallic", Mathf.Clamp01(info.metallic));
            material.SetTexture("_BaseMap", diffuse == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(diffuse));
            material.SetTexture("_BumpMap", normal == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(normal));
            if (normal != null) { material.EnableKeyword("_NORMALMAP"); material.SetFloat("_BumpScale", 0.65f); }
            else material.DisableKeyword("_NORMALMAP");
            Color emission = ToColor(info.emission, Color.black) * info.emissionStrength;
            material.SetColor("_EmissionColor", emission);
            if (info.emissionStrength > 0) { material.EnableKeyword("_EMISSION"); material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive; }
            else material.DisableKeyword("_EMISSION");
            bool leaf = info.name.Contains("Leaf_") || info.name.Contains("leaves") || info.name.Contains("grass") || info.name.Contains("shrub") || info.name.Contains("weed");
            material.SetFloat("_Cull", leaf ? (float)CullMode.Off : (float)CullMode.Back);
            material.SetFloat("_AlphaClip", cutoutLeaf ? 1 : 0);
            material.SetFloat("_Cutoff", 0.42f);
            if (cutoutLeaf) material.EnableKeyword("_ALPHATEST_ON");
            else material.DisableKeyword("_ALPHATEST_ON");
            if (!cutoutLeaf && (info.transmission > 0.3f || info.alpha < 0.98f || info.name.Contains("DrainWater")))
            {
                color.a = info.name.Contains("Glass") ? 0.28f : Mathf.Clamp(info.alpha, 0.32f, 0.85f);
                material.SetColor("_BaseColor", color);
                material.SetFloat("_Surface", 1);
                material.SetFloat("_Blend", 0);
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = (int)RenderQueue.Transparent;
            }
            else
            {
                material.SetFloat("_Surface", 0);
                material.SetFloat("_SrcBlend", (float)BlendMode.One);
                material.SetFloat("_DstBlend", (float)BlendMode.Zero);
                material.SetFloat("_ZWrite", 1);
                material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = cutoutLeaf ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry;
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        static string ResolveTexture(MaterialInfo info, string[] available, string role)
        {
            if (info.textures != null)
            {
                foreach (TextureInfo texture in info.textures)
                {
                    if (string.IsNullOrEmpty(texture.file)) continue;
                    string name = Path.GetFileName(texture.file).ToLowerInvariant();
                    if (MatchesRole(name, role))
                    {
                        string path = texture.file.StartsWith("Assets/", StringComparison.Ordinal) ? texture.file : SourcePath + "/" + texture.file;
                        if (File.Exists(path)) return path;
                        string shared = available.FirstOrDefault(p => Path.GetFileName(p).Equals(Path.GetFileName(texture.file), StringComparison.OrdinalIgnoreCase));
                        if (shared != null) return shared;
                    }
                }
            }
            string nameLower = info.name.ToLowerInvariant();
            string source = null;
            if (nameLower.Contains("plaster") || nameLower.Contains("concrete")) source = "rough_plaster_broken";
            else if (nameLower.Contains("cobble")) source = "cobblestone_floor_05";
            else if (nameLower.Contains("stone")) source = "old_stone_wall";
            else if (nameLower.Contains("oakbark") || nameLower.Contains("oak_bark")) source = "jolcham_oak_bark_01";
            else if (nameLower.Contains("wood") || nameLower.Contains("timber") || nameLower.Contains("endgrain")) source = "dark_wooden_planks";
            else if (nameLower.Contains("rust") || nameLower.Contains("steel") || nameLower.Contains("olivepaint") || nameLower.Contains("fastener")) source = "rusty_metal_03";
            else if (nameLower.Contains("canvas") || nameLower.Contains("cloth") || nameLower.Contains("rope")) source = "denim_fabric";
            else if (nameLower.Contains("claybrick") || nameLower.Contains("brick_wall")) source = "broken_brick_wall";
            else if (nameLower.Contains("roof_tiles")) source = "clay_roof_tiles";
            else if (nameLower.Contains("mud")) source = "muddy_tracks";
            else if (nameLower.Contains("groundmoss") || nameLower.Contains("forest_ground")) source = "forest_ground_04";
            return source == null ? null : available.FirstOrDefault(p => Path.GetFileName(p).StartsWith(source, StringComparison.OrdinalIgnoreCase) && MatchesRole(Path.GetFileName(p).ToLowerInvariant(), role));
        }

        static bool MatchesRole(string name, string role)
        {
            if (role == "diff") return name.Contains("_diff") || name.Contains("_albedo") || name.Contains("_basecolor");
            if (role == "alpha") return name.Contains("_alpha") || name.Contains("_opacity");
            return name.Contains("_nor_") || name.Contains("_normal");
        }
        static string PackLeafAlpha(string diffuse, string alpha)
        {
            string outputDir = MaterialPath + "/Textures";
            Directory.CreateDirectory(outputDir);
            string path = outputDir + "/" + Path.GetFileNameWithoutExtension(diffuse) + "_rgba.png";
            if (!File.Exists(path))
            {
                // Combine the scan's separately supplied opacity channel for URP's BaseMap alpha.
                Texture2D colorTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                Texture2D alphaTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                try
                {
                    ImageConversion.LoadImage(colorTexture, File.ReadAllBytes(diffuse));
                    ImageConversion.LoadImage(alphaTexture, File.ReadAllBytes(alpha));
                    Color[] pixels = colorTexture.GetPixels();
                    Color[] opacity = alphaTexture.width == colorTexture.width && alphaTexture.height == colorTexture.height ? alphaTexture.GetPixels() : null;
                    for (int y = 0; y < colorTexture.height; y++)
                        for (int x = 0; x < colorTexture.width; x++)
                        {
                            int i = y * colorTexture.width + x;
                            pixels[i].a = opacity != null ? opacity[i].r : alphaTexture.GetPixelBilinear((x + 0.5f) / colorTexture.width, (y + 0.5f) / colorTexture.height).r;
                        }
                    colorTexture.SetPixels(pixels);
                    colorTexture.Apply(false, false);
                    File.WriteAllBytes(path, colorTexture.EncodeToPNG());
                }
                finally { UnityEngine.Object.DestroyImmediate(colorTexture); UnityEngine.Object.DestroyImmediate(alphaTexture); }
            }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            PrepareTexture(path);
            return path;
        }
        static bool IsTextureFile(string path) { string extension = Path.GetExtension(path).ToLowerInvariant(); return extension == ".png" || extension == ".jpg" || extension == ".jpeg" || extension == ".tga" || extension == ".exr"; }
        static string Safe(string name) { return Regex.Replace(name, "[^A-Za-z0-9_.-]+", "_").Trim('_'); }
        static Color ToColor(float[] value, Color fallback) { return value != null && value.Length >= 3 ? new Color(value[0], value[1], value[2], value.Length > 3 ? value[3] : 1) : fallback; }
        static Bounds CombinedBounds(Renderer[] renderers)
        {
            if (renderers.Length == 0) return new Bounds(Vector3.zero, Vector3.zero);
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }
        static bool SuitableBoxCollision(string name)
        {
            if (!name.StartsWith("BTW_PROP_", StringComparison.Ordinal)) return false;
            return new[] { "Crate", "Sack", "Barrel", "Jerrycan", "WaterContainer", "MedicalShelf", "FirstAidBox", "FieldCot", "Chair", "Stool", "Cart", "Wheelbarrow", "Truck", "Workbench", "Generator", "ControlPanelA", "CableSpool", "Sandbags", "Barricade", "Hesco" }.Any(name.Contains);
        }
        static GameObject CreateModelChild(GameObject model, Transform parent, string name, Asset asset)
        {
            var child = (GameObject)PrefabUtility.InstantiatePrefab(model);
            child.name = name;
            child.transform.SetParent(parent, false);
            child.transform.localPosition = Vector3.zero;
            child.transform.localRotation = Quaternion.identity;
            child.transform.localScale = Vector3.one;
            foreach (Renderer renderer in child.GetComponentsInChildren<Renderer>())
            {
                Material[] imported = renderer.sharedMaterials;
                for (int i = 0; i < imported.Length; i++)
                {
                    string key = imported[i] == null ? "" : imported[i].name;
                    if (PreparedMaterials.TryGetValue(key, out Material replacement)) imported[i] = replacement;
                    else if (asset.materials != null && i < asset.materials.Length && PreparedMaterials.TryGetValue(asset.materials[i], out replacement)) imported[i] = replacement;
                }
                renderer.sharedMaterials = imported;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
            }
            return child;
        }
    }
}
