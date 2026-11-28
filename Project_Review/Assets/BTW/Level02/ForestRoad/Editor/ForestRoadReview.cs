using System;
using System.IO;
using System.Linq;
using System.Text;
using BTW;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

internal static partial class ForestRoadBuilder
{
    [MenuItem("Beyond The Walls/Forest Road/Capture and validate saved scene")]
    public static void Review()
    {
        if (SceneManager.GetActiveScene().path!=Level)
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(Level,OpenSceneMode.Single);
        }
        Directory.CreateDirectory(Path.Combine(Output,"Screenshots"));
        terrain=Object.FindFirstObjectByType<Terrain>();
        AuditForest();
        Capture("01 Full top-down",new Vector3(-.6f,80,-.6f),Vector3.zero,30f,true);
        Capture("02 Full aerial",new Vector3(-10.3f,62,-58),new Vector3(1,1.65f,1),29.65f);
        Capture("03 Camp aerial",new Vector3(-.7f,24,-29),At(Camp,.5f),10f);
        Capture("04 Camp shoulder framing",At(-2.65f,-19.3f,1.75f),At(1.65f,-13.9f,1.20f));
        Capture("05 Main woodland path",At(-3.17f,-25.5f,1.62f),At(-.96f,-14.6f,1.25f));
        Capture("06 Crossing aerial",new Vector3(1.8f,19.6f,-14.3f),new Vector3(0,1.30f,1),10.8f);
        Capture("07 Bridge shoulder framing",At(.30f,-7.4f,1.66f),At(.05f,2.5f,.90f));
        Capture("08 Riverbank",new Vector3(-5.3f,3.58f,-2.66f),new Vector3(5,.81f,.65f));
        Capture("09 Shelter aerial",new Vector3(5.9f,21.2f,5.0f),At(Shelter,1),10f);
        Capture("10 Shelter shoulder framing",At(4.16f,12.2f,1.68f),At(Cabin,.95f));
        Capture("11 Practical light and moonlit canopy",At(2.2f,-16.9f,1.4f),At(-4.8f,-10.5f,2.95f));
        Capture("12 Vegetation and rock boundary",At(-1,-9.26f,1.70f),At(-6.0f,-6.45f,2.10f));
    }

    static void AuditForest()
    {
        var report=new StringBuilder();
        var scene=SceneManager.GetActiveScene();
        report.AppendLine($"{scene.path} | Unity {Application.unityVersion}");
        foreach (var root in scene.GetRootGameObjects()) report.AppendLine(root.name);
        int missing=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<Transform>(true))
            .Sum(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));
        var renderers=Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
        var bad=renderers.SelectMany(r=>r.sharedMaterials).Where(m=>!m || !m.shader || !m.shader.isSupported ||
            m.shader.name=="Hidden/InternalErrorShader" || m.shader.name.StartsWith("HDRP/")).Distinct().ToArray();
        report.AppendLine($"Missing scripts {missing}; invalid active materials {bad.Length}; renderers {renderers.Length}; unique materials {renderers.SelectMany(r=>r.sharedMaterials).Distinct().Count()}.");
        foreach (var m in bad) report.AppendLine(m ? m.name+" "+m.shader.name : "<null material>");
        var player=Object.FindFirstObjectByType<BTWPlayerController>();
        var scout=Object.FindFirstObjectByType<BTWGuardPatrol>();
        var path=new NavMeshPath();
        int complete=0;
        var patrol=scout.waypoints;
        for (int i=0;i<patrol.Length;i++)
        {
            Vector3 a=patrol[i].position, b=patrol[(i+1)%patrol.Length].position;
            bool valid=NavMesh.SamplePosition(a,out var start,.75f,NavMesh.AllAreas)
                && NavMesh.SamplePosition(b,out var end,.75f,NavMesh.AllAreas)
                && NavMesh.CalculatePath(start.position,end.position,NavMesh.AllAreas,path)
                && path.status==NavMeshPathStatus.PathComplete;
            if (valid) complete++;
            report.AppendLine($"Scout patrol {i+1:00}: {(valid?"connected":"DISCONNECTED")} from {a:F2} to {b:F2}");
        }
        report.AppendLine($"Connected patrol legs {complete}/{patrol.Length}");
        bool connected=NavMesh.SamplePosition(At(RiverApproach),out var south,1,NavMesh.AllAreas)
            && NavMesh.SamplePosition(At(RiverArrival),out var north,1,NavMesh.AllAreas)
            && NavMesh.CalculatePath(south.position,north.position,NavMesh.AllAreas,path)
            && path.status==NavMeshPathStatus.PathComplete;
        report.AppendLine("Landings connected on scene NavMesh: "+connected);
        if (connected) report.AppendLine("Landing path corners "+string.Join(" | ",path.corners.Select(p=>p.ToString("F2"))));
        var deck=GameObject.Find("Continuous deck collider · wood").GetComponent<BoxCollider>();
        var bridge=deck.transform.parent;
        report.AppendLine("Bridge solids: "+bridge.GetComponentsInChildren<BoxCollider>().Length+
            ". Player capsule radius: "+player.GetComponent<CharacterController>().radius.ToString("F2")+" m.");
        report.AppendLine("Bridge deck renderer bounds: "+VisualBounds(bridge.gameObject).size.ToString("F2")+" m.");
        report.AppendLine("Terrain bridges and banks checks");
        report.AppendLine("Deck center floor at "+deck.bounds.max.y.ToString("F2")+" m; terrain at the midpoint "+At(0,0).y.ToString("F2")+" m.");
        report.AppendLine("A fresh navigation bake with the deck removed has a cross-river path: "+ConnectsWithoutBridge(deck));
        report.AppendLine("Mix "+string.Join(", ",Object.FindFirstObjectByType<BTWSceneAudio>().ambientLoops.Select(s=>s.clip ? s.clip.name : "<clip missing>")));
        File.WriteAllText(Path.Combine(Output,"Forest scene audit.txt"),report.ToString());
    }

    static bool ConnectsWithoutBridge(BoxCollider deck)
    {
        var surface=Object.FindFirstObjectByType<NavMeshSurface>();
        var original=surface.navMeshData;
        surface.RemoveData();
        deck.enabled=false;
        Physics.SyncTransforms();
        NavMeshData temporary=null;
        try
        {
            surface.BuildNavMesh();
            temporary=surface.navMeshData;
            var path=new NavMeshPath();
            return NavMesh.SamplePosition(At(RiverApproach),out var a,1,NavMesh.AllAreas)
                && NavMesh.SamplePosition(At(RiverArrival),out var b,1,NavMesh.AllAreas)
                && NavMesh.CalculatePath(a.position,b.position,NavMesh.AllAreas,path)
                && path.status==NavMeshPathStatus.PathComplete;
        }
        finally
        {
            surface.RemoveData();
            surface.navMeshData=original;
            surface.AddData();
            deck.enabled=true;
            if (temporary && temporary!=original) Object.DestroyImmediate(temporary);
        }
    }
}
