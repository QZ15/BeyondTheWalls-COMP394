using System;
using System.IO;
using System.Linq;
using BTW;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class BTWCampaignBuild
{
    const string Root = "Assets/BTW/R4/";
    const string Audio = "Assets/BTW/Level01/OccupiedVillage/Production03/Audio/";
    public const string MenuPath = Root+"BTW_MainMenu.unity";
    public static readonly string[] Scenes = { MenuPath,
        "Assets/BTW/Level01/OccupiedVillage/Scenes/BTW_Level1_Production_03.unity",
        "Assets/BTW/Level02/ForestRoad/Scenes/BTW_Level2_R2_Polish.unity",
        "Assets/BTW/Level03/BorderOutpost/Scenes/BTW_Level3_R2_Polish.unity" };

    static T Asset<T>(string path) where T : UnityEngine.Object =>
        AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new FileNotFoundException(path);

    public static void Prepare()
    {
        if (!File.Exists(MenuPath))
        {
            bool blankBatch = Application.isBatchMode && string.IsNullOrEmpty(SceneManager.GetActiveScene().path);
            var menu = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, blankBatch ? NewSceneMode.Single : NewSceneMode.Additive);
            var camera = new GameObject("Menu camera", typeof(Camera), typeof(AudioListener));
            SceneManager.MoveGameObjectToScene(camera,menu);
            var view = camera.GetComponent<Camera>();
            view.clearFlags = CameraClearFlags.SolidColor; view.backgroundColor = new Color(.065f,.067f,.061f);
            view.tag = "MainCamera"; view.cullingMask = 0;
            EditorSceneManager.SaveScene(menu,MenuPath); if (!blankBatch) EditorSceneManager.CloseScene(menu,true);
        }
        string assetPath = Root+"Resources/Campaign.asset";
        var config = AssetDatabase.LoadAssetAtPath<BTWCampaignConfig>(assetPath);
        if (!config)
        {
            config = ScriptableObject.CreateInstance<BTWCampaignConfig>();
            config.stoneSource = Asset<GameObject>("Assets/SimpleNaturePack/Prefabs/Rock_01.prefab");
            config.menuImage = Asset<Texture2D>(Root+"Village at night.jpg");
            config.menuWind = Asset<AudioClip>(Audio+"Night wind.wav");
            config.music = Asset<AudioClip>(Root+"Audio/Across the border.wav");
            config.impact = Asset<AudioClip>(Root+"Audio/Stone landing.wav");
            config.rustle = Asset<AudioClip>(Root+"Audio/Sleeve.wav");
            config.pickup = Asset<AudioClip>(Audio+"Canvas bundle.wav");
            config.grass = Enumerable.Range(1,3).Select(i=>Asset<AudioClip>(Root+"Audio/Leaf step "+i+".wav")).ToArray();
            config.mud = Enumerable.Range(1,3).Select(i=>Asset<AudioClip>(Root+"Audio/Mud step "+i+".wav")).ToArray();
            const string forest = "Assets/BTW/Level02/ForestRoad/R2Polish/Terrain/";
            const string border = "Assets/BTW/Level03/BorderOutpost/R2Polish/Terrain/";
            config.grassLayers = new[]{Asset<TerrainLayer>(forest+"0 Moss and forest litter.terrainlayer"),Asset<TerrainLayer>(border+"3 Sparse growth and disturbed ground.terrainlayer"),Asset<TerrainLayer>("Assets/BTW/Level01/OccupiedVillage/Data/Forest floor.terrainlayer")};
            config.mudLayers = new[]{Asset<TerrainLayer>(forest+"3 Wet bank soil.terrainlayer"),Asset<TerrainLayer>(border+"2 Drainage mud.terrainlayer")};
            config.waterMaterial = Asset<Material>("Assets/BTW/Level03/BorderOutpost/Materials/Painted equipment steel.mat");
            config.foodMaterial = Asset<Material>("Assets/BTW/Level02/ForestRoad/Materials/Weathered supply canvas.mat");
            config.stoneMaterial = Asset<Material>("Assets/BTW/Level03/BorderOutpost/Materials/Fortification fieldstone.mat");
            AssetDatabase.CreateAsset(config,assetPath);
        }
        foreach (var path in Scenes) Asset<SceneAsset>(path);
        EditorBuildSettings.scenes = Scenes.Select(path=>new EditorBuildSettingsScene(path,true)).ToArray();
        AssetDatabase.SaveAssets();
        Debug.Log("BTW_R4_PREPARED "+string.Join(", ",Scenes));
    }

    static void PrepareCampFacade()
    {
        const string path = Root+"Resources/Camp facade.mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(path)) return;
        // Retain the ordinary URP Lit emission variant in the browser player.
        var template = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        template.EnableKeyword("_NORMALMAP");
        template.EnableKeyword("_EMISSION");
        template.SetColor("_EmissionColor", Color.white);
        AssetDatabase.CreateAsset(template, path);
        AssetDatabase.SaveAssets();
    }

    [MenuItem("Beyond The Walls/R4/Build campaign for Web")]
    public static void Build()
    {
        string output = Environment.GetEnvironmentVariable("BTW_R4_OUTPUT");
        if (string.IsNullOrEmpty(output))
            output = Application.isBatchMode ? Path.GetFullPath("Builds/R4-Web") : EditorUtility.SaveFolderPanel("Campaign Web build", "", "R4-Web");
        if (string.IsNullOrEmpty(output)) return;
        Prepare();
        PrepareCampFacade();
        var old = PlayerSettings.WebGL.compressionFormat;
        var oldHeap=PlayerSettings.WebGL.maximumMemorySize;
        string oldTemplate=PlayerSettings.WebGL.template;
        var target=BuildTarget.WebGL;
        bool oldOverride=PlayerSettings.GetOverrideShaderChunkSettingsForPlatform(target);
        int oldSize=PlayerSettings.GetShaderChunkSizeInMBForPlatform(target), oldCount=PlayerSettings.GetShaderChunkCountForPlatform(target);
        string staging=Path.GetFullPath(Path.Combine(output,"../ChapterBundleCache"));
        try
        {
            PlayerSettings.WebGL.template = "PROJECT:Beyond The Walls";
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.maximumMemorySize=3072;
            PlayerSettings.SetOverrideShaderChunkSettingsForPlatform(target,true);
            PlayerSettings.SetShaderChunkSizeInMBForPlatform(target,2);
            PlayerSettings.SetShaderChunkCountForPlatform(target,2);
            var terrainLayers=AssetDatabase.GetDependencies(Scenes.Skip(1).ToArray(),true)
                .Where(path=>path.EndsWith(".terrainlayer",StringComparison.OrdinalIgnoreCase));
            BTWCampaignTerrainVariants.OmitUnusedMasks=!terrainLayers.Any(path=>Asset<TerrainLayer>(path).maskMapTexture);
            var bundles=BTWChapterBundles.Build(staging,Scenes.Skip(1).ToArray());
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes=new[]{MenuPath},locationPathName=output,
                target=target,options=BuildOptions.DetailedBuildReport,
                assetBundleManifestPath=Path.Combine(staging,Path.GetFileName(staging)+".manifest") });
            if(report.summary.result==BuildResult.Succeeded) BTWChapterBundles.Publish(staging,output,bundles);
            var s = report.summary;
            Debug.Log($"BTW_R4_BUILD {s.result} {s.totalSize} bytes, {s.totalErrors} errors, {s.totalWarnings} warnings, {s.totalTime}");
            string review = Environment.GetEnvironmentVariable("BTW_R4_REVIEW");
            if (!string.IsNullOrEmpty(review))
            {
                Directory.CreateDirectory(review);
                var details = report.steps.SelectMany(step=>step.messages
                    .Where(m=>m.type==LogType.Warning || m.type==LogType.Error || m.type==LogType.Exception)
                    .Select(m=>step.name+" | "+m.content));
                File.WriteAllLines(Path.Combine(review,"release-build.txt"),
                    new[] { $"{s.result}, {s.totalSize} bytes, {s.totalErrors} errors, {s.totalWarnings} warnings, {s.totalTime}" }.Concat(details));
            }
            if (s.result!=BuildResult.Succeeded) throw new Exception("R4 WebGL build failed");
        }
        finally
        {
            BTWCampaignTerrainVariants.OmitUnusedMasks=false;
            PlayerSettings.WebGL.template=oldTemplate;
            PlayerSettings.WebGL.compressionFormat=old;PlayerSettings.WebGL.maximumMemorySize=oldHeap;
            PlayerSettings.SetShaderChunkSizeInMBForPlatform(target,oldSize);
            PlayerSettings.SetShaderChunkCountForPlatform(target,oldCount);
            PlayerSettings.SetOverrideShaderChunkSettingsForPlatform(target,oldOverride);
        }
    }
}
