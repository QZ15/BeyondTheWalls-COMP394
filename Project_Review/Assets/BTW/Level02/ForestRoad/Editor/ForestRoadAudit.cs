using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using BTW;
using UnityEngine.Rendering;
using UnityEngine.AI;

internal static class ForestRoadAudit
{
    public static void Run()
    {
        var output = System.Environment.GetEnvironmentVariable("BTW_LEVEL2_OUTPUT");
        var scene = EditorSceneManager.OpenScene("Assets/BTW/Level01/OccupiedVillage/Scenes/BTW_Level1_Production_03.unity");
        using var report = new StreamWriter(Path.Combine(output, "Level1 audit.txt"));
        report.WriteLine(scene.path);
        report.WriteLine($"{Application.unityVersion}, {GraphicsSettings.currentRenderPipeline}, {QualitySettings.activeColorSpace}");
        report.WriteLine($"Moon {RenderSettings.sun?.name}, {RenderSettings.sun?.transform.eulerAngles}, {RenderSettings.sun?.intensity}; fog {RenderSettings.fogDensity}; ambient {RenderSettings.ambientMode}");
        foreach (var root in scene.GetRootGameObjects())
            report.WriteLine($"Root: {root.name} [{string.Join(", ", root.transform.Cast<Transform>().Take(25).Select(t => t.name))}]");
        foreach (var c in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(c => c.GetType().Namespace == "BTW" || c is Volume))
            report.WriteLine($"{c.GetType().Name} {c.name} {c.transform.root.name}");
        foreach (var a in Object.FindObjectsByType<Animator>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(a => a.avatar))
            report.WriteLine($"Avatar {a.name}: {a.avatar.name} valid={a.avatar.isValid} humanoid={a.avatar.isHuman} controller={a.runtimeAnimatorController?.name}");
        string[] terms = {"Pine_A","Pine_B","Pine_C","Pine_D","Rock_A_01","Rock_B_01","Rock_C_01","Rock_D","Rock_Overgrown_D","Fern_A","BTW_TENT_Sleeping","BTW_TENT_StorageSmall","BTW_TENT_AddOn_Table","BTW_NAT_RockCluster_Large_A","wooden_barrels_01_barrel01","BTW_PROP_01_WoodenCrateA_Supply","Lantern_01","FOL_BeechFern_A","BTW_PROP_61_LowFenceSection"};
        foreach (string term in terms)
        {
            var path = AssetDatabase.FindAssets(term + " t:Prefab").Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault(s => Path.GetFileNameWithoutExtension(s) == term);
            if (path == null) continue;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            var renderers = inst.GetComponentsInChildren<Renderer>();
            Bounds bounds = renderers.Select(r => r.bounds).Aggregate((a,b) => { a.Encapsulate(b); return a; });
            report.WriteLine($"{path} | {bounds.min:F2} to {bounds.max:F2}; colliders {inst.GetComponentsInChildren<Collider>().Length}; LODs {inst.GetComponentsInChildren<LODGroup>().Length}");
            foreach (var m in renderers.SelectMany(r=>r.sharedMaterials).Where(m=>m).Distinct())
            {
                string textureNames = string.Join(",", m.GetTexturePropertyNames().Select(s => (s,t:m.GetTexture(s))).Where(s=>s.t).Select(s=>s.s+"="+s.t.name));
                report.WriteLine($"  {m.name} {m.shader.name}, supported={m.shader.isSupported}: {textureNames}");
            }
            Object.DestroyImmediate(inst);
        }
    }
}

