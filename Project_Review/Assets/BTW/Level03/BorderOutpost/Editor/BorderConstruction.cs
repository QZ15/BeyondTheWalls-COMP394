using System;
using System.IO;
using System.Linq;
using BTW;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;

internal static partial class BorderOutpostBuilder
{
    static readonly (float x,float y)[][] Circuits={
        new (float,float)[]{(860,765),(876,689),(823,664),(798,715),(829,786)},
        new (float,float)[]{(841,496),(781,501),(747,479),(756,442),(840,452)},
        new (float,float)[]{(812,344),(839,325),(807,298),(776,268),(829,270)},
        new (float,float)[]{(924,218),(951,193),(915,170),(868,201),(886,235)}
    };
    static readonly string[] GuardNames={"Receiving patrol","Tower yard patrol","Signal passage patrol","Gatehouse patrol"};

    [MenuItem("Beyond The Walls/Border Outpost/Construct R1 from reference")]
    public static void Construct()
    {
        Directory.CreateDirectory(Home+"/Audio");
        Directory.CreateDirectory(Output);
        AssetDatabase.Refresh();
        var scene=EditorSceneManager.OpenScene(Benchmark,OpenSceneMode.Single);
        var courier=Object.FindFirstObjectByType<BTWPlayerController>();
        var goals=Object.FindFirstObjectByType<BTWObjectiveState>();
        var guard=Object.FindObjectsByType<BTWGuardPatrol>(FindObjectsSortMode.None).Single(x=>x.name=="Residential sentry");
        var sound=Object.FindFirstObjectByType<BTWSceneAudio>();
        var moon=RenderSettings.sun;
        var volume=Object.FindFirstObjectByType<Volume>();
        var previousTerrain=Object.FindFirstObjectByType<Terrain>();
        var details=previousTerrain.terrainData.detailPrototypes.Where(d=>d.prototype && d.useInstancing).Take(12).ToArray();
        var sky=RenderSettings.skybox;
        var stay=new[]{courier.gameObject,goals.gameObject,guard.gameObject,sound.gameObject,moon.gameObject,volume.gameObject};
        foreach(var group in stay) group.transform.SetParent(null,true);
        foreach(var root in scene.GetRootGameObjects().Except(stay)) Object.DestroyImmediate(root);
        foreach(Transform child in sound.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
        Lightmapping.lightingDataAsset=null;
        Lightmapping.lightingSettings=null;
        LightmapSettings.lightmaps=Array.Empty<LightmapData>();

        var ground=Group("01  Terrain and Ground");
        var around=Group("02  Perimeter");
        var houses=Group("03  Buildings");
        var yard=Group("04  Entry Yard");
        var control=Group("05  Control Tower");
        var north=Group("06  Gatehouse");
        var towers=Group("07  Watchtowers");
        var props=Group("08  Props and Cover");
        var lights=Group("09  Lighting");
        var audio=Group("10  Audio");
        var actors=Group("11  Player and Enemies");
        var objectives=Group("12  Objectives");
        var nav=Group("13  Navigation");
        courier.transform.SetParent(actors,true);
        goals.transform.SetParent(objectives,true);
        sound.transform.SetParent(audio,true);
        moon.transform.SetParent(lights,true);
        volume.transform.SetParent(lights,true);
        Materials();
        var terrain=Ground(ground,details);
        Lighting(moon,volume,sky,lights);
        Exterior(ground,terrain);

        int number=0;
        foreach(var chain in WallRuns)
            for(int i=1;i<chain.Length;i++)
                Wall($"Perimeter curtain {++number:00}",around,P(chain[i-1].x,chain[i-1].y),P(chain[i].x,chain[i].y),3.52f,1.04f);
        number=0;
        foreach(var c in Closures)
        {
            bool outer=number>=15;
            Wall(outer?$"Road retaining wall {number-14:00}":$"Service masonry join {number+1:00}",
                around,P(c.x,c.y),P(c.a,c.b),outer?2.95f:3.25f,outer?.80f:.93f);
            number++;
        }
        Wedge("Northwest raking storehouse",houses,new[]{P(493,255),P(565,116),P(568,255)},3.44f);
        Wedge("Northeast raking armoury store",houses,new[]{P(1020,117),P(1074,258),P(1020,264)},3.5f);
        Wedge("West sealed delivery lean-to",houses,new[]{P(456,608),P(492,512),P(504,605),P(472,653)},2.70f);
        Wedge("East sealed maintenance stores",houses,new[]{P(997,576),P(1054,576),P(1019,798),P(993,805)},3.08f);
        for(var i=0;i<Buildings.Length;i++) Shell(Buildings[i],houses,i);

        // Short masonry returns create the marked doglegs within the approved massing.
        Wall("Receiving west return",yard,P(675,580),P(726,580),2.65f,.60f);
        Wall("Receiving east return",yard,P(775,615),P(816,615),2.66f,.61f);
        Wall("Tower service enclosure",control,P(764,404),P(907,409),2.45f,.59f);
        Wall("Repair wing return",control,P(733,322),P(789,322),2.42f,.62f);
        Wall("Armoury return",north,P(850,293),P(897,293),2.37f,.61f);
        Wall("Inspection alley end",north,P(1005,317),P(1005,367),3.2f,.83f);
        Wall("Reserve yard end",north,P(618,250),P(678,250),2.82f,.69f);
        Wall("South roadside breach closed",yard,P(647,845),P(650,864),2.95f,.83f);
        Wall("South roadside east cheek",yard,P(763,845),P(765,865),2.95f,.83f);

        Jamb("South entrance west post",yard,P(649,845),4.00f,1.65f);
        Jamb("South entrance east post",yard,P(763,845),4.00f,1.65f);
        var openLeaves=Group("South gate secured open",yard);openLeaves.position=P(704,845);
        var openL=Leaf("South west parked leaf",openLeaves,-3.30f,3.15f,2.75f);
        var openR=Leaf("South east parked leaf",openLeaves,3.36f,3.15f,2.75f);
        openL.localRotation=openR.localRotation=Quaternion.Euler(0,90,0);

        var decorativeFloods=new System.Collections.Generic.List<Light>();
        for(int i=0;i<Towers.Length;i++)
        {
            var (x,y)=Towers[i];
            var tower=Tower($"Perimeter watchtower {i+1:00}",towers,P(x,y),3.15f,false);
            if(i==2||i==4||i==5)
            {
                var direction=(P(i==2?740:854,i==2?295:i==4?535:720)-tower.position).normalized;
                var start=tower.position+direction*1.75f+Vector3.up*5.0f;
                decorativeFloods.Add(Flood(lights,tower,$"Watchtower {i+1:00} floodlight",start,
                    P(i==2?734:851,i==2?296:i==4?537:728,.12f),i==2?19:13));
            }
        }

        var towerCore=Tower("Operations control tower",control,P(747,379),4.38f,true);
        var alarmModel=Panel("Alarm isolator cabinet",control,AlarmEye,90,true);
        var beacon=Box("Red armed indicator",control,AlarmEye+new Vector3(-.13f,.27f,0),new Vector3(.16f,.13f,.21f),red,false);
        beacon.GetComponent<MeshRenderer>().shadowCastingMode=ShadowCastingMode.Off;
        var towerFlood=Flood(lights,towerCore,"Operations floodlight · switched off by alarm isolator",
            P(724,397,5.4f),P(667,464,.07f),14);
        Lamp(lights,control,"Red cabinet service lantern",P(708,386,2.04f),2.65f,4.8f);
        Prop(Source+"BTW_PROP_38_GeneratorUnit",control,P(758,432,.03f),20,.73f,true);

        Jamb("Border gate west carriage",north,P(716,110),5.15f,2.25f);
        Jamb("Border gate east carriage",north,P(852,110),5.15f,2.25f);
        var gateSuper=new Model();
        float span=10.82f;
        gateSuper.Prism(new Vector3(0,3.79f,.26f),new Vector3(span,.52f,3.36f),stone);
        gateSuper.Prism(new Vector3(0,4.19f,.26f),new Vector3(span,.31f,3.56f),oak);
        gateSuper.Prism(new Vector3(0,4.76f,.26f),new Vector3(span,.83f,3.12f),pale);
        gateSuper.Roof(span*.5f+.17f,1.98f,5.20f,.85f,false,darkTile,stone);
        for(int i=-3;i<=3;i++)
        {
            gateSuper.Prism(new Vector3(i*1.37f,3.53f,-1.31f),new Vector3(.15f,.25f,.48f),oak);
            gateSuper.Prism(new Vector3(i*1.37f,4.78f,-1.33f),new Vector3(.74f,.37f,.075f),iron);
        }
        gateSuper.Place("Gatehouse enclosed gallery",north,P(784,122));
        var gateRoot=Group("Reinforced sliding gate",north);
        gateRoot.position=P(784,110);
        var gate=gateRoot.gameObject.AddComponent<BorderGate>();
        gate.travel=4.42f;
        gate.westLeaf=Leaf("Gate west moving leaf",gateRoot,-2.11f,4.27f,3.53f);
        gate.eastLeaf=Leaf("Gate east moving leaf",gateRoot,2.11f,4.27f,3.53f);
        Panel("Gate motor control",north,SwitchEye,0,false);
        Lamp(lights,north,"West gate carriage lantern",P(730,127,2.82f),4.2f,6.8f);
        Lamp(lights,north,"Gate mechanism lantern",P(842,143,2.6f),4.9f,7.7f);
        Lamp(lights,north,"North road exit lamp",P(816,81,3.0f),4.1f,8.8f);

        Dress(yard,control,north,props,lights);
        courier.name="Courier";
        courier.transform.SetPositionAndRotation(Spawn,Quaternion.identity);
        courier.captureCursorOnStart=false;
        var preset=courier.GetComponentInChildren<BTWVillageVisualPreset>();
        if(preset) {preset.grade=volume;preset.cinematic=false;}
        goals.name="Border objective HUD and completion";
        goals.player=courier;
        goals.familyTarget=null; goals.lockedVillageGate=null;
        goals.occupiedVillageSequence=false; goals.forestRoadSequence=false;
        goals.familyVisited=false;goals.medicineCollected=false;goals.medicineDelivered=false;
        goals.generatorDisabled=false;goals.drainageDiscovered=false;
        var progress=Group("Border progression",objectives).gameObject.AddComponent<BorderProgression>();
        progress.objectives=goals;goals.borderOutpost=progress;progress.gate=gate;
        progress.alarmBeacon=beacon;progress.alarmFloods=new[]{towerFlood};
        Mark("Entry Yard checkpoint",objectives,P(733,813,1),new Vector3(30.8f,2.15f,1.26f),progress,false);
        Mark("Border exit checkpoint",objectives,End,new Vector3(10.6f,2.5f,1.64f),progress,true);
        Action("Disable the alarm",objectives,AlarmEye+Vector3.left*.071f,new Vector3(.38f,.68f,.59f),goals,BTWInteractable.InteractionKind.BorderAlarm);
        Action("Open the border gate",objectives,SwitchEye+Vector3.back*.105f,new Vector3(.52f,.65f,.39f),goals,BTWInteractable.InteractionKind.BorderGate);
        Sound(sound,progress,audio,terrain);

        var guards=new[]{guard,Object.Instantiate(guard),Object.Instantiate(guard),Object.Instantiate(guard)};
        for(int i=0;i<guards.Length;i++) ConfigureGuard(guards[i],i,actors,nav,courier,goals,sound,terrain);
        Foot(courier.GetComponent<BTWFootstepAudio>(),sound,terrain);
        BakeNavigation(nav);
        if(!EditorSceneManager.SaveScene(scene,Level)) throw new IOException("Cannot save "+Level);
        var entries=EditorBuildSettings.scenes;
        if(entries.All(s=>s.path!=Level))
            EditorBuildSettings.scenes=entries.Append(new EditorBuildSettingsScene(Level,true)).ToArray();
        AssetDatabase.SaveAssets();
        EditorSceneManager.OpenScene(Level,OpenSceneMode.Single);
    }

    static void Lighting(Light moon,Volume volume,Material sky,Transform lights)
    {
        RenderSettings.skybox=sky;
        RenderSettings.ambientMode=AmbientMode.Trilight;
        RenderSettings.ambientSkyColor=new Color(.34f,.39f,.49f);
        RenderSettings.ambientEquatorColor=new Color(.24f,.26f,.30f);
        RenderSettings.ambientGroundColor=new Color(.16f,.15f,.14f);
        RenderSettings.ambientIntensity=1.0f;
        RenderSettings.fog=true;RenderSettings.fogMode=FogMode.ExponentialSquared;
        RenderSettings.fogDensity=.0096f;RenderSettings.fogColor=new Color(.11f,.135f,.166f);
        RenderSettings.defaultReflectionMode=DefaultReflectionMode.Skybox;
        RenderSettings.reflectionIntensity=.36f;
        RenderSettings.sun=moon;
        moon.transform.rotation=Quaternion.Euler(46,-35,0);
        moon.lightmapBakeType=LightmapBakeType.Realtime;
        moon.color=new Color(.71f,.81f,1f);
        moon.intensity=1.13f;moon.shadows=LightShadows.Soft;
        var fill=Group("Cool sky bounce",lights).gameObject.AddComponent<Light>();
        fill.type=LightType.Directional;fill.shadows=LightShadows.None;
        fill.transform.rotation=Quaternion.Euler(49,144,0);
        fill.color=new Color(.68f,.77f,.93f);fill.intensity=.33f;
        string grade=Home+"/Materials/Border night grade.asset";
        if(!AssetDatabase.LoadAssetAtPath<VolumeProfile>(grade))
            AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(volume.sharedProfile),grade);
        volume.sharedProfile=Asset<VolumeProfile>(grade);
        volume.name="Outpost filmic moonlight and bloom";
        if(volume.sharedProfile.TryGet<ColorAdjustments>(out var adjust))
        {
            adjust.postExposure.Override(.83f);
            adjust.contrast.Override(8);
            adjust.saturation.Override(-12);
            EditorUtility.SetDirty(adjust);
        }
    }
    static Terrain Ground(Transform root,DetailPrototype[] details)
    {
        var layers=new[]{
            (R3+"/Lighting/Worn stone damp.terrainlayer","Worn military paving"),
            (Forest+"/Terrain/Forest trail and clearing earth.terrainlayer","Compacted courtyard dirt"),
            (Forest+"/Terrain/Wet bank soil.terrainlayer","Drainage mud"),
            (Village+"/Data/Forest floor.terrainlayer","Sparse growth and disturbed ground")
        }.Select((a,i)=>
        {
            var src=Asset<TerrainLayer>(a.Item1);
            var layer=Object.Instantiate(src);
            layer.name=a.Item2; layer.normalMapTexture=null;layer.maskMapTexture=null;
            layer.tileSize=Vector2.one*(i==0?3.18f:i==3?6.1f:5.2f);
            layer.metallic=0;layer.smoothness=i==0?.28f:.15f;
            return Keep(layer,Home+"/Terrain/"+layer.name+".terrainlayer");
        }).ToArray();
        string terrainPath=Home+"/Terrain/Border Outpost Terrain.asset";
        var data=AssetDatabase.LoadAssetAtPath<TerrainData>(terrainPath);
        if(!data)
        {
            data=new TerrainData{name="Border Outpost Paintable Terrain",heightmapResolution=257,alphamapResolution=256,baseMapResolution=256};
            AssetDatabase.CreateAsset(data,terrainPath);
        }
        data.size=new Vector3(82,3,91);
        data.terrainLayers=layers;
        data.SetDetailResolution(128,16);
        if(details.Length>0) data.detailPrototypes=details;
        const float left=-42,south=-45;
        Vector2 Pixel(float x,float z)=>new(x/S+765,480-z/S);
        var hs=new float[257,257];var paints=new float[256,256,4];
        for(int z=0;z<257;z++)
            for(int x=0;x<257;x++)
            {
                float wx=left+x/256f*82,wz=south+z/256f*91;
                var p=Pixel(wx,wz);
                float exterior=Mathf.Clamp01(Mathf.Max(Mathf.Abs(wx)-25,Mathf.Abs(wz)-34)*.33f);
                float n=Mathf.PerlinNoise(wx*.14f+7,wz*.14f+18);
                hs[z,x]=(.145f+exterior*(.035f+.38f*n))/3;
                if(x==256||z==256)continue;
                float fine=Mathf.PerlinNoise(wx*.21f+33,wz*.26f+18);
                float broad=Mathf.PerlinNoise(wx*.089f+31,wz*.093f+54);
                float baseP=p.y>650?.16f:p.y>590?.53f:p.y>350?.67f:.58f;
                float stoneW=(1-exterior)*Mathf.Clamp01(baseP+(fine-.5f)*.65f+(broad-.5f)*.25f);
                float mud=(1-stoneW)*Mathf.SmoothStep(.02f,.65f,Mathf.Clamp01((fine-.52f)*2.1f));
                float grass=(1-stoneW-mud)*Mathf.Max(exterior*.96f,Mathf.Clamp01((broad-.65f)*1.1f));
                paints[z,x,0]=stoneW;paints[z,x,1]=1-stoneW-mud-grass;paints[z,x,2]=mud;paints[z,x,3]=grass;
            }
        data.SetHeights(0,0,hs);data.SetAlphamaps(0,0,paints);
        EditorUtility.SetDirty(data);
        var g=Terrain.CreateTerrainGameObject(data);
        g.name="Outpost courtyard · terrain paint and detail layers";
        g.transform.SetParent(root,false);g.transform.position=new Vector3(left,-.146f,south);
        g.isStatic=true;
        var t=g.GetComponent<Terrain>();
        t.materialTemplate=Keep(new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit")){name="Border Terrain URP"},
            Home+"/Materials/Border Terrain URP.mat");
        t.drawInstanced=true;t.heightmapPixelError=5;t.basemapDistance=42;
        t.detailObjectDistance=25;t.detailObjectDensity=.65f;
        t.shadowCastingMode=ShadowCastingMode.Off;
        return t;
    }
    static void ConfigureGuard(BTWGuardPatrol guard,int i,Transform actors,Transform nav,BTWPlayerController player,BTWObjectiveState goals,BTWSceneAudio sound,Terrain terrain)
    {
        guard.name=GuardNames[i];guard.transform.SetParent(actors,true);
        guard.player=player;guard.objectives=goals;
        guard.sightDistance=new[]{8.6f,10.5f,10.1f,9.5f}[i];
        guard.fieldOfView=new[]{68,74,73,73}[i];
        guard.detectionSeconds=new[]{3.05f,2.9f,3.05f,2.85f}[i];
        guard.patrolSpeed=new[]{1.05f,1.14f,.97f,1.09f}[i];
        var circuit=Circuits[i];var root=Group(guard.name+" waypoints",nav);
        guard.waypoints=circuit.Select((v,k)=>
        {
            var t=Group($"Stop {k+1:00}",root);t.position=P(v.x,v.y);return t;
        }).ToArray();
        guard.transform.SetPositionAndRotation(guard.waypoints[0].position,
            Quaternion.LookRotation(guard.waypoints[1].position-guard.waypoints[0].position));
        guard.GetComponent<NavMeshAgent>().enabled=false;
        Foot(guard.GetComponent<BTWFootstepAudio>(),sound,terrain);
        guard.GetComponent<BTWGuardAudio>().sceneAudio=sound;
    }
    static void BakeNavigation(Transform nav)
    {
        var surface=Group("Ground patrol NavMesh · physical collider bake",nav).gameObject.AddComponent<NavMeshSurface>();
        surface.useGeometry=NavMeshCollectGeometry.PhysicsColliders;
        surface.collectObjects=CollectObjects.Volume;
        surface.center=new Vector3(0,1.0f,0);
        surface.size=new Vector3(48.4f,4.2f,58f);
        surface.overrideVoxelSize=true;surface.voxelSize=.095f;surface.minRegionArea=1.5f;
        foreach(var t in new[]{new Vector2(-26,0),new Vector2(26,0)})
        {
            var cut=Group("Off-map sides excluded from patrols",nav).gameObject.AddComponent<NavMeshModifierVolume>();
            cut.transform.position=new Vector3(t.x,1.2f,t.y);cut.size=new Vector3(5,4,68);cut.area=1;
        }
        var upper=Group("Roof and canopy heights excluded",nav).gameObject.AddComponent<NavMeshModifierVolume>();
        upper.transform.position=new Vector3(0,3.44f,0);upper.size=new Vector3(54,6.20f,64);upper.area=1;
        Physics.SyncTransforms();
        surface.BuildNavMesh();
        var baked=surface.navMeshData;baked.name="Border Outpost ground navigation";
        surface.RemoveData();
        surface.navMeshData=Keep(baked,Home+"/Navigation/Border Outpost NavMesh.asset");
        surface.AddData();
    }
    static void Mark(string name,Transform parent,Vector3 point,Vector3 size,BorderProgression progress,bool exit)
    {
        var t=Group(name,parent);t.position=point;
        Solid(t,Vector3.zero,size).isTrigger=true;
        var rb=t.gameObject.AddComponent<Rigidbody>();rb.isKinematic=true;rb.useGravity=false;
        var marker=t.gameObject.AddComponent<BorderCheckpoint>();marker.progression=progress;marker.exit=exit;
    }
    static void Action(string text,Transform parent,Vector3 p,Vector3 size,BTWObjectiveState goals,BTWInteractable.InteractionKind kind)
    {
        var t=Group(text+" interaction volume",parent);t.position=p;
        Solid(t,Vector3.zero,size).isTrigger=true;
        var target=t.gameObject.AddComponent<BTWInteractable>();target.objectives=goals;target.kind=kind;target.prompt=text;
    }
}


