using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

internal static partial class ForestRoadBuilder
{
    internal const string Home = "Assets/BTW/Level02/ForestRoad";
    internal const string Level = Home + "/Scenes/BTW_Level2_ForestRoad_R1.unity";
    const string Village = "Assets/BTW/Level01/OccupiedVillage";
    const string Benchmark = Village + "/Scenes/BTW_Level1_Production_03.unity";
    const string R3 = Village + "/Production03";
    const float BridgeDeck = 2.06f;
    const float WaterLevel = .62f;
    const float TerrainLeft = -42;
    const float TerrainSouth = -43;
    const float TerrainSize = 84;
    static string Output => Environment.GetEnvironmentVariable("BTW_LEVEL2_OUTPUT") ?? "Logs/ForestRoad";

    // Source image coordinates. At the marked scale 150 pixels are ten metres.
    static Vector2 Map(float x, float y) => new((x - 649) / 15f, (450 - y) / 15f);
    static readonly Vector2[] Outline = Trace(207,500, 236,383, 260,272, 281,210, 322,143, 359,134, 381,108,
        468,105, 571,61, 662,61, 685,72, 808,80, 862,47, 948,38, 1064,39, 1101,161, 1085,230,
        1111,342, 1066,518, 1067,604, 1013,691, 944,706, 889,838, 772,885, 448,886, 345,846,
        315,762, 280,742);
    static readonly Vector2[] Route = Trace(611,862, 611,789, 615,731, 625,693, 639,652, 645,602, 649,537,
        649,505, 649,397, 651,343, 661,287, 682,258, 718,241, 757,228, 813,224, 844,211,
        875,174, 900,161, 936,152, 955,133, 964,105, 974,64);
    static readonly Vector2[] South = Trace(207,462, 255,458, 311,479, 383,507, 460,520, 522,502, 580,488,
        649,492, 738,504, 812,511, 895,523, 958,500, 1029,469, 1090,457, 1140,461);
    static readonly Vector2[] North = Trace(207,387, 247,390, 311,404, 387,420, 463,436, 525,429, 584,423,
        649,424, 733,429, 814,437, 875,442, 951,418, 1013,398, 1078,386, 1140,376);
    static readonly Vector2 Camp = Map(616,667), Shelter = Map(740,230);
    static readonly Vector2 Start = Map(611,837), Exit = Map(970,86);
    static Terrain terrain;

    static Vector2[] Trace(params float[] coordinates) => Enumerable.Range(0, coordinates.Length / 2)
        .Select(i => Map(coordinates[2*i], coordinates[2*i+1])).ToArray();

    static float LineZ(Vector2[] line, float x)
    {
        for (int i = 1; i < line.Length; i++)
            if (x <= line[i].x)
                return Mathf.Lerp(line[i-1].y, line[i].y, Mathf.InverseLerp(line[i-1].x, line[i].x, x));
        return line[^1].y;
    }

    static float Distance(Vector2 p, Vector2[] line, bool closed = false)
    {
        float nearest = float.MaxValue;
        for (int i = 0; i < line.Length - (closed ? 0 : 1); i++)
        {
            Vector2 a = line[i], delta = line[(i+1)%line.Length] - a;
            Vector2 d = p - a - delta * Mathf.Clamp01(Vector2.Dot(p - a, delta) / delta.sqrMagnitude);
            nearest = Mathf.Min(nearest, d.sqrMagnitude);
        }
        return Mathf.Sqrt(nearest);
    }

    static bool Inside(Vector2 p)
    {
        bool inside = false;
        for (int i = 0, j = Outline.Length - 1; i < Outline.Length; j = i++)
        {
            Vector2 a = Outline[i], b = Outline[j];
            if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x-a.x)*(p.y-a.y)/(b.y-a.y)+a.x) inside = !inside;
        }
        return inside;
    }

    static float Noise(Vector2 p, float frequency) => Mathf.PerlinNoise(21.47f+p.x*frequency, 7.25f+p.y*frequency);
    static float Ellipse(Vector2 p, Vector2 center, float width, float depth) =>
        new Vector2((p.x-center.x)/width, (p.y-center.y)/depth).magnitude;
    static float Shore(Vector2 p) => Mathf.Max(LineZ(South,p.x)-p.y,p.y-LineZ(North,p.x));

    static float Height(Vector2 p)
    {
        float center = Distance(p, Route);
        float camp = Ellipse(p, Camp, 9.1f, 5.4f);
        float shelter = Ellipse(p, Shelter, 10.85f, 6.05f);
        float rough = Mathf.Clamp01(Mathf.Min((center-1.1f)/5.2f, Mathf.Min((camp-.72f)*3,(shelter-.72f)*3)));
        float baseHeight = 2.01f + .33f * Noise(p,.099f) + .20f * (Noise(p,.23f)-.45f);
        float shoulder = Mathf.Lerp(baseHeight, baseHeight + rough * (.45f + 1.4f * Noise(p,.073f)), rough);
        float edge = Distance(p, Outline, true);
        float berm = (1-Mathf.SmoothStep(0,1,edge/4.2f)) * 3.4f;
        if (center > 2.2f) shoulder += berm * Mathf.SmoothStep(0,1,(center-2.2f)/2f);
        if (!Inside(p) && center > 2.8f) shoulder += Mathf.Min(2.0f,edge);
        float shore = Shore(p);
        float bank = Mathf.SmoothStep(0,1,(shore+.28f) / (Mathf.Abs(p.x)<1.7f ? 2.2f : 1.14f));
        float result = Mathf.Lerp(.12f + .09f * Noise(p,.24f), shoulder, bank);
        float abutment = (1-Mathf.SmoothStep(0,1,(Mathf.Abs(p.x)-1.34f)/.65f)) *
            Mathf.SmoothStep(0,1,(Mathf.Abs(p.y)-2.73f)/1.06f) * (1-Mathf.SmoothStep(0,1,(Mathf.Abs(p.y)-5.5f)/1.6f));
        result = Mathf.Lerp(result, BridgeDeck-.025f, abutment);
        float approach = (1-Mathf.SmoothStep(0,1,(Mathf.Abs(p.x)-1.64f)/.75f)) *
            (1-Mathf.SmoothStep(0,1,(Mathf.Abs(p.y)-5.18f)/1.1f));
        return Mathf.Lerp(result,Mathf.Min(result,BridgeDeck-.045f),approach);
    }

    static Vector3 At(Vector2 p, float lift = 0) =>
        new(p.x, terrain.SampleHeight(new Vector3(p.x,0,p.y)) + terrain.transform.position.y + lift, p.y);
    static Vector3 At(float x, float z, float lift = 0) => At(new Vector2(x,z),lift);

    static TerrainLayer[] ForestLayers()
    {
        string[] sourceLayers =
        {
            Village+"/Data/Forest floor.terrainlayer",
            Village+"/Data/Trampled earth.terrainlayer",
            "Assets/BTW/Level01/OccupiedVillageV2_20261013/Terrain/V2_MossyRock.terrainlayer",
            "Assets/BTW/Level01/OccupiedVillageV2_20261013/Terrain/V2_WetMud.terrainlayer"
        };
        string[] layerNames = {"Moss and forest litter","Forest trail and clearing earth","Weathered mossy rock","Wet bank soil"};
        var layers=new TerrainLayer[sourceLayers.Length];
        for (int i=0;i<layers.Length;i++)
        {
            var source=AssetDatabase.LoadAssetAtPath<TerrainLayer>(sourceLayers[i]);
            var layer=UnityEngine.Object.Instantiate(source);
            layer.name=layerNames[i];
            // Terrain/Lit binds four samplers per texture group. Albedo-only layers keep
            // its lighting and fog variants under the WebGL 2 fragment-unit limit.
            layer.normalMapTexture=null;
            layer.maskMapTexture=null;
            layer.metallic=0;
            layer.smoothness=i==3 ? .16f : .08f;
            if (i==0) layer.diffuseRemapMax=new Vector4(.45f,.59f,.36f,1);
            if (i==1)
            {
                layer.diffuseRemapMax=new Vector4(1,.91f,.79f,1);
                layer.tileSize=new Vector2(4.1f,4.1f);
            }
            layers[i]=Persist(layer,Home+"/Terrain/"+layerNames[i]+".terrainlayer");
        }
        return layers;
    }

    public static void QualifyWebTerrain()
    {
        EditorSceneManager.OpenScene(Level,OpenSceneMode.Single);
        var data=UnityEngine.Object.FindFirstObjectByType<Terrain>().terrainData;
        data.terrainLayers=ForestLayers();
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
        Review();
    }

    static Terrain BuildTerrain(Transform group, string path)
    {
        var layers = ForestLayers();
        var data = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
        if (!data)
        {
            data = new TerrainData { name="Forest Terrain", heightmapResolution = 257, alphamapResolution = 256,
                baseMapResolution = 256, size = new Vector3(TerrainSize,12,TerrainSize) };
            AssetDatabase.CreateAsset(data,path);
        }
        data.name="Forest Terrain";
        data.size=new Vector3(TerrainSize,12,TerrainSize);
        data.terrainLayers=layers;
        float[,] heights = new float[257,257];
        for (int row = 0; row <= 256; row++)
        for (int col = 0; col <= 256; col++)
            heights[row,col] = Height(new Vector2(TerrainLeft+col*TerrainSize/256,TerrainSouth+row*TerrainSize/256))/12f;
        data.SetHeights(0,0,heights);
        float[,,] paint = new float[256,256,4];
        for (int row=0;row<256;row++)
        for (int col=0;col<256;col++)
        {
            var p = new Vector2(TerrainLeft+(col+.5f)*TerrainSize/256,TerrainSouth+(row+.5f)*TerrainSize/256);
            float edgeNoise = (Noise(p,1.13f)-.5f)*.50f + (Noise(p,.39f)-.5f)*.7f;
            float pathPaint = 1-Mathf.SmoothStep(0,1,(Distance(p,Route)-1.28f+edgeNoise)/.96f);
            float campPaint = .81f*(1-Mathf.SmoothStep(0,1,(Ellipse(p,Camp,8.6f,5.35f)-.75f+edgeNoise*.3f)/.32f));
            float shelterPaint = .73f*(1-Mathf.SmoothStep(0,1,(Ellipse(p,Shelter,10.2f,5.9f)-.66f+edgeNoise*.2f)/.43f));
            float dirt = Mathf.Max(pathPaint,Mathf.Max(campPaint,shelterPaint));
            float bank = 1-Mathf.SmoothStep(0,1,(Shore(p)+edgeNoise)/1.55f);
            float rock = Mathf.Clamp01((data.GetSteepness(col/255f,row/255f)-21)/28) * (1-dirt*.8f);
            float mottling = Mathf.SmoothStep(0,.52f,(Noise(p,.26f)-.43f)*1.1f);
            float wet = bank * .88f;
            rock = (1-wet)*Mathf.Max(rock,mottling*.52f*(1-dirt));
            paint[row,col,3]=wet;
            paint[row,col,2]=rock;
            paint[row,col,1]=(1-wet-rock)*dirt;
            paint[row,col,0]=1-paint[row,col,3]-paint[row,col,2]-paint[row,col,1];
        }
        data.SetAlphamaps(0,0,paint);
        EditorUtility.SetDirty(data);
        var ground = Terrain.CreateTerrainGameObject(data);
        ground.name = "Woodland terrain · painted route, cut banks and perimeter berm";
        ground.transform.SetParent(group);
        ground.transform.position = new Vector3(TerrainLeft,0,TerrainSouth);
        var result = ground.GetComponent<Terrain>();
        result.materialTemplate=Persist(new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit")) {name="Forest terrain material"},Home+"/Materials/Forest terrain material.mat");
        result.heightmapPixelError = 6;
        result.basemapDistance = 40;
        result.drawInstanced = true;
        result.detailObjectDistance = 29;
        result.treeDistance = 95;
        result.shadowCastingMode = ShadowCastingMode.Off;
        ground.AddComponent<BTW.BTWSurfaceAudio>().surface = BTW.BTWStepSurface.Dirt;
        return result;
    }

    static T Persist<T>(T fresh, string path) where T : UnityEngine.Object
    {
        var existing = AssetDatabase.LoadAssetAtPath<T>(path);
        if (existing)
        {
            EditorUtility.CopySerialized(fresh,existing);
            EditorUtility.SetDirty(existing);
            UnityEngine.Object.DestroyImmediate(fresh);
            return existing;
        }
        AssetDatabase.CreateAsset(fresh,path);
        return fresh;
    }

    static GameObject Group(string name, Transform parent = null)
    {
        var group = new GameObject(name);
        if (parent) group.transform.SetParent(parent);
        return group;
    }

    static void MakeFolders()
    {
        foreach (var folder in new[]{"Scenes","Terrain","Models","Audio","Materials","Prefabs","Navigation"})
            Directory.CreateDirectory(Home + "/" + folder);
        AssetDatabase.Refresh();
        Directory.CreateDirectory(Output);
        Directory.CreateDirectory(Path.Combine(Output,"Screenshots"));
    }

    static GameObject WaterMesh(Transform parent, Material material, string name, bool save, string assetName = "Forest River")
    {
        var vertices = new System.Collections.Generic.List<Vector3>();
        var uv = new System.Collections.Generic.List<Vector2>();
        var indices = new System.Collections.Generic.List<int>();
        for (int i=0;i<=140;i++)
        {
            float x=TerrainLeft+TerrainSize*i/140;
            vertices.Add(new Vector3(x,WaterLevel,LineZ(South,x)-.69f));
            vertices.Add(new Vector3(x,WaterLevel,LineZ(North,x)+.69f));
            uv.Add(new Vector2(x,0)); uv.Add(new Vector2(x,1));
            if (i==0) continue;
            int k=i*2;
            indices.AddRange(new[]{k-2,k-1,k,k,k-1,k+1});
        }
        var mesh = new Mesh {name="Forest river surface"};
        mesh.SetVertices(vertices); mesh.SetUVs(0,uv); mesh.SetTriangles(indices,0); mesh.RecalculateNormals();
        if (save) mesh = Persist(mesh,Home+"/Models/"+assetName+".asset");
        var river=Group(name,parent);
        river.AddComponent<MeshFilter>().sharedMesh=mesh;
        var renderer=river.AddComponent<MeshRenderer>();
        renderer.sharedMaterial=material;
        renderer.shadowCastingMode=ShadowCastingMode.Off;
        return river;
    }

    static GameObject Box(string name, Transform parent, Vector3 position, Vector3 scale, Material material)
    {
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name=name;
        box.transform.SetParent(parent);
        box.transform.position=position;
        box.transform.localScale=scale;
        box.GetComponent<MeshRenderer>().sharedMaterial=material;
        return box;
    }

    static void Capture(string label, Vector3 from, Vector3 toward, float ortho = 0, bool top = false)
    {
        var item = new GameObject("Forest review camera") {hideFlags=HideFlags.HideAndDontSave};
        var camera = item.AddComponent<Camera>();
        camera.transform.SetPositionAndRotation(from,top ? Quaternion.Euler(90,0,0) : Quaternion.LookRotation(toward-from));
        camera.orthographic=ortho>0;
        camera.orthographicSize=ortho;
        camera.fieldOfView=61;
        camera.nearClipPlane=.045f;
        camera.farClipPlane=160;
        camera.allowHDR=true;
        camera.allowMSAA=false;
        var additional=camera.GetUniversalAdditionalCameraData();
        additional.renderPostProcessing=true;
        additional.antialiasing=AntialiasingMode.FastApproximateAntialiasing;
        additional.requiresDepthOption=CameraOverrideOption.On;
        var target=RenderTexture.GetTemporary(1280,900,24,RenderTextureFormat.ARGB32);
        var previous=RenderTexture.active;
        var image=new Texture2D(1280,900,TextureFormat.RGB24,false);
        try
        {
            camera.targetTexture=target;
            camera.Render();
            RenderTexture.active=target;
            image.ReadPixels(new Rect(0,0,1280,900),0,0);
            image.Apply();
            File.WriteAllBytes(Path.Combine(Output,"Screenshots",label+".png"),image.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture=null;
            RenderTexture.active=previous;
            RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.DestroyImmediate(image);
            UnityEngine.Object.DestroyImmediate(item);
        }
    }

    public static void Blockout()
    {
        MakeFolders();
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var sun=Group("Blockout key").AddComponent<Light>();
        sun.type=LightType.Directional;
        sun.color=new Color(1,.95f,.85f);
        sun.transform.rotation=Quaternion.Euler(62,-32,0);
        RenderSettings.ambientMode=AmbientMode.Flat;
        RenderSettings.ambientLight=new Color(.55f,.55f,.55f);
        RenderSettings.sun=sun;
        terrain=BuildTerrain(Group("Traced terrain").transform,Home+"/Terrain/Forest Blockout Terrain.asset");
        var shader=Shader.Find("Universal Render Pipeline/Lit");
        var water=new Material(shader) {color=new Color(.12f,.30f,.37f)};
        var wood=new Material(shader) {color=new Color(.57f,.39f,.23f)};
        water=Persist(water,Home+"/Materials/Blockout Water.mat");
        wood=Persist(wood,Home+"/Materials/Blockout Wood.mat");
        WaterMesh(Group("Traced river").transform,water,"River",true, "Blockout River");
        Box("Single bridge", null, new Vector3(0,BridgeDeck-.1f,0),new Vector3(3,.2f,8.2f),wood);
        foreach (var p in new[]{Map(521,636),Map(537,698)})
        {
            var tent=Box("Camp footprint",null,At(p,.65f),new Vector3(2.8f,1.3f,4.1f),wood);
            tent.transform.rotation=Quaternion.Euler(0,25,0);
        }
        Box("Shelter footprint",null,At(Map(712,176),1.32f),new Vector3(7.75f,2.64f,3.75f),wood);
        EditorSceneManager.SaveScene(scene,Home+"/Scenes/Forest Road Blockout.unity");
        AssetDatabase.SaveAssets();
        Capture("00 Blockout top-down",new Vector3(-.6f,80,-.6f),Vector3.zero,30f,true);
    }
}
