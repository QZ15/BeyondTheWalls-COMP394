using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace BTW.ManualDressing
{
    public static class BTWManualDressingBuild
    {
        public const string Root = "Assets/BeyondTheWalls/ManualDressingTools";
        public const string Gallery = Root + "/Scenes/BTW_AssetGallery.unity";
        public static string[] ProductionPrefabs() => AssetDatabase.FindAssets("t:Prefab", new[]{"Assets/BeyondTheWalls/Art"})
            .Select(AssetDatabase.GUIDToAssetPath).Where(p=>p.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase)).OrderBy(p=>Path.GetFileNameWithoutExtension(p),StringComparer.Ordinal).ThenBy(p=>p,StringComparer.Ordinal).ToArray();

        [MenuItem("Tools/Beyond the Walls/Open Asset Gallery")]
        public static void OpenGallery()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(Gallery);
        }

        public static void RunBatch()
        {
            try
            {
                Build(); BTWManualDressingValidation.Run();
                Debug.Log("BTW_MANUAL_DRESSING_PASS");
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
            catch (Exception ex) { Debug.LogException(ex); if (Application.isBatchMode) EditorApplication.Exit(1); else throw; }
        }

        static BTWScatterPalette Palette(string name, string usage, string[] prefixes, ScatterSettings settings = null)
        {
            string path = Root + "/Palettes/" + name + ".asset";
            if (File.Exists(path)) throw new InvalidOperationException("Refusing to overwrite existing palette: " + path);
            var palette = ScriptableObject.CreateInstance<BTWScatterPalette>();
            palette.usage = usage; palette.settings = settings ?? new ScatterSettings();
            foreach (string p in ProductionPrefabs())
            {
                string n = Path.GetFileNameWithoutExtension(p);
                if (prefixes.Any(prefix=>n.StartsWith(prefix,StringComparison.Ordinal)))
                    palette.prefabs.Add(new PrefabChoice(AssetDatabase.LoadAssetAtPath<GameObject>(p)));
            }
            if (palette.prefabs.Count < 2) throw new InvalidOperationException("Insufficient variants: " + name);
            AssetDatabase.CreateAsset(palette,path); return palette;
        }
        public static void Build()
        {
            if (File.Exists(Gallery))
            {
                WriteGuide(AssetDatabase.FindAssets("t:BTWScatterPalette",new[]{Root}).Select(g=>AssetDatabase.LoadAssetAtPath<BTWScatterPalette>(AssetDatabase.GUIDToAssetPath(g))).ToList());
                AssetDatabase.Refresh(); return; // Re-validate, never overwrite an existing browsing scene.
            }
            Directory.CreateDirectory(Root + "/Palettes"); Directory.CreateDirectory(Root + "/Scenes");
            Directory.CreateDirectory(Root + "/Validation"); AssetDatabase.Refresh();
            var palettes = new List<BTWScatterPalette>();
            palettes.Add(Palette("BTW_Foliage_ShortGrass", "Broad ground coverage: low trampled and short clumps.", new[]{"BTW_FOL_GrassShort", "BTW_RF_Grass_Trampled_", "BTW_RF_Grass_TinyScatter_"}));
            palettes.Add(Palette("BTW_Foliage_MixedGrass", "General village terrain: medium wild, tufted and thin wiry grasses.", new[]{"BTW_RF_Grass_MediumWild_", "BTW_RF_Grass_TuftedClump_", "BTW_RF_Grass_ThinWiry_"}));
            palettes.Add(Palette("BTW_Foliage_PathEdges", "Short grass, path clumps and thin weeds. Follow paths manually.", new[]{"BTW_FOL_GrassShort", "BTW_RF_Grass_PathEdge_", "BTW_FOL_WeedThin"}));
            palettes.Add(Palette("BTW_Foliage_WildWeeds", "Neglected areas: tall, flowering and broadleaf weeds.", new[]{"BTW_FOL_WeedTall", "BTW_FOL_WeedFlowering", "BTW_FOL_WeedBroadleaf"}));
            palettes.Add(Palette("BTW_Foliage_WallEdges", "Wall-base strips, corner growth and crack vegetation. Yaw off preserves strip orientation; rotate manually along walls.", new[]{"BTW_FOL_WallBaseStrip", "BTW_FOL_WallCornerGrowth", "BTW_FOL_CrackGrowth"}, new ScatterSettings {count=5,spacing=.7f,randomYaw=false,radius=1}));
            palettes.Add(Palette("BTW_Foliage_Bushes", "Larger breakup: compatible low-wide, rounded and wild-edge shrubs.", new[]{"BTW_RF_Shrub_"}, new ScatterSettings {count=3,spacing=1.8f,radius=3,slopeMax=35}));
            palettes.Add(Palette("BTW_Foliage_AbandonedCorner", "Weeds plus low/wild shrubs and rubble-transition vegetation; no debris included.", new[]{"BTW_FOL_WeedTall", "BTW_FOL_WeedThin", "BTW_RF_Shrub_WildEdge_", "BTW_FOL_TransitionRubbleWeeds"}, new ScatterSettings {count=5,spacing=.9f,radius=2.5f}));
            palettes.Add(Palette("BTW_Foliage_DryGround", "Sparse dry grass and dry weeds.", new[]{"BTW_RF_Grass_ShortSparseDry_", "BTW_FOL_GrassDry", "BTW_FOL_WeedDry"}, new ScatterSettings {count=6,spacing=.6f}));
            palettes.Add(Palette("BTW_Clutter_Rocks", "Small stone and rubble prefabs; full rotation available for individual debris.", new[]{"BTW_NAT_Rock", "BTW_TER_Rock", "BTW_SCT_Rock"}, new ScatterSettings {count=2,spacing=2,radius=3,scaleMin=.9f,scaleMax=1.1f}));
            palettes.Add(Palette("BTW_Clutter_Debris", "Debris and rubble clusters, upright by default.", new[]{"BTW_CLU_Rubble", "BTW_CLU_Junk", "BTW_TER_Rubble", "BTW_SCT_Rubble"}, new ScatterSettings {count=2,spacing=2,radius=3,scaleMin=.9f,scaleMax=1.1f}));
            AssetDatabase.SaveAssets();
            WriteGuide(palettes); BuildGallery(); AssetDatabase.Refresh();
        }

        public static string Category(string path)
        {
            string n = Path.GetFileNameWithoutExtension(path).ToLowerInvariant(), p = path.ToLowerInvariant();
            if (p.Contains("vehicles") || n.Contains("vehicle")) return "Vehicles";
            if (p.Contains("lighting") || n.Contains("lightpole") || n.Contains("lamp")) return "Lighting Props";
            if (p.Contains("clutterclusters") || p.Contains("/clusters/")) return "Clutter Clusters";
            if (p.Contains("architecturalconnectors") || p.Contains("/walls/") || n.Contains("wallhouse")) return "Walls - Connectors";
            if (p.Contains("occupationbarriers") || p.Contains("/security/")) return "Occupation Barriers";
            if (p.Contains("civilianstructures") || p.Contains("occupationstructures") || p.Contains("securitystructures") || p.Contains("/residential/")) return "Filler Buildings";
            if (p.Contains("/tents/")) return new[]{"pole","peg","rope","tiedown","patch","flap","sidewall","skirt","frame","floor","roof","connector"}.Any(n.Contains) ? "Tent Additions" : "Tents";
            if (p.Contains("terrainpainting")) return "Grass";
            if (p.Contains("bush") || n.Contains("shrub")) return "Bushes";
            if (n.Contains("tree")) return "Trees";
            if (n.Contains("weed") || n.Contains("crackgrowth") || n.Contains("wallbase") || n.Contains("wallcorner") || n.Contains("ivy") || n.Contains("vine") || n.Contains("fern")) return "Weeds";
            if (p.Contains("/grass/") || p.Contains("downloadedgrass") || n.Contains("grass")) return "Grass";
            if (p.Contains("terrainscatter") || p.Contains("/nature/") || p.Contains("/vegetation/") || p.Contains("/foliage/")) return "Terrain Scatter";
            if (p.Contains("occupationprops") || p.Contains("/occupation/") || n.StartsWith("btw_occ")) return "Occupation Props";
            if (p.Contains("civilianprops") || p.Contains("/civilian/")) return "Civilian Props";
            if (p.Contains("utilit")) return "Utility Assets";
            return "Miscellaneous";
        }

        static void BuildGallery()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.65f,.65f,.65f);
            RenderSettings.skybox = null; RenderSettings.fog = false;
            var light = new GameObject("Neutral directional light").AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1; light.shadows = LightShadows.None; light.transform.rotation = Quaternion.Euler(50,-30,0);
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            mat.color = new Color(.35f,.37f,.38f); AssetDatabase.CreateAsset(mat, Root + "/GalleryGround.mat");
            float groupZ = 0; int total = 0;
            var manifest = new StringBuilder("Category\tPrefab\tPosition\n");
            string[] order = {"Grass","Weeds","Bushes","Trees","Terrain Scatter","Tents","Tent Additions","Occupation Barriers","Occupation Props","Civilian Props","Clutter Clusters","Filler Buildings","Lighting Props","Vehicles","Utility Assets","Walls - Connectors","Miscellaneous"};
            var all = ProductionPrefabs();
            foreach (string category in order)
            {
                var paths = all.Where(p=>Category(p)==category).ToArray();
                var group = new GameObject(category + " (" + paths.Length + ")"); group.transform.position = new Vector3(0,0,groupZ);
                var label = new GameObject("[Gallery] " + category); label.transform.SetParent(group.transform,false); label.transform.localPosition = new Vector3(0,1,-4);
                float x = 0, z = 0, rowDepth = 0, maxX = 15;
                foreach (var path in paths)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab,scene);
                    instance.transform.SetParent(group.transform,false); instance.transform.position = Vector3.zero;
                    var renderers = instance.GetComponentsInChildren<Renderer>(true);
                    Bounds bounds = new Bounds(instance.transform.position,Vector3.one);
                    if (renderers.Length>0) { bounds = renderers[0].bounds; foreach(var r in renderers.Skip(1)) bounds.Encapsulate(r.bounds); }
                    float width = Mathf.Max(2,bounds.size.x), depth = Mathf.Max(2,bounds.size.z);
                    if (x>0 && x+width>110) { x=0; z+=rowDepth+5; rowDepth=0; }
                    instance.transform.position = new Vector3(x+width/2-bounds.center.x,-bounds.min.y,groupZ+z+depth/2-bounds.center.z);
                    foreach(var l in instance.GetComponentsInChildren<Light>(true)) l.enabled=false;
                    foreach(var audio in instance.GetComponentsInChildren<AudioSource>(true)) audio.enabled=false;
                    // Browse-only scene; no runtime behaviours are needed.
                    foreach(var b in instance.GetComponentsInChildren<MonoBehaviour>(true)) if(b) b.enabled=false;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
                    label = new GameObject("[Asset] " + prefab.name); label.transform.SetParent(group.transform,false);
                    label.transform.position = new Vector3(x, .2f, groupZ+z-1);
                    manifest.Append(category).Append('\t').Append(path).Append('\t').Append(instance.transform.position.ToString("F2")).Append('\n');
                    x+=width+4; rowDepth=Mathf.Max(rowDepth,depth); maxX=Mathf.Max(maxX,x); total++;
                }
                float length = z+rowDepth+10;
                var ground = GameObject.CreatePrimitive(PrimitiveType.Cube); ground.name="Neutral Ground";
                ground.transform.SetParent(group.transform,false); ground.transform.localPosition=new Vector3(maxX/2-2,-.15f,length/2-5);
                ground.transform.localScale=new Vector3(maxX+4,.3f,length); ground.GetComponent<Renderer>().sharedMaterial=mat;
                groupZ+=length+12;
            }
            var camera = new GameObject("Gallery Camera").AddComponent<Camera>();
            camera.transform.position = new Vector3(25,35,-30); camera.transform.rotation=Quaternion.Euler(40,0,0);
            camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=new Color(.2f,.23f,.25f); camera.farClipPlane=500;
            if (!EditorSceneManager.SaveScene(scene,Gallery)) throw new Exception("Failed saving gallery");
            File.WriteAllText(Root+"/GalleryInventory.tsv",manifest.ToString());
            Debug.Log("Gallery: " + total + " connected prefab instances, 17 groups");
        }

        static void WriteGuide(List<BTWScatterPalette> palettes)
        {
            var doc = new StringBuilder("# Beyond the Walls — Manual Dressing Tools\n\n");
            doc.Append("Open **Tools > Beyond the Walls > Open Asset Gallery**, or `"+Gallery+"`. This separate browsing scene is not in Build Settings. Expand a category in Hierarchy, select it and press F to frame; select an individual prefab to inspect. Related variants are sorted by name. Enable Gizmos for Scene View category labels; asset labels appear within 45 m. Source path and category are also in `GalleryInventory.tsv`. Empty categories mean no production prefab matched.\n\n");
            doc.Append("Open **Tools > Beyond the Walls > BTW Scatter Painter**. Load a palette or use quick preset buttons. Select/create an empty GameObject in the destination scene and use **Use selected GameObject as parent**. Avoid scaled/rotated parents for predictable orientation. The tool creates `__BTW_ScatterInstances` below it. Add Project prefabs with the selection button or object slots; toggle variants individually. Source prefabs and meshes remain shared and unchanged.\n\n");
            doc.Append("Enable painting, then left-click/drag over a collider (TerrainCollider supported). Alt navigates. Radius is in metres; count is the maximum per dab, spaced along the gesture, with bounded attempts. Slope, spacing and missing colliders may reduce the actual count. Set the surface layer mask to ground/terrain layers. Painted children are excluded from raycasts. Only surfaces in the destination parent's scene are used. Painting is unavailable in Play Mode and Prefab Mode.\n\n");
            doc.Append("Grass: radius 2 m, 12 per dab, spacing 0.35 m, Y rotation on, scale 0.8–1.2, normal alignment on, slope 0–40°. Bushes: radius 3 m, 3 per dab, spacing 1.8 m, slope 0–35°. Clutter: radius 3 m, 2 per dab, spacing 2 m, scale 0.9–1.1; use full rotation only for suitable loose rocks/debris. Full rotation takes precedence over Y rotation. Wall strips need manual orientation.\n\n");
            doc.Append("Enable **Erase mode**, choose erase radius, and click/drag. Erase removes only direct instance roots in the selected parent's dedicated scatter group, based on pivot distance; other scene objects are untouched. Ctrl+Z undoes one paint/erase gesture; Ctrl+Y redoes. Delete the group to remove all dressing from that destination. Save the scene normally.\n\n");
            doc.Append("The seed uses an independent random sequence. Reset seed sequence to repeat it with identical settings, geometry and dab positions in an empty group. Existing spacing obstacles affect results. No mesh data or source materials are duplicated. Keep batches modest on 16 GB RAM; large areas with tens of thousands of GameObjects are better suited to Unity Terrain details. These palettes are editor assets, not automatic Terrain detail layers. No custom renderer, lighting bake or production-scene scatter is performed.\n\n## Palettes and exact membership\n\n");
            foreach(var p in palettes)
            {
                doc.Append("### "+p.name+"\n\n"+p.usage+"\n\n");
                foreach(var c in p.prefabs) doc.Append("- `"+AssetDatabase.GetAssetPath(c.prefab)+"`\n");
                doc.Append('\n');
            }
            File.WriteAllText(Root+"/BTW_ManualDressingTools.md",doc.ToString());
        }
    }

    [InitializeOnLoad]
    static class BTWGalleryLabels
    {
        static Transform[] labels;
        static BTWGalleryLabels() { SceneView.duringSceneGui+=Draw; EditorApplication.hierarchyChanged+=()=>labels=null; }
        static void Draw(SceneView view)
        {
            if(!view.drawGizmos || SceneManager.GetActiveScene().path!=BTWManualDressingBuild.Gallery) return;
            if(labels==null) labels=SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>()).Where(t=>t.name.StartsWith("[Gallery]") || t.name.StartsWith("[Asset]")).ToArray();
            foreach(var t in labels)
            {
                if(!t) continue;
                bool group=t.name.StartsWith("[Gallery]");
                if(Vector3.Distance(view.camera.transform.position,t.position)>(group?250:45)) continue;
                Handles.Label(t.position,t.name.Substring(group?10:8),group?EditorStyles.whiteLargeLabel:EditorStyles.whiteLabel);
            }
        }
    }
}
