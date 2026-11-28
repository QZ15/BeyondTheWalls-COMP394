using System;
using System.IO;
using System.Linq;
using BTW;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

internal static partial class BorderOutpostBuilder
{
    static Transform Panel(string name,Transform p,Vector3 eye,float yaw,bool alarm)
    {
        var m=new Model();
        m.Prism(new Vector3(0,-.61f,.055f),new Vector3(.16f,1.06f,.18f),iron);
        m.Prism(new Vector3(0,-1.095f,.07f),new Vector3(.49f,.12f,.37f),stone);
        m.Prism(Vector3.zero,new Vector3(.46f,.56f,.24f),alarm?red:olive);
        m.Prism(new Vector3(0,0,-.128f),new Vector3(.39f,.47f,.047f),iron);
        m.Prism(new Vector3(-.09f,.10f,-.167f),new Vector3(.14f,.082f,.041f),alarm?red:glow);
        m.Prism(new Vector3(.096f,.08f,-.164f),new Vector3(.091f,.15f,.038f),olive);
        m.Prism(new Vector3(.11f,-.13f,-.177f),new Vector3(.118f,.070f,.063f),brass);
        for(int i=-2;i<=2;i++)
            m.Prism(new Vector3(i*.062f,-.12f,-.158f),new Vector3(.018f,.087f,.025f),oak);
        return m.Place(name,p,eye,Quaternion.Euler(0,yaw,0));
    }

    static void Lamp(Transform lights,Transform place,string name,Vector3 position,float intensity,float reach)
    {
        var housing=new Model();
        housing.Prism(new Vector3(0,0,0),new Vector3(.21f,.29f,.20f),glow);
        housing.Prism(new Vector3(0,.16f,0),new Vector3(.30f,.095f,.29f),iron);
        housing.Prism(new Vector3(0,-.163f,0),new Vector3(.26f,.049f,.25f),iron);
        foreach(int i in new[]{-1,1}) foreach(int j in new[]{-1,1})
            housing.Prism(new Vector3(i*.108f,0,j*.103f),new Vector3(.023f,.30f,.023f),iron);
        housing.Place(name+" fixture",place,position).GetComponent<MeshRenderer>().shadowCastingMode=ShadowCastingMode.Off;
        var l=Group(name,lights).gameObject.AddComponent<Light>();
        l.transform.position=position+Vector3.down*.15f;
        l.color=new Color(1,.68f,.38f);l.intensity=intensity;l.range=reach;
        l.type=LightType.Point;l.shadows=LightShadows.None;
    }

    static Light Flood(Transform lights,Transform tower,string name,Vector3 origin,Vector3 target,float range)
    {
        var rot=Quaternion.LookRotation(target-origin);
        var barrel=new Model();
        barrel.Prism(new Vector3(0,0,-.13f),new Vector3(.57f,.49f,.62f),iron);
        barrel.Prism(new Vector3(0,0,.183f),new Vector3(.62f,.54f,.115f),olive);
        barrel.Prism(new Vector3(0,0,.252f),new Vector3(.46f,.39f,.041f),glow);
        barrel.Prism(new Vector3(0,-.30f,-.26f),new Vector3(.10f,.57f,.103f),iron);
        barrel.Place(name+" apparatus",tower,origin,rot);
        var l=Group(name,lights).gameObject.AddComponent<Light>();
        l.transform.SetPositionAndRotation(origin+rot*Vector3.forward*.28f,rot);
        l.type=LightType.Spot;
        l.range=range;l.spotAngle=36;l.innerSpotAngle=20;
        l.intensity=10.5f;l.color=new Color(1,.78f,.48f);l.shadows=LightShadows.None;
        var beamMaterial=AssetDatabase.LoadAssetAtPath<Material>(Home+"/Materials/Soft searchlight beam.mat");
        if(!beamMaterial)
            beamMaterial=Keep(new Material(Shader.Find("Beyond the Walls/Border Searchlight")){name="Soft searchlight beam"},
                Home+"/Materials/Soft searchlight beam.mat");
        var beam=new Model();
        float length=Vector3.Distance(origin,target)*.99f;
        for(int i=0;i<20;i++)
        {
            float a=i*Mathf.PI/10,b=(i+1)*Mathf.PI/10;
            Vector3 d=new(Mathf.Cos(a),Mathf.Sin(a),0),e=new(Mathf.Cos(b),Mathf.Sin(b),0);
            // Vertex UV x runs along the beam and encodes distance for the fade.
            beam.Face(beamMaterial,1/length,d*.19f,Vector3.forward*length+d*(length*.274f),
                Vector3.forward*length+e*(length*.274f),e*.19f);
        }
        var v=beam.Place(name+" beam",l.transform,l.transform.position,rot);
        v.gameObject.isStatic=false;
        var r=v.GetComponent<MeshRenderer>();
        r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
        return l;
    }

    static void Dress(Transform yard,Transform control,Transform north,Transform props,Transform lights)
    {
        var entryProps=Group("Receiving supplies and cargo",props);
        var middleProps=Group("Control yard cover and service equipment",props);
        var gateProps=Group("Gatehouse inspection freight",props);
        string crate=Source+"BTW_PROP_01_WoodenCrateA_Supply";
        string reinforced=Source+"BTW_PROP_02B_ReinforcedCrate_Worn";
        string barrel=Haven+"wooden_barrels_01_barrel01";
        string sand=Source+"BTW_PROP_46_Sandbags";
        Prop(Source+"BTW_PROP_32_TruckA_Cargo",entryProps,P(621,711,.015f),-14,.85f,true);
        foreach(var c in new[]{(609,780,12),(631,791,-4),(653,799,11),(844,800,3),(864,777,-9),(867,803,12),(628,641,10),(650,642,-5)})
            Prop(crate,entryProps,P(c.Item1,c.Item2,.025f),c.Item3,.86f,true);
        Prop(reinforced,entryProps,P(608,780,.75f),-12,.66f);
        Prop(reinforced,entryProps,P(865,801,.76f),4,.71f);
        Prop(barrel,entryProps,P(584,672,.01f),0,.9f,true);
        Prop(barrel,entryProps,P(593,661,.01f),80,.86f,true);
        Prop(sand,entryProps,P(794,744,.014f),88,.93f,true);
        Prop(sand,entryProps,P(885,711,.015f),0,.84f,true);
        Lamp(lights,yard,"Entrance check lantern",P(663,843,2.95f),4.3f,7.2f);
        Lamp(lights,yard,"Loading wing warm light",P(585,634,2.72f),3.9f,7.4f);
        Lamp(lights,yard,"Freight annex warm light",P(895,634,2.54f),3.7f,7.1f);
        Lamp(lights,yard,"First dogleg route light",P(719,586,2.29f),3.3f,5.6f);

        // Cover supports short local choices without introducing perimeter connections.
        foreach(var c in new[]{(608,516,-6),(614,534,10),(590,353,12),(607,395,5),(848,555,-3),(869,557,6),(918,474,12),(647,484,-8)})
            Prop(reinforced,middleProps,P(c.Item1,c.Item2,.012f),c.Item3,.87f,true);
        SupplyScreen(middleProps);
        Prop(crate,middleProps,P(638,448,.015f),-13,.9f,true);
        Prop(crate,middleProps,P(637,448,.76f),12,.76f);
        Prop(barrel,middleProps,P(696,394,.013f),50,1,true);
        Prop(barrel,middleProps,P(701,379,.015f),80,.78f,true);
        Lamp(lights,control,"West records window pool",P(605,429,2.82f),3.9f,7.7f);
        Lamp(lights,control,"Service yard lamp",P(900,420,2.33f),3.9f,8.2f);
        Lamp(lights,control,"Signal alley warm route light",P(781,331,2.18f),3.4f,6.4f);
        foreach(var c in new[]{(981,211,-3),(982,232,2),(900,271,10),(891,285,4),(695,233,-11),(845,176,8)})
            Prop(crate,gateProps,P(c.Item1,c.Item2,.01f),c.Item3,.83f,true);
        Prop(reinforced,gateProps,P(982,233,.69f),-6,.70f);
        Prop(sand,gateProps,P(858,242,.01f),24,.92f,true);
        Prop(barrel,gateProps,P(869,162,.01f),25,.91f,true);
        Lamp(lights,north,"Armoury inspection practical",P(974,248,2.58f),4.5f,8.2f);
        Lamp(lights,north,"Reserve yard practical",P(684,244,2.27f),3.35f,6.2f);
    }

    static void SupplyScreen(Transform root)
    {
        var m=new Model();
        float depth=4.78f;
        m.Prism(new Vector3(0,.82f,0),new Vector3(.88f,1.64f,depth),oak,.77f);
        for(int j=0;j<12;j++)
            m.Prism(new Vector3(-.46f,.82f,(j-5.5f)*.392f),new Vector3(.049f,1.61f,.358f),j%3==0?olive:oak);
        foreach(float z in new[]{-2.37f,-.80f,.80f,2.37f})
        {
            m.Prism(new Vector3(0,.91f,z),new Vector3(1.01f,1.82f,.124f),iron);
            m.Prism(new Vector3(0,.10f,z),new Vector3(1.22f,.20f,.31f),stone);
        }
        foreach(float y in new[]{.27f,1.47f})
            m.Prism(new Vector3(-.52f,y,0),new Vector3(.109f,.11f,depth),olive);
        m.Prism(new Vector3(0,1.69f,0),new Vector3(1.06f,.12f,depth+.09f),oak);
        var rack=m.Place("Tower logistics rack and crouch cover",root,P(696,455));
        Solid(rack,new Vector3(0,.87f,0),new Vector3(1.0f,1.74f,depth));
    }

    static AudioClip Audio(string clip)=>Asset<AudioClip>(R3+"/Audio/"+clip+".wav");
    static AudioSource Emitter(Transform root,string name,Vector3 point,AudioClip clip,float gain,float reach)
    {
        var s=Group(name,root).gameObject.AddComponent<AudioSource>();
        s.transform.position=point;s.clip=clip;s.volume=gain;s.loop=clip;s.playOnAwake=false;
        s.spatialBlend=reach>0?1:0;s.minDistance=1.8f;s.maxDistance=Mathf.Max(4,reach);s.dopplerLevel=0;
        s.rolloffMode=AudioRolloffMode.Logarithmic;return s;
    }
    static void Foot(BTWFootstepAudio step,BTWSceneAudio sound,Terrain terrain)
    {
        step.sound=sound;step.defaultSurface=BTWStepSurface.Stone;
        step.terrainSurfaces=terrain.terrainData.terrainLayers.Select((t,i)=>new BTWFootstepAudio.TerrainSurface
            {layer=t,surface=i==0?BTWStepSurface.Stone:BTWStepSurface.Dirt}).ToArray();
    }
    static void Sound(BTWSceneAudio sound,BorderProgression p,Transform root,Terrain terrain)
    {
        sound.name="Outpost ambience, cues and subtitles";
        sound.objectives=p.objectives;sound.power=null;sound.subtitles=true;
        sound.voice=Emitter(root,"Subtitles and optional voice",Vector3.zero,null,1,0);
        p.machinery=Emitter(root,"Alarm relay hum",P(750,394,1),Audio("Generator under load"),.4f,16);
        var towerCue=Emitter(root,"Alarm cutout at tower",AlarmEye,null,.80f,13);
        var gateCue=Emitter(root,"Gate motor latch",SwitchEye,null,.90f,15);
        var hudCue=Emitter(root,"Checkpoint and conclusion",Vector3.zero,null,.73f,0);
        sound.ambientLoops=new[]{Emitter(root,"Cold wind in the outpost",Vector3.zero,Audio("Night wind"),.31f,0),p.machinery,
            Emitter(root,"Far hedgerow beyond the gate",P(821,72,.48f),Audio("Hedgerow insects"),.33f,16),
            Emitter(root,"Canvas shifting beside cargo",P(598,703,1.2f),Audio("Camp canvas"),.24f,13)};
        BTWSceneAudio.Cue Cue(BTWObjectiveState.SceneMoment moment,AudioSource e,string clip,float gain)=>new()
            {moment=moment,source=e,clip=Audio(clip),gain=gain};
        sound.cues=new[]{
            Cue(BTWObjectiveState.SceneMoment.BorderEntered,hudCue,"Discovery",.34f),
            Cue(BTWObjectiveState.SceneMoment.BorderAlarmOff,towerCue,"Generator cutout",.9f),
            Cue(BTWObjectiveState.SceneMoment.BorderGateMoving,gateCue,"Gate latch",.87f),
            Cue(BTWObjectiveState.SceneMoment.Escaped,hudCue,"Gate cleared",.79f)};
        var dialogue=ScriptableObject.CreateInstance<BTWDialogueProfile>();
        dialogue.name="Border Outpost subtitles";
        BTWDialogueProfile.Line Line(BTWObjectiveState.SceneMoment moment,string text,int n)=>new()
            {cue=moment,subtitle=text,seconds=3.65f,priority=n,once=true};
        dialogue.lines=new[]{
            Line(BTWObjectiveState.SceneMoment.BorderEntered,"That tower controls the alarm.",1),
            Line(BTWObjectiveState.SceneMoment.NearbyDanger,"I should break their line of sight.",4),
            Line(BTWObjectiveState.SceneMoment.BorderAlarmOff,"The alarm is off. Now for the gate.",3),
            Line(BTWObjectiveState.SceneMoment.BorderGateMoving,"Almost there.",3),
            Line(BTWObjectiveState.SceneMoment.Escaped,"Now I can get help.",5)};
        sound.dialogue=Keep(dialogue,Home+"/Audio/Border Outpost Dialogue.asset");
    }
}

