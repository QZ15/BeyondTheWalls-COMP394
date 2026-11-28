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
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

internal static partial class ForestRoadBuilder
{
    static readonly Vector2 Cabin = Map(710,176);
    static readonly Vector2 CampSupply = Map(706,696);
    static readonly Vector2 RiverArrival = new(0,5.46f);
    static readonly Vector2 RiverApproach = new(0,-6.35f);
    static Vector3 campSupplyEye, restSupplyEye;

    public static void Construct()
    {
        MakeFolders();
        // Level 1 provides the exact serialized player, scout, audio manager, moon and grade.
        // Only the forest path is ever passed to SaveScene.
        var scene = EditorSceneManager.OpenScene(Benchmark,OpenSceneMode.Single);
        var player = Object.FindFirstObjectByType<BTWPlayerController>();
        var goals = Object.FindFirstObjectByType<BTWObjectiveState>();
        var scout = Object.FindObjectsByType<BTWGuardPatrol>(FindObjectsSortMode.None).Single(s=>s.name=="Residential sentry");
        var sound = Object.FindFirstObjectByType<BTWSceneAudio>();
        var moon = RenderSettings.sun;
        var volume = Object.FindFirstObjectByType<Volume>();
        var retain = new[]{player.gameObject,goals.gameObject,scout.gameObject,sound.gameObject,moon.gameObject,volume.gameObject};
        foreach (var item in retain) item.transform.SetParent(null,true);
        foreach (var old in scene.GetRootGameObjects().Except(retain)) Object.DestroyImmediate(old);
        foreach (Transform emitter in sound.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(emitter.gameObject);

        Lightmapping.lightingDataAsset=null;
        Lightmapping.lightingSettings=null;
        LightmapSettings.lightmaps=Array.Empty<LightmapData>();
        RenderSettings.ambientMode=AmbientMode.Trilight;
        RenderSettings.ambientSkyColor=new Color(.32f,.38f,.47f);
        RenderSettings.ambientEquatorColor=new Color(.25f,.28f,.30f);
        RenderSettings.ambientGroundColor=new Color(.17f,.16f,.14f);
        RenderSettings.ambientIntensity=1;
        RenderSettings.fog=true;
        RenderSettings.fogMode=FogMode.ExponentialSquared;
        RenderSettings.fogColor=new Color(.124f,.154f,.178f);
        RenderSettings.fogDensity=.011f;
        RenderSettings.defaultReflectionMode=DefaultReflectionMode.Skybox;
        RenderSettings.reflectionIntensity=.37f;
        RenderSettings.sun=moon;
        moon.lightmapBakeType=LightmapBakeType.Realtime;
        moon.shadows=LightShadows.Soft;
        moon.intensity=1.08f;

        var ground=Group("01  |  Terrain and river").transform;
        terrain=BuildTerrain(ground,Home+"/Terrain/Forest Terrain.asset");
        var riverMaterial=Persist(new Material(Shader.Find("Beyond the Walls/Forest River"))
            {name="Forest River · eastbound current"},Home+"/Materials/Forest River.mat");
        WaterMesh(ground,riverMaterial,"River · opaque moving surface",true);
        // These occupy the channel floor. Physical banks and landing rocks form the boundary above.
        var safeguards=Group("Water recovery · below bridge deck",ground).transform;

        var camp=Group("02  |  Forest Camp").transform;
        var crossing=Group("03  |  River Crossing").transform;
        var shelter=Group("04  |  Forester Shelter").transform;
        var woods=Group("05  |  Forest and perimeter").transform;
        var light=Group("06  |  Moon, practicals and atmosphere").transform;
        var systems=Group("07  |  Player, objectives and scout").transform;
        var navigation=Group("08  |  Navigation").transform;
        player.transform.SetParent(systems,true);
        goals.transform.SetParent(systems,true);
        scout.transform.SetParent(systems,true);
        sound.transform.SetParent(systems,true);
        moon.transform.SetParent(light,true);
        volume.transform.SetParent(light,true);
        volume.name="Forest moonlit grade";
        string gradePath=Home+"/Materials/Forest Night Grade.asset";
        if (!AssetDatabase.LoadAssetAtPath<VolumeProfile>(gradePath))
            AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(volume.sharedProfile),gradePath);
        volume.sharedProfile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(gradePath);
        if (volume.sharedProfile.TryGet<ColorAdjustments>(out var grading))
        {
            grading.postExposure.Override(.88f);
            grading.contrast.Override(4);
            grading.saturation.Override(-10);
            EditorUtility.SetDirty(grading);
        }
        var fill=Group("Sky bounce · soft shadowless fill",light).AddComponent<Light>();
        fill.type=LightType.Directional;
        fill.transform.rotation=Quaternion.Euler(54,40,0);
        fill.color=new Color(.71f,.79f,.84f);
        fill.intensity=.29f;
        fill.shadows=LightShadows.None;

        var materials=LandmarkMaterials();
        var bridge=Landmark("Forest Timber Bridge",materials);
        Place(bridge,crossing,new Vector3(0,BridgeDeck,0));
        var cabin=Landmark("Forester Shelter",materials);
        var cabinOrigin=At(Cabin,-.16f);
        Place(cabin,shelter,cabinOrigin);
        var fire=Landmark("Camp Fire Ring",materials);
        var logs=Landmark("Split Firewood",materials);
        Woodland(woods);

        var campfire=At(Map(669,723),.03f);
        Place(fire,camp,campfire);
        Place(logs,camp,At(Map(552,670),.012f),54);
        Place(logs,shelter,At(Map(813,178),.018f),-12);
        CampCanvas(Prop(Support+"/Prefabs/Tents/BTW_TENT_Sleeping.prefab",camp,At(Map(522,636),-.10f),-24,.89f),
            "Weathered camp canvas",new Color(.83f,.74f,.58f));
        CampCanvas(Prop(Support+"/Prefabs/Tents/BTW_TENT_StorageSmall.prefab",camp,At(Map(534,698),-.08f),-61,.85f),
            "Weathered supply canvas",new Color(.69f,.67f,.53f));
        Prop(Support+"/Prefabs/Tents/BTW_TENT_LeanToShelter.prefab",shelter,At(Map(618,241),-.09f),12,.71f);

        string tablePath=Support+"/Prefabs/Tents/BTW_TENT_AddOn_Table.prefab";
        string cratePath=Source+"/BTW_PROP_01_WoodenCrateA_Supply.prefab";
        string barrelPath=ThirdParty+"/wooden_barrels_01_barrel01.prefab";
        string fencePath=Source+"/BTW_PROP_61_LowFenceSection.prefab";
        string lanternPath=ThirdParty+"/Lantern_01.prefab";
        var campTable=At(CampSupply);
        Prop(tablePath,camp,campTable,90);
        Prop(cratePath,camp,At(Map(724,715)),16);
        Prop(cratePath,camp,At(Map(741,710)),42,.74f);
        Prop(barrelPath,camp,At(Map(737,682)),83,.86f);
        Prop(barrelPath,camp,At(Map(488,649)),16);
        Prop(cratePath,camp,At(Map(490,630)),27);
        var campLantern=campTable+new Vector3(.01f,.78f,.43f);
        Prop(lanternPath,camp,campLantern,51,1.10f,false);
        foreach (var item in new[]{(Map(710,748),-15f),(Map(731,604),-17f),(Map(757,620),-32f),(Map(483,676),87f)})
            Prop(fencePath,camp,At(item.Item1),item.Item2,1,false);
        foreach (var item in new[]{(Map(593,504),5f),(Map(706,516),-8f),(Map(590,396),-18f),(Map(706,392),10f)})
            Prop(fencePath,crossing,At(item.Item1),item.Item2,1.23f,false);

        var shelf=cabinOrigin+new Vector3(-1.02f,.38f,-2.19f);
        Prop(tablePath,shelter,shelf,0,.69f);
        var shelterLantern=shelf+new Vector3(-.27f,.54f,.10f);
        Prop(lanternPath,shelter,shelterLantern,28,1.13f,false);
        Prop(barrelPath,shelter,cabinOrigin+new Vector3(2.37f,.38f,-2.38f),27,.81f);
        Prop(cratePath,shelter,At(Map(674,217)),26);
        Prop(cratePath,shelter,At(Map(687,220)),8,.72f);
        Prop(barrelPath,shelter,At(Map(638,234)),28,.81f);
        Prop(cratePath,shelter,At(Map(817,190)),18,.88f);
        Prop(cratePath,shelter,At(Map(840,247)),14);
        Prop(fencePath,shelter,At(Map(795,272)),1,1.24f,false);
        Prop(fencePath,shelter,At(Map(829,272)),11,1.1f,false);
        var approachLantern=At(-1.82f,-4.60f,.83f);
        Prop(lanternPath,crossing,approachLantern,31,1.11f,false);
        // The landing lantern sits on a low timber crate tucked against the abutment.
        Prop(cratePath,crossing,approachLantern+new Vector3(0,-.82f,0),-8,1.37f);

        Practical(light,"Campfire bounce",campfire+new Vector3(0,1.17f,0),new Color(1,.60f,.31f),3.6f,8.6f);
        Practical(light,"Canvas bounce",At(-6.7f,-13.45f,2.8f),new Color(1,.79f,.52f),1.7f,6.6f);
        Practical(light,"Supply lantern",campLantern+Vector3.up*.34f,new Color(1,.74f,.42f),1.55f,4.4f);
        Practical(light,"Bridge landing lantern",approachLantern+Vector3.up*.31f,new Color(1,.72f,.42f),1.45f,4.1f);
        Practical(light,"Moon spill on north landing",At(1.15f,6.1f,3.45f),new Color(.61f,.72f,.86f),1.1f,6.9f);
        Practical(light,"Shelter porch lantern",shelterLantern+new Vector3(.4f,.77f,-.56f),new Color(1,.69f,.38f),3.4f,7.2f);
        Practical(light,"Moon spill in the trail notch",At(-2.55f,-22.8f,3.82f),new Color(.69f,.77f,.90f),1.24f,7.4f);

        var mist=Group("Low river mist",light).transform;
        Mist(mist,new Vector3(-11,.93f,.04f),new Vector3(23,1.37f,5.3f));
        Mist(mist,new Vector3(12,.95f,-.18f),new Vector3(25,1.25f,5.2f));

        player.transform.SetPositionAndRotation(At(Start,.035f),Quaternion.Euler(0,10,0));
        player.captureCursorOnStart=false;
        goals.name="Forest Road progression";
        goals.player=player;
        goals.occupiedVillageSequence=false;
        goals.forestRoadSequence=true;
        goals.familyTarget=null;
        goals.lockedVillageGate=null;

        var campItem=Prop(ThirdParty+"/wooden_military_crate.prefab",camp,campTable+new Vector3(0,.79f,-.14f),76,.56f,false);
        campSupplyEye=campItem.transform.position+Vector3.up*.14f;
        Interaction("Camp supplies · look and press E",camp,campSupplyEye,new Vector3(.54f,.45f,.52f),
            BTWInteractable.InteractionKind.ForestSupplies,"Pack the supplies",goals,campItem);
        var restItem=Prop(Source+"/BTW_PROP_24_FirstAidBox.prefab",shelter,shelf+new Vector3(.10f,.54f,-.07f),0,.89f,false);
        restSupplyEye=restItem.transform.position+Vector3.up*.14f;
        Interaction("Shelter provisions · look and press E",shelter,restSupplyEye,new Vector3(.56f,.44f,.43f),
            BTWInteractable.InteractionKind.ForestRest,"Rest and prepare",goals,null);
        Trigger("Confirm far landing",crossing,At(RiverArrival,.9f),new Vector3(2.86f,1.8f,1.20f),BTWExitTrigger.ExitKind.ForestBridge,goals);
        Trigger("Forest exit",shelter,At(Exit,.95f),new Vector3(3.2f,2.1f,1.45f),BTWExitTrigger.ExitKind.ForestRoad,goals);
        var approach=Group("South landing recovery",safeguards);
        approach.transform.position=At(RiverApproach,.045f);
        var arrival=Group("North landing recovery",safeguards);
        arrival.transform.position=At(RiverArrival,.045f);
        for (int x=-40;x<=40;x+=4)
        {
            float n=LineZ(North,x),s=LineZ(South,x);
            var recover=Collision("Channel floor recovery",safeguards,new Vector3(x,.16f,(n+s)*.5f),new Vector3(4.04f,1.22f,n-s+.5f),true);
            recover.gameObject.AddComponent<ForestRiverRecovery>().Configure(approach.transform,arrival.transform,goals);
        }

        scout.name="North-bank scout";
        scout.player=player;
        scout.objectives=goals;
        scout.sightDistance=9.5f;
        scout.fieldOfView=78;
        scout.detectionSeconds=3.0f;
        scout.patrolSpeed=1.02f;
        var patrol=Group("Scout patrol · faces the bridge before walking east",crossing).transform;
        var steps=new[]{new Vector2(.55f,6.6f),new Vector2(-.60f,4.85f),new Vector2(.4f,8.0f),
            new Vector2(2.35f,9.65f),new Vector2(5.2f,9.5f),new Vector2(8.63f,9.3f),new Vector2(11.7f,8.6f),
            new Vector2(12.9f,7.6f),new Vector2(9.1f,7.4f),new Vector2(4.3f,6.8f)};
        scout.waypoints=steps.Select((step,i)=>{
            var waypoint=Group($"Patrol stop {i+1:00}",patrol).transform;
            waypoint.position=At(step);
            return waypoint;}).ToArray();
        scout.transform.SetPositionAndRotation(At(steps[0]),Quaternion.Euler(0,187,0));
        scout.GetComponent<NavMeshAgent>().enabled=false;

        ConfigureAudio(sound,goals,player,scout,campfire,shelterLantern);
        var surface=navigation.gameObject.AddComponent<NavMeshSurface>();
        surface.useGeometry=NavMeshCollectGeometry.PhysicsColliders;
        surface.collectObjects=CollectObjects.All;
        surface.overrideVoxelSize=true;
        surface.voxelSize=.105f;
        surface.minRegionArea=1.3f;
        for (int x=-40;x<=40;x+=4)
        {
            var block=Group("Riverbed exclusion",navigation).AddComponent<NavMeshModifierVolume>();
            float n=LineZ(North,x),s=LineZ(South,x);
            block.transform.position=new Vector3(x,.46f,(n+s)*.5f);
            block.size=new Vector3(4.06f,1.05f,n-s+.23f);
            block.area=1;
        }
        Physics.SyncTransforms();
        surface.BuildNavMesh();
        surface.RemoveData();
        var baked=surface.navMeshData;
        baked.name="Forest Road NavMesh";
        AssetDatabase.CreateAsset(baked,Home+"/Navigation/Forest Road NavMesh.asset");
        surface.navMeshData=baked;
        surface.AddData();
        if (!EditorSceneManager.SaveScene(scene,Level)) throw new IOException("Could not save "+Level);

        var setup=EditorBuildSettings.scenes.ToList();
        if (setup.All(item=>item.path!=Level))
        {
            setup.Add(new EditorBuildSettingsScene(Level,true));
            EditorBuildSettings.scenes=setup.ToArray();
        }
        AssetDatabase.SaveAssets();
        EditorSceneManager.OpenScene(Level,OpenSceneMode.Single);
        Review();
    }

    static Light Practical(Transform parent,string name,Vector3 position,Color color,float intensity,float range)
    {
        var lamp=Group(name,parent).AddComponent<Light>();
        lamp.transform.position=position;
        lamp.type=LightType.Point;
        lamp.range=range;
        lamp.intensity=intensity;
        lamp.color=color;
        lamp.shadows=LightShadows.None;
        return lamp;
    }

    static void Mist(Transform parent,Vector3 position,Vector3 scale)
    {
        var haze=GameObject.CreatePrimitive(PrimitiveType.Sphere);
        haze.name="R3 depth-tested mist · editable reach";
        haze.transform.SetParent(parent);
        haze.transform.position=position;
        haze.transform.localScale=scale;
        Object.DestroyImmediate(haze.GetComponent<Collider>());
        var rend=haze.GetComponent<MeshRenderer>();
        rend.sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>(R3+"/Lighting/Moonlit Ground Mist.mat");
        rend.shadowCastingMode=ShadowCastingMode.Off;
        rend.receiveShadows=false;
    }

    static void Interaction(string name,Transform group,Vector3 point,Vector3 size,BTWInteractable.InteractionKind kind,
        string prompt,BTWObjectiveState goals,GameObject visual)
    {
        var hit=Collision(name,group,group.InverseTransformPoint(point),size,true);
        var action=hit.gameObject.AddComponent<BTWInteractable>();
        action.kind=kind;
        action.prompt=prompt;
        action.objectives=goals;
        action.collectedVisual=visual;
    }

    static void Trigger(string name,Transform group,Vector3 point,Vector3 size,BTWExitTrigger.ExitKind kind,BTWObjectiveState goals)
    {
        var hit=Collision(name,group,group.InverseTransformPoint(point),size,true);
        var action=hit.gameObject.AddComponent<BTWExitTrigger>();
        action.kind=kind;
        action.objectives=goals;
    }

    static AudioClip Audio(string name,bool original=true) =>
        AssetDatabase.LoadAssetAtPath<AudioClip>((original ? R3 : Home)+"/Audio/"+name+".wav");

    static AudioSource Emitter(Transform parent,string name,Vector3 position,AudioClip clip,float gain,float reach)
    {
        var source=Group(name,parent).AddComponent<AudioSource>();
        source.transform.position=position;
        source.clip=clip;
        source.volume=gain;
        source.playOnAwake=false;
        source.loop=clip;
        source.spatialBlend=reach>0 ? 1 : 0;
        source.dopplerLevel=0;
        source.rolloffMode=AudioRolloffMode.Logarithmic;
        source.minDistance=2;
        source.maxDistance=Mathf.Max(4,reach);
        return source;
    }

    static void ConfigureAudio(BTWSceneAudio sound,BTWObjectiveState goals,BTWPlayerController player,BTWGuardPatrol scout,
        Vector3 fire,Vector3 shelter)
    {
        var root=sound.transform;
        sound.name="Forest sound and subtitles";
        sound.objectives=goals;
        sound.power=null;
        sound.voice=Emitter(root,"Voice and subtitles",Vector3.zero,null,1,0);
        sound.ambientLoops=new[]{
            Emitter(root,"Canopy wind",Vector3.zero,Audio("Night wind"),.36f,0),
            Emitter(root,"Needles and canvas rustle",At(-8,-11,3),Audio("Camp canvas"),.27f,11),
            Emitter(root,"Night insects under the trees",At(5,16,.7f),Audio("Hedgerow insects"),.36f,21),
            Emitter(root,"Distant woodland bird",At(-11,16,6),Audio("Distant night bird",false),.34f,32),
            Emitter(root,"River current at the bridge",new Vector3(0,1,0),Audio("Water over fieldstone",false),.67f,19),
            Emitter(root,"Campfire crackle",fire+Vector3.up*.20f,Audio("Wood fire and embers",false),.69f,12),
            Emitter(root,"Shelter trees",shelter+new Vector3(2,2,4),Audio("Night wind"),.17f,10)
        };
        var cues=Emitter(root,"Supplies and progression",Vector3.zero,null,.9f,0);
        BTWSceneAudio.Cue Cue(BTWObjectiveState.SceneMoment moment,string clip,float gain)=>new()
            {moment=moment,source=cues,clip=Audio(clip),gain=gain};
        sound.cues=new[]{
            Cue(BTWObjectiveState.SceneMoment.CampSupplies,"Canvas bundle",.8f),
            Cue(BTWObjectiveState.SceneMoment.RiverCrossed,"Discovery",.47f),
            Cue(BTWObjectiveState.SceneMoment.ShelterRested,"Medicine tin",.62f),
            Cue(BTWObjectiveState.SceneMoment.Escaped,"Gate cleared",.65f)
        };
        var dialogue=ScriptableObject.CreateInstance<BTWDialogueProfile>();
        dialogue.name="Forest Road Dialogue";
        BTWDialogueProfile.Line Line(BTWObjectiveState.SceneMoment moment,string words,int priority)=>
            new() {cue=moment,subtitle=words,priority=priority,seconds=3.4f};
        dialogue.lines=new[]{
            Line(BTWObjectiveState.SceneMoment.CampSupplies,"These will get me to the next village.",1),
            Line(BTWObjectiveState.SceneMoment.NearbyDanger,"A scout. I should wait until he turns.",3),
            Line(BTWObjectiveState.SceneMoment.RiverCrossed,"I'm across. There’s a light through the trees.",2),
            Line(BTWObjectiveState.SceneMoment.ShelterRested,"A minute to catch my breath. Then I keep going.",2)
        };
        sound.dialogue=Persist(dialogue,Home+"/Audio/Forest Road Dialogue.asset");
        foreach (var foot in new[]{player.GetComponent<BTWFootstepAudio>(),scout.GetComponent<BTWFootstepAudio>()})
        {
            foot.sound=sound;
            foot.defaultSurface=BTWStepSurface.Dirt;
            foot.terrainSurfaces=Array.Empty<BTWFootstepAudio.TerrainSurface>();
        }
        scout.GetComponent<BTWGuardAudio>().sceneAudio=sound;
    }

    [MenuItem("Beyond The Walls/Forest Road/Build standalone WebGL")]
    public static void BuildWeb()
    {
        string target=Environment.GetEnvironmentVariable("BTW_LEVEL2_WEB") ?? "Builds/ForestRoadWeb";
        var compression=PlayerSettings.WebGL.compressionFormat;
        var template=PlayerSettings.WebGL.template;
        try
        {
            PlayerSettings.WebGL.compressionFormat=WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.template="PROJECT:BeyondTheWalls";
            if (!Directory.Exists("Assets/WebGLTemplates/BeyondTheWalls")) PlayerSettings.WebGL.template="APPLICATION:Default";
            var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions{
                scenes=new[]{Level},locationPathName=target,target=BuildTarget.WebGL,options=BuildOptions.None});
            Directory.CreateDirectory(Output);
            File.WriteAllText(Path.Combine(Output,"WebGL build.txt"),
                $"{result.summary.result}\nErrors {result.summary.totalErrors}\nWarnings {result.summary.totalWarnings}\nSize {result.summary.totalSize}\nTime {result.summary.totalTime}");
            if (result.summary.result!=BuildResult.Succeeded) throw new Exception("Forest Road Web build "+result.summary.result);
        }
        finally
        {
            PlayerSettings.WebGL.compressionFormat=compression;
            PlayerSettings.WebGL.template=template;
        }
    }
}
