using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BTW.ManualDressing
{
    public static class BTWManualDressingValidation
    {
        static readonly List<string> report = new List<string>();
        static void Check(bool condition, string name)
        {
            if (!condition) throw new Exception("FAIL: " + name);
            report.Add("PASS: " + name);
        }
        static BTWScatterPalette Load(string n) => AssetDatabase.LoadAssetAtPath<BTWScatterPalette>(BTWManualDressingBuild.Root+"/Palettes/"+n+".asset");
        static RaycastHit Surface(Transform parent, Vector3 origin)
        {
            Physics.SyncTransforms();
            if (!BTWScatterEngine.Hit(new Ray(origin,Vector3.down),~0,BTWScatterEngine.FindBucket(parent),parent.gameObject.scene,out var hit)) throw new Exception("No test surface");
            return hit;
        }
        static int Begin(string name) { Undo.IncrementCurrentGroup(); int g=Undo.GetCurrentGroup(); Undo.SetCurrentGroupName(name); return g; }
        public static void Run()
        {
            report.Clear();
            string root=BTWManualDressingBuild.Root;
            var gallery=EditorSceneManager.OpenScene(BTWManualDressingBuild.Gallery);
            // Count outermost instance roots, including models nested within production prefabs only once.
            int galleryCount=gallery.GetRootGameObjects().Sum(g=>g.transform.Cast<Transform>().Count(t=>PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject)));
            Check(galleryCount==BTWManualDressingBuild.ProductionPrefabs().Length,"Gallery save/reload: one connected instance per production prefab ("+galleryCount+")");
            Check(gallery.GetRootGameObjects().Count(g=>g.name.Contains(" ("))==17,"17 separated gallery categories");
            foreach(var p in AssetDatabase.FindAssets("t:BTWScatterPalette",new[]{root}))
            {
                var palette=AssetDatabase.LoadAssetAtPath<BTWScatterPalette>(AssetDatabase.GUIDToAssetPath(p));
                Check(palette.prefabs.Count>=2 && palette.prefabs.All(c=>c.prefab && PrefabUtility.IsPartOfPrefabAsset(c.prefab)),palette.name+": valid mixed prefab references ("+palette.prefabs.Count+")");
            }
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube); floor.name="Disposable collider";
            floor.transform.position=new Vector3(0,-.5f,0); floor.transform.localScale=new Vector3(40,1,40);
            var parent=new GameObject("Validation dressing parent").transform;
            var untouched=new GameObject("Unrelated child"); untouched.transform.SetParent(parent);
            var grass=Load("BTW_Foliage_ShortGrass");
            var s=new ScatterSettings{radius=5,count=30,spacing=.45f};
            var center=Surface(parent,new Vector3(0,10,0));
            int group=Begin("Test grass paint");
            int count=BTWScatterEngine.Paint(center,parent,grass.prefabs,s,new System.Random(s.seed));
            Undo.CollapseUndoOperations(group);
            Check(count==30,"Grass painting: requested density on flat collider");
            var bucket=BTWScatterEngine.FindBucket(parent);
            Check(bucket && bucket.parent==parent && bucket.childCount==30,"Dedicated parent hierarchy");
            var children=bucket.Cast<Transform>().ToArray();
            Check(children.All(t=>PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject)),"All placements retain prefab connections");
            Check(children.Select(t=>PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject)).Distinct().Count()>1,"Mixed variants selected");
            Check(children.Select(t=>Mathf.RoundToInt(t.eulerAngles.y)).Distinct().Count()>10,"Y rotation randomization");
            var factors=children.Select(t=>t.localScale.x/PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject).transform.localScale.x).ToArray();
            Check(factors.All(v=>v>=.7999f && v<=1.2001f) && factors.Max()-factors.Min()>.2f,"Scale variation stays within 0.8–1.2");
            Check(children.All(t=>t.GetComponentsInChildren<MeshFilter>(true).All(m=>m.sharedMesh==PrefabUtility.GetCorrespondingObjectFromSource(m).sharedMesh)),"Mesh data reused from source prefabs");
            Check(children.All(a=>children.All(b=>a==b || Vector3.Distance(a.position,b.position)>=s.spacing-.001f)),"Minimum spacing within stroke");
            Vector3[] positions=children.Select(t=>t.position).ToArray();
            Quaternion[] rotations=children.Select(t=>t.rotation).ToArray();
            Vector3[] scales=children.Select(t=>t.localScale).ToArray();
            string[] sources=children.Select(t=>AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject))).ToArray();
            Undo.PerformUndo();
            Check(!BTWScatterEngine.FindBucket(parent) && untouched,"Undo restores pre-paint scene");
            Undo.PerformRedo(); bucket=BTWScatterEngine.FindBucket(parent);
            Check(bucket && bucket.childCount==30,"Redo restores paint gesture");
            int eraseGroup=Begin("Test erase");
            int erased=BTWScatterEngine.Erase(Vector3.zero,parent,100);
            Undo.CollapseUndoOperations(eraseGroup);
            Check(erased==30 && bucket.childCount==0 && untouched,"Erase confined to scatter group");
            Undo.PerformUndo();
            Check(bucket.childCount==30,"Erase Undo restores all instances");
            // Reproduce exact placements in an empty group with identical seed/settings.
            foreach(Transform child in bucket.Cast<Transform>().ToArray()) UnityEngine.Object.DestroyImmediate(child.gameObject);
            BTWScatterEngine.Paint(center,parent,grass.prefabs,s,new System.Random(s.seed));
            children=bucket.Cast<Transform>().ToArray();
            Check(children.Length==30 && children.Select((t,i)=>Vector3.Distance(t.position,positions[i])<.00001f && Quaternion.Angle(t.rotation,rotations[i])<.01f && Vector3.Distance(t.localScale,scales[i])<.00001f && AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject))==sources[i]).All(v=>v),"Deterministic seed reproduces transforms and prefab choices");
            s.slopeMin=5;
            Check(BTWScatterEngine.Paint(center,parent,grass.prefabs,s,new System.Random(4))==0,"Minimum slope rejects flat ground"); s.slopeMin=0;
            var slope=GameObject.CreatePrimitive(PrimitiveType.Cube); slope.name="45 degree test slope";
            slope.transform.position=new Vector3(60,0,0); slope.transform.rotation=Quaternion.Euler(0,0,45); slope.transform.localScale=new Vector3(20,1,20);
            var slopeHit=Surface(parent,new Vector3(60,10,0));
            Check(Mathf.Abs(Vector3.Angle(Vector3.up,slopeHit.normal)-45)<.01f,"45 degree collider test fixture");
            s.slopeMax=30;
            Check(BTWScatterEngine.Paint(slopeHit,parent,grass.prefabs,s,new System.Random(4))==0,"Maximum slope rejects steep surface");
            s.slopeMin=40; s.slopeMax=50; s.count=6; s.radius=2;
            int before=bucket.childCount;
            Check(BTWScatterEngine.Paint(slopeHit,parent,grass.prefabs,s,new System.Random(4))==6,"Allowed slope paints successfully");
            Check(bucket.Cast<Transform>().Skip(before).All(t=>Vector3.Angle(t.up,slopeHit.normal)<.01f),"Surface normal alignment on slope");
            Check(!BTWScatterEngine.Hit(new Ray(new Vector3(0,10,0),Vector3.down),0,bucket,scene,out _),"Layer mask excludes collider");
            var disabled=grass.prefabs.Select(c=>new PrefabChoice(c.prefab){enabled=false}).ToList();
            s.slopeMin=0; s.slopeMax=90;
            Check(BTWScatterEngine.Paint(center,parent,disabled,s,new System.Random(2))==0,"Disabled prefabs are excluded");
            var debris=Load("BTW_Clutter_Rocks"); s.fullRotation=true;s.radius=5;s.count=10;s.spacing=1;
            before=bucket.childCount;
            var rockHit=Surface(parent,new Vector3(12,10,0));
            Check(BTWScatterEngine.Paint(rockHit,parent,debris.prefabs,s,new System.Random(35))>1,"Clutter mode paints multiple rocks");
            Check(bucket.Cast<Transform>().Skip(before).Any(t=>Vector3.Angle(t.up,Vector3.up)>15),"Full rotation randomization");
            s.fullRotation=false;s.alignNormal=false;s.randomYaw=false;s.radius=2;s.count=3;
            before=bucket.childCount;
            var plainHit=Surface(parent,new Vector3(-12,10,0));
            BTWScatterEngine.Paint(plainHit,parent,grass.prefabs,s,new System.Random(8));
            Check(bucket.childCount>before && bucket.Cast<Transform>().Skip(before).All(t=>Quaternion.Angle(t.rotation,PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject).transform.localRotation)<.01f),"Rotation and alignment toggles disable randomization");
            var terrainData=new TerrainData { heightmapResolution=33, size=new Vector3(30,3,30) };
            var terrain=Terrain.CreateTerrainGameObject(terrainData); terrain.name="Disposable TerrainCollider fixture";
            terrain.transform.position=new Vector3(100,0,0);
            var terrainHit=Surface(parent,new Vector3(110,10,10));
            Check(terrainHit.collider is TerrainCollider && BTWScatterEngine.Paint(terrainHit,parent,grass.prefabs,s,new System.Random(12))==3,"Unity TerrainCollider painting");
            UnityEngine.Object.DestroyImmediate(terrain); UnityEngine.Object.DestroyImmediate(terrainData);
            int saved=bucket.childCount;
            var savedPositions=bucket.Cast<Transform>().Select(t=>t.position).ToArray();
            string testPath=root+"/Validation/BTW_DressingValidation.unity";
            Check(EditorSceneManager.SaveScene(scene,testPath),"Disposable test scene saves");
            EditorSceneManager.OpenScene(testPath);
            parent=GameObject.Find("Validation dressing parent").transform; bucket=BTWScatterEngine.FindBucket(parent);
            Check(bucket && bucket.childCount==saved && bucket.Cast<Transform>().All(t=>PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject)),"Save/reload preserves hierarchy and prefab connections");
            Check(bucket.Cast<Transform>().Select((t,i)=>Vector3.Distance(t.position,savedPositions[i])<.0001f).All(v=>v),"Save/reload preserves placement transforms");
            EditorSceneManager.OpenScene(BTWManualDressingBuild.Gallery);
            Undo.ClearAll();
            File.WriteAllText(root+"/Validation/ValidationReport.md","# Manual Dressing Validation\n\nUnity "+Application.unityVersion+"; official Unity CLI batch execution.\n\n"+string.Join("\n",report.Select(r=>"- "+r))+"\n\nScene View gesture/UI interaction was not exercised with a mouse; validation invokes the same placement/erase engine and Unity Undo API. Production scenes were never opened or saved.\n");
            AssetDatabase.Refresh();
        }

        public static void CapturePreviews()
        {
            try
            {
                var scene=EditorSceneManager.OpenScene(BTWManualDressingBuild.Gallery);
                var camera=GameObject.Find("Gallery Camera").GetComponent<Camera>();
                foreach(var category in new[]{"Grass","Bushes","Tents"})
                {
                    var group=scene.GetRootGameObjects().First(g=>g.name.StartsWith(category+" ("));
                    var items=group.transform.Cast<Transform>().Where(t=>PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject)).Take(category=="Grass"?6:4).ToArray();
                    var renderers=items.SelectMany(t=>t.GetComponentsInChildren<Renderer>()).ToArray();
                    if(renderers.Length==0) continue;
                    var b=renderers[0].bounds; foreach(var r in renderers.Skip(1)) b.Encapsulate(r.bounds);
                    camera.orthographic=true; camera.orthographicSize=Mathf.Max(2,Mathf.Max(b.size.x/1.6f,b.size.z)*.65f+b.size.y*.5f);
                    camera.transform.position=b.center+new Vector3(0,1,-1).normalized*150; camera.transform.LookAt(b.center); camera.farClipPlane=400;
                    var rt=new RenderTexture(1024,640,24); camera.targetTexture=rt; camera.Render();
                    var previous=RenderTexture.active; RenderTexture.active=rt;
                    var image=new Texture2D(1024,640,TextureFormat.RGB24,false); image.ReadPixels(new Rect(0,0,1024,640),0,0); image.Apply();
                    File.WriteAllBytes(BTWManualDressingBuild.Root+"/Validation/Gallery_"+category+".png",image.EncodeToPNG());
                    camera.targetTexture=null; RenderTexture.active=previous; rt.Release(); UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(image);
                }
                // Preview camera adjustments are intentionally not saved to the gallery.
                if(Application.isBatchMode) EditorApplication.Exit(0);
            }
            catch(Exception ex) { Debug.LogException(ex); if(Application.isBatchMode) EditorApplication.Exit(1); else throw; }
        }
    }
}
