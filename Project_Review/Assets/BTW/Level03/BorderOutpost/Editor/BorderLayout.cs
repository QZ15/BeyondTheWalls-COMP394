using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

internal static partial class BorderOutpostBuilder
{
    const string Home = "Assets/BTW/Level03/BorderOutpost";
    const string Level = Home + "/Scenes/BTW_Level3_BorderOutpost_R1.unity";
    const string Village = "Assets/BTW/Level01/OccupiedVillage";
    const string Benchmark = Village + "/Scenes/BTW_Level1_Production_03.unity";
    const string R3 = Village + "/Production03";
    const string Forest = "Assets/BTW/Level02/ForestRoad";
    const string Source = "Assets/BTW/Prefabs/SourceKit/";
    const string Haven = "Assets/BTW/Prefabs/ThirdParty/PolyHaven/";
    const string Ref = "Assets/BeyondTheWalls/Art/ReferenceExpansionPack/Prefabs/";
    const float S = .077f;
    static string Output => Environment.GetEnvironmentVariable("BTW_LEVEL3_OUTPUT") ?? "../Border Outpost Review";
    static string Work => Path.Combine(Output,"../work");
    static Vector3 P(float x,float y,float h=0) => new((x-765)*S,h,(480-y)*S);
    static Transform Group(string name,Transform p=null)
    {
        var g=new GameObject(name).transform;
        g.SetParent(p,false); return g;
    }

    // Coordinate pairs use the approved 1280 x 960 reference pixels. Y is southward.
    static readonly Vector2[][] WallRuns = {
        new Vector2[]{new(649,845),new(565,845),new(466,814),new(456,807),new(456,605),new(494,493),new(488,256),new(559,109),new(709,109)},
        new Vector2[]{new(763,845),new(908,845),new(1017,816),new(1070,493),new(1079,256),new(1022,109),new(860,109)}
    };

    // Adjoining metric shells. The sealed outward sides have masonry and no service alleys.
    static readonly (string name, int l,int t,int r,int b,float h, int face)[] Buildings = {
        ("West receiving barracks",469,578,541,816,4.2f,1),
        ("West freight annex",536,554,680,613,3.55f,0),
        ("Receiving elbow",529,601,607,630,3.25f,0),
        ("West fuel stores",499,491,579,579,3.85f,1),
        ("West quartermaster",493,254,560,494,4.85f,1),
        ("West records office",551,370,600,495,4.28f,1),
        ("West machine room",556,256,680,298,3.70f,0),
        ("West repair wing",588,293,739,328,3.38f,0),
        ("Northwest garrison",558,114,682,163,3.8f,0),
        ("Northwest reserve",555,150,620,256,4.25f,1),
        ("East receiving barracks",944,576,997,808,4.3f,3),
        ("East stores annex",809,576,951,629,3.62f,0),
        ("East stores return",914,628,947,730,3.36f,3),
        ("East vehicle maintenance",903,491,1042,575,4.1f,3),
        ("East inspection hall",943,361,1068,490,4.9f,3),
        ("East inspection annex",902,362,946,410,3.72f,3),
        ("Northeast armoury",893,256,1068,321,4.34f,0),
        ("Northeast perimeter quarters",1009,153,1040,257,3.86f,3),
        ("Northeast gatehouse wing",893,115,1020,155,4.22f,0)
    };
    static readonly (int x,int y)[] Towers = {(466,811),(496,490),(559,109),(1021,109),(1070,490),(1013,811)};
    // Crosswalls close the setback behind each cluster and the exterior approaches.
    static readonly (int x,int y,int a,int b)[] Closures = {
        (480,578,510,578),(470,757,492,757),(496,492,531,492),(558,112,559,203),
        (495,254,560,254),(536,814,563,844),(558,755,558,819),(541,751,558,751),
        (997,752,1029,752),(997,576,1058,576),(1029,490,1070,490),(1033,321,1075,321),
        (1020,152,1039,152),(910,816,944,804),(914,730,946,730),
        (647,848,647,905),(765,848,765,905),(647,905,765,905),
        (707,109,707,45),(861,109,861,45),(707,45,861,45)
    };
    static readonly Vector3 Spawn = P(704,879,.055f);
    static readonly Vector3 AlarmEye = P(714,391,1.16f);
    static readonly Vector3 SwitchEye = P(831,151,1.18f);
    static readonly Vector3 End = P(787,62,.8f);
    static readonly Vector3 Entry = P(704,813,1);

    static GameObject Box(string name,Transform parent,Vector3 at,Vector3 size,Material mat=null,bool solid=true,float yaw=0)
    {
        var item=GameObject.CreatePrimitive(PrimitiveType.Cube);
        item.name=name;
        item.transform.SetParent(parent,false);
        item.transform.SetPositionAndRotation(at,Quaternion.Euler(0,yaw,0));
        item.transform.localScale=size;
        if (!solid) Object.DestroyImmediate(item.GetComponent<Collider>());
        if (mat) item.GetComponent<MeshRenderer>().sharedMaterial=mat;
        return item;
    }

    static GameObject Run(string name,Transform parent,Vector3 a,Vector3 b,float thickness,float height,
        Material mat=null,bool solid=true,float baseY=0)
    {
        float yaw=-Mathf.Atan2(b.z-a.z,b.x-a.x)*Mathf.Rad2Deg;
        return Box(name,parent,(a+b)*.5f+Vector3.up*(height*.5f+baseY),
            new Vector3(Vector3.Distance(a,b)+.08f,height,thickness),mat,solid,yaw);
    }
    static GameObject Rect(string name,Transform parent,float l,float t,float r,float b,float h,Material mat=null)
        => Box(name,parent,P((l+r)/2,(t+b)/2,h*.5f),new Vector3((r-l)*S,h,(b-t)*S),mat);

    static Material Temp(Color color)
    {
        var m=new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        m.SetColor("_BaseColor",color); return m;
    }

    public static void Layout()
    {
        Directory.CreateDirectory(Work);
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var layout=Group("Reference trace");
        var stone=Temp(new Color(.36f,.41f,.48f));
        var wall=Temp(new Color(.56f,.59f,.64f));
        var tower=Temp(new Color(.36f,.49f,.56f));
        var yard=Temp(new Color(.29f,.24f,.19f));
        var accent=Temp(new Color(.89f,.65f,.29f));
        Box("Terrain",layout,new Vector3(0,-.09f,0),new Vector3(85,.15f,86),Temp(new Color(.13f,.14f,.13f)));
        foreach (var a in Buildings) Rect(a.name,layout,a.l,a.t,a.r,a.b,a.h,stone);
        foreach (var chain in WallRuns)
            for(int i=1;i<chain.Length;i++)
                Run("Perimeter",layout,P(chain[i-1].x,chain[i-1].y),P(chain[i].x,chain[i].y),1.02f,3.4f,wall);
        foreach (var c in Closures.Take(15)) Run("Sealed service setback",layout,P(c.x,c.y),P(c.a,c.b),.9f,3.2f,wall);
        foreach (var t in Towers) Box("Tower",layout,P(t.x,t.y,2.65f),new Vector3(3.4f,5.3f,3.4f),tower);
        Rect("Control tower",layout,713,351,774,407,6.3f,tower);
        Rect("Gatehouse overhead crosswalk",layout,738,119,838,158,4.5f,tower);
        Rect("Truck",layout,603,667,645,752,2.2f,yard);
        foreach (var pt in new[]{new Vector2(704,822),new(689,723),new(736,638),new(757,574),new(723,537),new(668,512),
            new(662,441),new(689,403),new(800,357),new(826,317),new(797,282),new(758,249),new(747,197),new(776,148)})
            Box("Route study",layout,P(pt.x,pt.y,.04f),new Vector3(.65f,.06f,.65f),accent,false);
        Capture(Path.Combine(Output,"Screenshots","00 Architecture trace.png"),new Vector3(0,90,0),
            Vector3.zero,36,true,1200,1400,false);
        // This temporary studio is intentionally not saved over any project scene.
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
    }

    static void Capture(string path,Vector3 cameraAt,Vector3 aim,float ortho=0,bool top=false,
        int w=1600,int h=1000,bool post=true)
    {
        var obj=new GameObject("Temporary review camera");
        var cam=obj.AddComponent<Camera>();
        var urp=obj.AddComponent<UniversalAdditionalCameraData>();
        urp.renderPostProcessing=post;
        urp.antialiasing=AntialiasingMode.None;
        var rt=new RenderTexture(w,h,24,RenderTextureFormat.Default); rt.Create();
        var prev=RenderTexture.active;
        var tex=new Texture2D(w,h,TextureFormat.RGB24,false);
        try
        {
            obj.transform.SetPositionAndRotation(cameraAt,Quaternion.LookRotation(aim-cameraAt,top?Vector3.forward:Vector3.up));
            cam.enabled=false; cam.targetTexture=rt; cam.clearFlags=CameraClearFlags.Skybox;
            cam.fieldOfView=56; cam.nearClipPlane=.055f; cam.farClipPlane=320;
            if(ortho>0) { cam.orthographic=true;cam.orthographicSize=ortho; }
            RenderPipeline.SubmitRenderRequest(cam,new UniversalRenderPipeline.SingleCameraRequest{destination=rt});
            RenderTexture.active=rt;
            tex.ReadPixels(new Rect(0,0,w,h),0,0);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path,tex.EncodeToPNG());
        }
        finally
        {
            cam.targetTexture=null; RenderTexture.active=prev; rt.Release();
            Object.DestroyImmediate(tex); Object.DestroyImmediate(rt); Object.DestroyImmediate(obj);
        }
    }
}
