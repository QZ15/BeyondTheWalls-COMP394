using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BTW;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

internal static partial class BorderOutpostBuilder
{
    public static void RebuildAndReview() { Construct(); Review(); }
    static string Shot(string name)=>Path.Combine(Output,"Screenshots",name+".png");

    [MenuItem("Beyond The Walls/Border Outpost/Capture and validate saved scene")]
    public static void Review()
    {
        if(SceneManager.GetActiveScene().path!=Level)
        {
            if(!Application.isBatchMode&&!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(Level,OpenSceneMode.Single);
        }
        Directory.CreateDirectory(Output);
        Audit();
        Capture(Shot("01 Complete top-down"),new Vector3(0,90,0),Vector3.zero,36,true,1200,1400);
        Capture(Shot("02 Full 45-degree aerial"),P(659,1070,48),P(770,480,1),29.5f,false,1240,1300);
        Capture(Shot("03 Entry Yard aerial"),P(670,940,22),P(722,724,.4f),14f);
        Capture(Shot("04 Entry Yard shoulder framing"),P(699,812,1.72f),P(677,681,1.90f));
        Capture(Shot("05 Main connecting passage"),P(753,665,1.72f),P(750,550,1.58f));
        Capture(Shot("06 Control Tower aerial"),P(594,592,17),P(745,427,2.1f),12f);
        Capture(Shot("07 Control Tower shoulder framing"),P(666,490,1.73f),P(738,377,2.66f));
        Capture(Shot("08 Guard patrol and searchlights"),P(902,539,9.9f),P(720,336,2.9f),11.6f);
        Capture(Shot("09 Gatehouse aerial"),P(802,410,19),P(806,178,2),13f);
        Capture(Shot("10 Gatehouse shoulder framing"),P(781,222,1.79f),P(791,109,2.09f));
        Capture(Shot("11 Final exit and gate mechanism"),P(798,212,2.0f),P(816,126,1.59f));
        Capture(Shot("12 Nighttime lighting"),P(652,488,2.13f),P(742,338,3.46f));
        Capture(Shot("13 Building clusters and perimeter"),P(349,670,19),P(577,545,1.3f),16f);
        Capture(Shot("14 Narrow chokepoint framing"),P(767,620,1.65f),P(747,535,1.67f));
    }
    static bool NavConnect(Vector3 a,Vector3 b)
    {
        var path=new NavMeshPath();
        return NavMesh.SamplePosition(a,out var start,.55f,NavMesh.AllAreas) &&
            NavMesh.SamplePosition(b,out var end,.55f,NavMesh.AllAreas) &&
            NavMesh.CalculatePath(start.position,end.position,NavMesh.AllAreas,path) &&
            path.status==NavMeshPathStatus.PathComplete;
    }

    // Independent of the guard bake. Flood-fill from the player side with the player
    // capsule, on the same closed/open geometry and collision masks used during play.
    sealed class Clearance
    {
        const float pitch=.25f;
        const float x0=-27,z0=-35;
        const int width=225,height=280;
        readonly bool[,] free=new bool[width,height];
        readonly Vector3 foot=Vector3.up*.34f, top=Vector3.up*1.30f;
        public Clearance(float r, BTWPlayerController player)
        {
            var results=new Collider[28];
            for(int z=0;z<height;z++) for(int x=0;x<width;x++)
            {
                var p=new Vector3(x0+x*pitch,0,z0+z*pitch);
                int count=Physics.OverlapCapsuleNonAlloc(p+foot,p+top,r,results,~0,QueryTriggerInteraction.Ignore);
                free[x,z]=true;
                for(int k=0;k<count;k++)
                    if(!(results[k] is TerrainCollider) && !results[k].transform.IsChildOf(player.transform)
                       && !results[k].GetComponentInParent<BTWGuardPatrol>())
                    { free[x,z]=false;break; }
            }
        }
        static (int x,int z) Cell(Vector3 p)=>(Mathf.RoundToInt((p.x-x0)/pitch),Mathf.RoundToInt((p.z-z0)/pitch));
        public (Func<Vector3,bool> canReach,int count) Fill(Vector3 start, Func<Vector3,bool> blocked=null)
        {
            var seen=new bool[width,height];
            var q=new Queue<(int x,int z)>();
            void Visit(int x,int z)
            {
                if(x<0||x>=width||z<0||z>=height||!free[x,z]||seen[x,z]) return;
                if(blocked!=null&&blocked(new Vector3(x0+x*pitch,0,z0+z*pitch)))return;
                seen[x,z]=true;q.Enqueue((x,z));
            }
            var begin=Cell(start); Visit(begin.x,begin.z);
            int n=0;
            while(q.Count>0)
            {
                var (x,z)=q.Dequeue();n++;
                Visit(x+1,z);Visit(x-1,z);Visit(x,z+1);Visit(x,z-1);
            }
            return (point=>{var (x,z)=Cell(point);return x>=0&&x<width&&z>=0&&z<height&&seen[x,z];},n);
        }
    }

    static void Audit()
    {
        var report=new List<string>();
        void Check(bool pass,string text)=>report.Add((pass?"PASS ":"FAIL ")+text);
        var scene=SceneManager.GetActiveScene();
        report.Add($"{scene.path} | Unity {Application.unityVersion}");
        var player=Object.FindFirstObjectByType<BTWPlayerController>();
        var progress=Object.FindFirstObjectByType<BorderProgression>();
        var capsule=player.GetComponent<CharacterController>();
        var guards=Object.FindObjectsByType<BTWGuardPatrol>(FindObjectsSortMode.None);
        var surface=Object.FindFirstObjectByType<NavMeshSurface>();
        var renderers=Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
        var terrain=Object.FindFirstObjectByType<Terrain>();
        var triangleCount=NavMesh.CalculateTriangulation();
        int missing=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<Transform>(true))
            .Sum(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));
        var bad=renderers.SelectMany(x=>x.sharedMaterials).Distinct().Where(m=>!m||!m.shader||!m.shader.isSupported||
            m.shader.name=="Hidden/InternalErrorShader"||m.shader.name.StartsWith("HDRP/")).ToArray();
        Check(missing==0,$"Missing MonoBehaviour scripts: {missing}");
        Check(bad.Length==0,"Unsupported or missing active materials: "+(bad.Length==0?"zero":string.Join(", ",bad.Select(m=>m?m.name:"<null>"))));
        Check(Vector3.Distance(Spawn,player.transform.position)<.08f,$"Spawn uses the southern road at {player.transform.position:F2}.");
        Check(terrain.terrainData.terrainLayers.Length==4,"Four editable Terrain paint layers; detail prototypes: "+terrain.terrainData.detailPrototypes.Length+".");
        Check(surface.navMeshData,"Baked patrol data is assigned and serialized.");
        report.Add("NavMesh elevation span: "+(triangleCount.vertices.Length>0 ? triangleCount.vertices.Min(v=>v.y).ToString("F3")+" to "+triangleCount.vertices.Max(v=>v.y).ToString("F3")+" m." : "no vertices"));
        Check(triangleCount.vertices.Length>0&&triangleCount.vertices.All(v=>v.y<.98f),"No baked ground-agent surfaces on the roofs, towers or gate.");
        report.Add($"Player capsule radius {capsule.radius:F3} m, standing height {capsule.height:F3} m; {renderers.Length} scene renderers.");
        foreach(var guard in guards.OrderBy(g=>g.name))
        {
            for(int i=0;i<guard.waypoints.Length;i++)
            {
                var a=guard.waypoints[i].position;var b=guard.waypoints[(i+1)%guard.waypoints.Length].position;
                Check(NavConnect(a,b),$"{guard.name} leg {i+1:00} {a:F2} → {b:F2}.");
            }
        }
        Check(guards.Length==4,"Four inherited guard rigs, two assigned to the central encounter.");

        Physics.SyncTransforms();
        var closed=new Clearance(capsule.radius,player);
        var reach=closed.Fill(Spawn).canReach;
        Check(reach(P(706,742)),"Capsule can reach Entry Yard from the southern entrance.");
        Check(reach(P(682,406)),"Capsule can reach the alarm approach from Entry Yard.");
        Check(reach(P(823,175)),"Capsule can reach Gatehouse from the tower via the signal passage.");
        Check(!reach(End),"Closed sliding leaves block capsule traversal to the exit.");
        Check(!reach(P(435,493))&&!reach(P(1100,492))&&!reach(P(783,26))&&!reach(P(703,922)),
            "Exterior approaches cannot be used to go around the walls.");
        // Cuts span just the identified passage openings, leaving all other geometry intact.
        Func<float,float,float,Func<Vector3,bool>> cut=(py,l,r)=>v=>Mathf.Abs(v.z-P(0,py).z)<.28f&&v.x>P(l,0).x&&v.x<P(r,0).x;
        Check(!closed.Fill(Spawn,cut(813,533,934)).canReach(P(706,742)),
            "The Entry Yard checkpoint spans the entire path into the yard.");
        Check(!closed.Fill(Spawn,cut(595,670,817)).canReach(P(682,406)),
            "Occluding only the receiving dogleg disconnects Entry Yard from the Control Tower.");
        Check(!closed.Fill(Spawn,cut(306,595,901)).canReach(P(823,175)),
            "Occluding only the signal dogleg disconnects the tower and Gatehouse.");
        Check(!closed.Fill(Spawn,cut(392,553,746)).canReach(P(814,345)),
            "Occluding the west control alley excludes any east-side route around the tower.");
        var west=progress.gate.westLeaf;var east=progress.gate.eastLeaf;
        var w=west.localPosition;var e=east.localPosition;
        try
        {
            west.localPosition=w-Vector3.right*progress.gate.travel;
            east.localPosition=e+Vector3.right*progress.gate.travel;
            Physics.SyncTransforms();
            Check(new Clearance(capsule.radius,player).Fill(Spawn).canReach(End),
                "Moving the physical gate leaves to the open position connects spawn to the exit.");
        }
        finally
        {
            west.localPosition=w;east.localPosition=e;Physics.SyncTransforms();
        }
        int failed=report.Count(x=>x.StartsWith("FAIL",StringComparison.Ordinal));
        report.Add($"{report.Count(x=>x.StartsWith("PASS",StringComparison.Ordinal))} passed, {failed} failed.");
        File.WriteAllLines(Path.Combine(Output,"Scene and route audit.txt"),report);
        if(failed>0) Debug.LogError("Border Outpost scene audit reported "+failed+" failures. See "+Output);
    }

    [MenuItem("Beyond The Walls/Border Outpost/Build standalone WebGL")]
    public static void BuildWeb()
    {
        string target=Environment.GetEnvironmentVariable("BTW_LEVEL3_WEB")??"Builds/BorderOutpostWeb";
        var compression=PlayerSettings.WebGL.compressionFormat;var template=PlayerSettings.WebGL.template;
        try
        {
            PlayerSettings.WebGL.compressionFormat=WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.template=Directory.Exists("Assets/WebGLTemplates/BeyondTheWalls")?
                "PROJECT:BeyondTheWalls":"APPLICATION:Default";
            var results=BuildPipeline.BuildPlayer(new BuildPlayerOptions{
                scenes=new[]{Level},
                locationPathName=target,target=BuildTarget.WebGL,options=BuildOptions.None});
            Directory.CreateDirectory(Output);
            File.WriteAllText(Path.Combine(Output,"WebGL build.txt"),
                $"{results.summary.result}\nErrors {results.summary.totalErrors}\nWarnings {results.summary.totalWarnings}\nSize {results.summary.totalSize}\nTime {results.summary.totalTime}\nPath {target}");
            if(results.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException(results.summary.result.ToString());
        }
        finally {PlayerSettings.WebGL.compressionFormat=compression;PlayerSettings.WebGL.template=template;}
    }
}




