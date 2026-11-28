using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BeyondTheWalls.EditorTools
{
    /// <summary>Converts the curated CC0 intake into reusable URP materials and real-scale prop prefabs.</summary>
    public static class AssetPreparation
    {
        public const string SourceRoot = "Assets/BTW/ThirdParty/PolyHaven";
        public const string PrefabRoot = "Assets/BTW/Prefabs/ThirdParty/PolyHaven";
        public const string ManifestPath = "Assets/BTW/Documentation/PolyHavenImportManifest.json";

        [Serializable] public class Intake { public string credit; public string licenseEvidence; public SourceAsset[] assets; }
        [Serializable] public class SourceAsset
        {
            public string id, category, geometry, source, license;
            public int textureLimit, catalogPolycount;
            public float[] sourceDimensionsMM;
            public MaterialGroup[] groups;
        }
        [Serializable] public class MaterialGroup
        {
            public string name, baseColor, normal, metalSmooth, occlusion, emission;
            public bool glass, alphaClip, doubleSided;
        }
        [Serializable] public class PreparationReport { public string credit; public PreparedPrefab[] prefabs; }
        [Serializable] public class PreparedPrefab
        {
            public string id, path;
            public Vector3 sizeMeters;
            public int rendererCount;
            public long triangles;
        }
        [Serializable] public class GeometryAudit { public GeometryPart[] parts; }
        [Serializable] public class GeometryPart
        {
            public string source, objectName, rendererType, meshName;
            public int vertices, subMeshes;
            public long[] indices;
            public bool hasUV0;
            public Bounds localBounds;
            public string[] materials;
        }

        // Read-only source/prefab evidence for import failures; does not instantiate or change a scene.
        public static string AuditImportedGeometry()
        {
            Intake intake = JsonUtility.FromJson<Intake>(File.ReadAllText(ManifestPath));
            List<GeometryPart> parts = new List<GeometryPart>();
            foreach (SourceAsset asset in intake.assets)
            {
                if (String.IsNullOrEmpty(asset.geometry)) continue;
                foreach (string path in new[] { asset.geometry, PrefabPath(asset.id) })
                {
                    GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (model == null) continue;
                    foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
                    {
                        MeshFilter filter = renderer.GetComponent<MeshFilter>();
                        SkinnedMeshRenderer skin = renderer as SkinnedMeshRenderer;
                        Mesh mesh = filter != null ? filter.sharedMesh : (skin != null ? skin.sharedMesh : null);
                        List<string> maps = new List<string>();
                        foreach (Material material in renderer.sharedMaterials)
                            maps.Add(material == null ? "null" : material.name + " @ " + AssetDatabase.GetAssetPath(material));
                        long[] indices = new long[mesh == null ? 0 : mesh.subMeshCount];
                        for (int i = 0; i < indices.Length; i++) indices[i] = (long)mesh.GetIndexCount(i);
                        parts.Add(new GeometryPart { source = path, objectName = renderer.name,
                            rendererType = renderer.GetType().Name, meshName = mesh == null ? "null" : mesh.name,
                            vertices = mesh == null ? 0 : mesh.vertexCount, subMeshes = indices.Length, indices = indices,
                            hasUV0 = mesh != null && mesh.HasVertexAttribute(VertexAttribute.TexCoord0),
                            localBounds = mesh == null ? new Bounds() : mesh.bounds, materials = maps.ToArray() });
                    }
                }
            }
            return JsonUtility.ToJson(new GeometryAudit { parts = parts.ToArray() }, true);
        }

        public static string PrefabPath(string id) { return PrefabRoot + "/" + id + ".prefab"; }
        public static string MaterialPath(string id, string group = null)
        { return SourceRoot + "/" + id + "/Materials/" + (group ?? id) + ".mat"; }

        [MenuItem("BTW/Prepare Poly Haven Assets")]
        public static void Prepare()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            if (!File.Exists(ManifestPath)) throw new FileNotFoundException("Curated source manifest is missing.", ManifestPath);
            Intake intake = JsonUtility.FromJson<Intake>(File.ReadAllText(ManifestPath));
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) throw new InvalidOperationException("URP Lit must be available before preparing the source assets.");
            EnsureFolder(PrefabRoot);
            List<PreparedPrefab> reports = new List<PreparedPrefab>();
            foreach (SourceAsset asset in intake.assets)
            {
                EnsureFolder(SourceRoot + "/" + asset.id + "/Materials");
                Dictionary<string, Material> materials = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
                foreach (MaterialGroup group in asset.groups)
                {
                    ConfigureTexture(group.baseColor, true, false, asset.textureLimit);
                    ConfigureTexture(group.normal, false, true, asset.textureLimit);
                    ConfigureTexture(group.metalSmooth, false, false, asset.textureLimit);
                    ConfigureTexture(group.occlusion, false, false, asset.textureLimit);
                    ConfigureTexture(group.emission, true, false, asset.textureLimit);
                    string path = MaterialPath(asset.id, group.name);
                    Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (material == null)
                    {
                        material = new Material(lit) { name = group.name };
                        AssetDatabase.CreateAsset(material, path);
                    }
                    material.shader = lit;
                    ConfigureMaterial(material, group);
                    materials[group.name] = material;
                    EditorUtility.SetDirty(material);
                }
                if (String.IsNullOrEmpty(asset.geometry)) continue;
                ModelImporter importer = AssetImporter.GetAtPath(asset.geometry) as ModelImporter;
                if (importer == null) throw new InvalidOperationException("Model importer unavailable: " + asset.geometry);
                // FBX source declares its units; Unity applies them. Never compound the file conversion with a guessed scale.
                importer.globalScale = 1f;
                importer.useFileScale = true;
                importer.importAnimation = false;
                importer.importBlendShapes = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.importVisibility = false;
                importer.isReadable = false;
                importer.meshCompression = ModelImporterMeshCompression.Low;
                // Preserve scan UV0. Small multi-part scans can fail Unity's lightmap unwrap and lose imported parts.
                // Props use realtime/probe lighting, so no generated UV1 is required here.
                importer.generateSecondaryUV = false;
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
                foreach (var pair in materials)
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Key), pair.Value);
                importer.SaveAndReimport();
                GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(asset.geometry);
                if (model == null) throw new InvalidOperationException("Imported model missing: " + asset.geometry);
                reports.Add(CreateCenteredPrefab(asset.id, model, materials, null, asset.category != "Foliage"));
                if (asset.id == "wooden_barrels_01")
                {
                    // The source is a display collection. Export isolated barrels and loose pieces as separate reusable props.
                    foreach (Transform node in model.GetComponentsInChildren<Transform>(true))
                    {
                        if (node.GetComponent<MeshFilter>() == null) continue;
                        if (!node.name.StartsWith("wooden_barrels_01_", StringComparison.OrdinalIgnoreCase)) continue;
                        reports.Add(CreateCenteredPrefab(node.name, model, materials, node.name));
                    }
                }
            }
            AssetDatabase.SaveAssets();
            PreparationReport report = new PreparationReport { credit = "Powered by Poly Haven", prefabs = reports.ToArray() };
            File.WriteAllText("Assets/BTW/Documentation/PolyHavenPreparationReport.json", JsonUtility.ToJson(report, true));
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log("Prepared Poly Haven assets: " + reports.Count + " bottom-centered prefabs, source units preserved.");
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = path.Substring(0, path.LastIndexOf('/'));
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(path.LastIndexOf('/') + 1));
        }

        private static void ConfigureTexture(string path, bool srgb, bool normal, int limit)
        {
            if (String.IsNullOrEmpty(path)) return;
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new InvalidOperationException("Texture is not imported: " + path);
            TextureImporterType targetType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            bool changed = importer.textureType != targetType || importer.sRGBTexture != srgb ||
                importer.maxTextureSize != limit || importer.isReadable || !importer.mipmapEnabled ||
                importer.textureCompression != TextureImporterCompression.Compressed || importer.filterMode != FilterMode.Trilinear;
            importer.textureType = targetType;
            importer.sRGBTexture = srgb;
            importer.maxTextureSize = limit;
            importer.isReadable = false;
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.textureCompression = TextureImporterCompression.Compressed;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            if (changed) importer.SaveAndReimport();
        }

        private static void ConfigureMaterial(Material material, MaterialGroup group)
        {
            material.enableInstancing = true;
            material.SetFloat("_WorkflowMode", 1f);
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", group.glass ? 0.9f : 1f);
            material.SetFloat("_Surface", group.glass ? 1f : 0f);
            material.SetFloat("_AlphaClip", group.alphaClip ? 1f : 0f);
            material.SetFloat("_Cutoff", 0.42f);
            material.SetFloat("_Cull", group.doubleSided ? (float)CullMode.Off : (float)CullMode.Back);
            material.doubleSidedGI = group.doubleSided;
            material.SetFloat("_AlphaToMask", group.alphaClip ? 1f : 0f);
            material.SetFloat("_SmoothnessTextureChannel", 0f);
            SetMap(material, "_BaseMap", group.baseColor, null);
            SetMap(material, "_BumpMap", group.normal, "_NORMALMAP");
            SetMap(material, "_MetallicGlossMap", group.metalSmooth, "_METALLICSPECGLOSSMAP");
            SetMap(material, "_OcclusionMap", group.occlusion, "_OCCLUSIONMAP");
            material.SetFloat("_BumpScale", 1f);
            material.SetFloat("_OcclusionStrength", 0.8f);
            if (group.alphaClip) material.EnableKeyword("_ALPHATEST_ON"); else material.DisableKeyword("_ALPHATEST_ON");
            if (group.glass)
            {
                material.SetColor("_BaseColor", new Color(0.72f, 0.78f, 0.83f, 0.26f));
                material.SetFloat("_Blend", 0f);
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.SetOverrideTag("RenderType", "Transparent");
                material.renderQueue = (int)RenderQueue.Transparent;
            }
            else
            {
                material.SetFloat("_SrcBlend", (float)BlendMode.One);
                material.SetFloat("_DstBlend", (float)BlendMode.Zero);
                material.SetFloat("_ZWrite", 1f);
                material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.SetOverrideTag("RenderType", group.alphaClip ? "TransparentCutout" : "Opaque");
                material.renderQueue = group.alphaClip ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry;
            }
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            material.DisableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", Color.black);
        }

        private static void SetMap(Material material, string property, string path, string keyword)
        {
            Texture2D texture = String.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            material.SetTexture(property, texture);
            if (String.IsNullOrEmpty(keyword)) return;
            if (texture != null) material.EnableKeyword(keyword); else material.DisableKeyword(keyword);
        }

        private static PreparedPrefab CreateCenteredPrefab(string id, GameObject model, Dictionary<string, Material> materials, string onlyNode, bool solid = true)
        {
            GameObject wrapper = new GameObject(id);
            GameObject instance = null;
            try
            {
                instance = PrefabUtility.InstantiatePrefab(model) as GameObject;
                if (instance == null) throw new InvalidOperationException("Could not instantiate source model: " + id);
                instance.transform.SetParent(wrapper.transform, false);
                // Several source FBXs carry hidden display-state flags on assembled hardware/body parts.
                // The curated files contain one complete prop, so activate every part before computing its bounds.
                foreach (Transform part in instance.GetComponentsInChildren<Transform>(true)) part.gameObject.SetActive(true);
                foreach (Renderer part in instance.GetComponentsInChildren<Renderer>(true)) part.enabled = true;
                PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                BakeStaticSkins(instance, model);
                if (!String.IsNullOrEmpty(onlyNode))
                {
                    foreach (MeshRenderer renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
                        if (renderer.gameObject.name != onlyNode) renderer.gameObject.SetActive(false);
                }
                Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(false);
                if (renderers.Length == 0) throw new InvalidOperationException("No visible renderer: " + id);
                Bounds bounds = renderers[0].bounds;
                long triangles = 0;
                foreach (Renderer renderer in renderers)
                {
                    bounds.Encapsulate(renderer.bounds);
                    Material[] slots = renderer.sharedMaterials;
                    for (int i = 0; i < slots.Length; i++)
                    {
                        Material remap;
                        if (slots[i] != null && materials.TryGetValue(slots[i].name, out remap)) slots[i] = remap;
                        else
                        {
                            remap = ResolveMaterial(renderer.gameObject.name, materials);
                            if (remap != null) slots[i] = remap;
                            else Debug.LogWarning("Unresolved source material slot: " + id + "/" + renderer.name + "[" + i + "]");
                        }
                    }
                    renderer.sharedMaterials = slots;
                    MeshFilter filter = renderer.GetComponent<MeshFilter>();
                    if (filter != null && filter.sharedMesh != null)
                    {
                        for (int s = 0; s < filter.sharedMesh.subMeshCount; s++)
                            triangles += (long)filter.sharedMesh.GetIndexCount(s) / 3;
                    }
                }
                instance.transform.localPosition += new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z);
                if (solid)
                {
                    BoxCollider collider = wrapper.AddComponent<BoxCollider>();
                    collider.center = new Vector3(0f, bounds.size.y * 0.5f, 0f);
                    collider.size = bounds.size;
                }
                string path = PrefabPath(id);
                PrefabUtility.SaveAsPrefabAsset(wrapper, path);
                return new PreparedPrefab { id = id, path = path, sizeMeters = bounds.size, rendererCount = renderers.Length, triangles = triangles };
            }
            finally { UnityEngine.Object.DestroyImmediate(wrapper); }
        }

        private static Material ResolveMaterial(string meshName, Dictionary<string, Material> materials)
        {
            Material exact;
            if (materials.TryGetValue(meshName, out exact)) return exact;
            if (materials.Count == 1) { foreach (Material only in materials.Values) return only; }
            // The lantern brass body has the asset name while its source material appends _brass.
            // Unity's invisible FBX parts can initially carry a default material, so recover by mesh slot identity.
            Material match = null;
            foreach (var pair in materials)
            {
                if (!pair.Key.StartsWith(meshName + "_", StringComparison.OrdinalIgnoreCase)) continue;
                bool glass = pair.Key.EndsWith("_glass", StringComparison.OrdinalIgnoreCase);
                if (glass != meshName.EndsWith("_glass", StringComparison.OrdinalIgnoreCase)) continue;
                if (match != null) return null;
                match = pair.Value;
            }
            return match;
        }

        private static void BakeStaticSkins(GameObject instance, GameObject source)
        {
            SkinnedMeshRenderer[] skins = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (skins.Length == 0) return;
            string folder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(source)).Replace('\\', '/') + "/Meshes";
            EnsureFolder(folder);
            foreach (SkinnedMeshRenderer skin in skins)
            {
                // Static dressing needs the source's current bind pose, without runtime skinning or frame-dependent bounds.
                Mesh baked = new Mesh { name = skin.gameObject.name + "_Static" };
                skin.BakeMesh(baked, false);
                if (baked.vertexCount == 0) throw new InvalidOperationException("Static skin bake returned no geometry: " + skin.name);
                baked.RecalculateBounds();
                string path = folder + "/" + baked.name + ".asset";
                Mesh saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (saved == null)
                {
                    saved = baked;
                    AssetDatabase.CreateAsset(saved, path);
                }
                else
                {
                    EditorUtility.CopySerialized(baked, saved);
                    EditorUtility.SetDirty(saved);
                    UnityEngine.Object.DestroyImmediate(baked);
                }
                GameObject part = skin.gameObject;
                Material[] slots = skin.sharedMaterials;
                ShadowCastingMode shadows = skin.shadowCastingMode;
                bool receiveShadows = skin.receiveShadows;
                UnityEngine.Object.DestroyImmediate(skin);
                MeshFilter filter = part.GetComponent<MeshFilter>();
                if (filter == null) filter = part.AddComponent<MeshFilter>();
                filter.sharedMesh = saved;
                MeshRenderer renderer = part.GetComponent<MeshRenderer>();
                if (renderer == null) renderer = part.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = slots;
                renderer.shadowCastingMode = shadows;
                renderer.receiveShadows = receiveShadows;
            }
        }
    }
}
