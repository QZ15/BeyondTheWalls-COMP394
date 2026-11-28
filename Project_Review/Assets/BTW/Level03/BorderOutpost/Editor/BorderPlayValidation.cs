using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BTW;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object=UnityEngine.Object;

[InitializeOnLoad]
internal static partial class BorderOutpostBuilder
{
    const string Flag="BTW.BorderOutpost.PlayTest";
    static Keyboard keys;
    static Mouse mouse;
    static IEnumerator running;
    static readonly List<string> play=new();
    static int frame;
    static float maxRisk;
    static string PlayPath=>Path.Combine(Output,"Border Outpost Play Mode.txt");
    static BorderOutpostBuilder()
    {
        EditorApplication.playModeStateChanged+=state=>
        {
            if(state==PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Flag,false))
            {
                SessionState.EraseBool(Flag);
                keys=InputSystem.AddDevice<Keyboard>();mouse=InputSystem.AddDevice<Mouse>();
                play.Clear();maxRisk=0;frame=-1;running=Walkthrough();
                EditorApplication.update+=AdvancePlay;
            }
            if(state==PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Flag+".quit",false))
            {
                SessionState.EraseBool(Flag+".quit");
                EditorApplication.Exit(SessionState.GetInt(Flag+".status",1));
            }
        };
    }
    [MenuItem("Beyond The Walls/Border Outpost/Validate in Play Mode")]
    public static void ValidatePlay()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)return;
        if(!Application.isBatchMode&&!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
        Directory.CreateDirectory(Output);
        EditorSceneManager.OpenScene(BTWCampaignValidation.Requested ? BTWCampaignBuild.Scenes[3] : Level,OpenSceneMode.Single);
        SessionState.SetBool(Flag,true);
        SessionState.SetBool(Flag+".quit",Application.isBatchMode||Environment.GetCommandLineArgs().Contains("-btw-quit-test"));
        FocusGame();
        EditorApplication.isPlaying=true;
    }
    static void FocusGame()
    {
        if(Application.isBatchMode)return;
        var v=typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
        if(v!=null)EditorWindow.GetWindow(v).Focus();
    }
    static void AdvancePlay()
    {
        if(frame==Time.frameCount)return;
        frame=Time.frameCount;
        try { if(running.MoveNext()) return; }
        catch(Exception x)
        {
            if(play.Count==0||!play.Last().StartsWith("FAIL",StringComparison.Ordinal))play.Add("FAIL "+x.Message);
            Debug.LogException(x);
        }
        EditorApplication.update-=AdvancePlay;
        InputSystem.RemoveDevice(keys);InputSystem.RemoveDevice(mouse);Time.timeScale=1;
        int failures=play.Count(s=>s.StartsWith("FAIL",StringComparison.Ordinal));
        play.Add($"{play.Count(s=>s.StartsWith("PASS",StringComparison.Ordinal))} passed; {failures} failed. Peak suspicion {maxRisk:F2}.");
        File.WriteAllLines(PlayPath,play);
        SessionState.SetInt(Flag+".status",failures==0?0:1);
        if (BTWCampaignValidation.Requested) BTWCampaignValidation.Finish(play);
        EditorApplication.isPlaying=false;
    }
    static void Expect(bool pass,string detail)
    {
        play.Add((pass?"PASS ":"FAIL ")+detail);
        File.WriteAllLines(PlayPath,play);
        if(!pass)throw new InvalidOperationException(detail);
    }
    static IEnumerable Frames(int n){for(int i=0;i<n;i++)yield return null;}
    static Vector3 Delta(Vector3 a,Vector3 b){var d=b-a;d.y=0;return d;}
    static IEnumerator Walkthrough()
    {
        var progress=Object.FindFirstObjectByType<BorderProgression>();
        var goals=progress.objectives;
        var player=goals.player;
        var ray=player.GetComponent<BTWInteractor>();
        var sound=Object.FindFirstObjectByType<BTWSceneAudio>();
        var guards=Object.FindObjectsByType<BTWGuardPatrol>(FindObjectsSortMode.None).OrderBy(g=>g.name).ToArray();
        var guardOrigins=guards.Select(g=>g.transform.position).ToArray();
        var distances=new float[guards.Length];
        var actions=Object.FindObjectsByType<BTWInteractable>(FindObjectsSortMode.None).Where(item=>!item.IsFieldSupply).ToDictionary(item=>item.kind);
        var alarm=actions[BTWInteractable.InteractionKind.BorderAlarm];
        var gate=actions[BTWInteractable.InteractionKind.BorderGate];
        var closedWest=progress.gate.westLeaf.localPosition;
        foreach(var f in Frames(12))yield return f;
        Expect(Delta(Spawn,player.transform.position).magnitude<.15f && player.GetComponentInChildren<Animator>().avatar.isValid &&
            player.GetComponent<BTWShoulderCamera>(),"Initial spawn, existing courier rig, controller and shoulder camera.");
        Expect(guards.All(x=>x.GetComponent<NavMeshAgent>().isOnNavMesh && x.GetComponentInChildren<Animator>().avatar.isValid),
            "All four animated R3 guards initialized on the baked NavMesh.");
        Expect(progress.Current==BorderProgression.Step.Infiltrate && !progress.gate.IsOpen,"Fresh run starts with the gate closed.");
        alarm.Interact();gate.Interact();
        Expect(!alarm.Used&&!gate.Used&&!progress.gate.IsOpening&&!goals.TryEscape(BorderProgression.Route),
            "Alarm, gate and escape all reject requests before Entry Yard.");
        FocusGame();
        BTWPlayerController.SetCursorCaptured(true);
        foreach(var f in Frames(10))yield return f;
        Expect(Cursor.lockState==CursorLockMode.Locked,"Play Mode accepted captured keyboard and mouse.");
        Expect(sound.Ready&&sound.ambientLoops.All(x=>x.isPlaying),"Outpost ambient loops and inherited audio manager initialized.");
        Time.timeScale=2;
        foreach(var f in Travel(player,goals,false,(705,830),(693,796)))yield return f;
        Expect(progress.Current==BorderProgression.Step.Alarm,"Walking through the southern entrance fires the physical Entry Yard checkpoint.");
        Expect(!goals.TryEscape(BorderProgression.Route),"Entering the yard does not unlock the exit.");
        foreach(var f in Frames(8))yield return f;
        Live("04 Entry Yard gameplay",player,P(681,670,1.6f));
        foreach(var f in Travel(player,goals,true,(687,765),(688,711),(723,653),(752,625),(747,597)))
        {
            for(int n=0;n<guards.Length;n++)
                distances[n]=Mathf.Max(distances[n],Delta(guardOrigins[n],guards[n].transform.position).magnitude);
            yield return f;
        }
        Expect(player.Crouched,"Crouch remains responsive in the narrow receiving dogleg.");
        Expect(distances.All(d=>d>1),"All four guards moved more than 1 m during the yard crossing: "+
            string.Join(", ",guards.Select((g,n)=>g.name+" "+distances[n].ToString("F1")+" m"))+".");
        foreach(var f in Frames(8))yield return f;
        var cameraClear=Physics.OverlapSphere(player.playerCamera.transform.position,.10f,player.collisionMask,QueryTriggerInteraction.Ignore)
            .All(c=>c.transform.IsChildOf(player.transform));
        Expect(cameraClear,"The shoulder camera is clear of solid geometry at the receiving dogleg.");
        Live("14 Narrow chokepoint player camera",player,P(757,550,1.35f));
        foreach(var f in Travel(player,goals,true,(752,558),(712,531),(674,520),(663,491),(662,438),(671,412),(689,415),(697,407)))yield return f;
        gate.Interact();
        Expect(!gate.Used&&!progress.gate.IsOpening,"Gate mechanism remains locked during the alarm objective.");
        foreach(var f in Frames(8))yield return f;
        Live("07 Control Tower gameplay",player,AlarmEye+Vector3.up*1.3f);
        if (!BTWCampaignValidation.Requested) Capture(Shot("08 Guard patrol and searchlights live"),P(902,539,9.9f),P(720,336,2.9f),11.6f);
        foreach(var f in Interact(player,ray,alarm))yield return f;
        Expect(alarm.Used&&progress.Current==BorderProgression.Step.Gate&&!progress.alarmBeacon.activeInHierarchy &&
            progress.alarmFloods.All(l=>!l.isActiveAndEnabled)&&!progress.machinery.isPlaying,
            "E disables the alarm and feedback sources, unlocks the gate stage, and advances the HUD.");
        Expect(!goals.TryEscape(BorderProgression.Route),"Disabling the alarm alone cannot complete the level.");
        foreach(var f in Travel(player,goals,true,(680,407),(680,376),(687,351),(718,335),(765,336)))yield return f;

        // The narrow signal passage has a view onto the upper patrol. Wait for the
        // guard to head toward the far bay before coming around the tower.
        var signal=guards.Single(x=>x.name=="Signal passage patrol");
        float waitUntil=Time.time+26;
        while(signal.transform.position.z<P(0,291).z && Time.time<waitUntil && !goals.CaughtState)yield return null;
        Expect(!goals.CaughtState&&signal.transform.position.z>=P(0,291).z,"An unobstructed timing window opens at the signal passage.");
        foreach(var f in Travel(player,goals,true,(802,345),(814,323),(803,297),(780,271),(753,245),(755,204),(784,183),(823,170)))yield return f;
        foreach(var f in Frames(8))yield return f;
        Live("10 Gatehouse gameplay",player,P(800,112,2.03f));
        foreach(var f in Interact(player,ray,gate))yield return f;
        Expect(gate.Used&&progress.Current==BorderProgression.Step.Leave&&progress.gate.IsOpening&&
            !goals.TryEscape(BorderProgression.Route),"E starts physical gate travel; escape is unavailable during opening.");
        float opens=Time.time+4;
        while(!progress.gate.IsOpen&&Time.time<opens)yield return null;
        Expect(progress.gate.IsOpen&&Delta(closedWest,progress.gate.westLeaf.localPosition).magnitude>4f,
            "The reinforced leaves move fully into their side pockets.");
        Live("11 Exit open gameplay",player,P(784,93,1.5f));
        foreach(var f in Travel(player,goals,true,true,(797,149),(786,120),(786,95),(786,61)))yield return f;
        Expect(goals.Escaped&&goals.EscapeRoute==BorderProgression.Route&&player.ControlsLocked,
            "The physical north-road trigger completes the game and locks movement.");
        if (player.CampaignControls) goals.Restart();
        else InputSystem.QueueStateEvent(keys,new KeyboardState(Key.R));
        foreach(var f in Frames(32))yield return f;
        InputSystem.QueueStateEvent(keys,new KeyboardState());
        var fresh=Object.FindFirstObjectByType<BorderProgression>();
        Expect(fresh&&fresh!=progress&&fresh.Current==BorderProgression.Step.Infiltrate&&
            !fresh.gate.IsOpen&&fresh.alarmBeacon.activeInHierarchy&&
            Delta(Spawn,fresh.objectives.player.transform.position).magnitude<.16f,
            "Retry restores the spawn, locked gate, alarm indicator and all objective state.");
    }
    static IEnumerable Travel(BTWPlayerController player,BTWObjectiveState goals,bool crouch,params (float x,float y)[] path)
        =>Travel(player,goals,crouch,false,path);
    static IEnumerable Travel(BTWPlayerController player,BTWObjectiveState goals,bool crouch,bool allowWin,params (float x,float y)[] path)
    {
        InputSystem.QueueStateEvent(keys,crouch?new KeyboardState(Key.W,Key.LeftCtrl):new KeyboardState(Key.W));
        foreach(var (x,y) in path)
        {
            Vector3 target=P(x,y);
            float deadline=Time.time+13;
            while(Delta(player.transform.position,target).magnitude>.19f&&Time.time<deadline&&!player.ControlsLocked)
            {
                player.transform.rotation=Quaternion.LookRotation(Delta(player.transform.position,target));
                maxRisk=Mathf.Max(maxRisk,goals.CurrentRisk);
                yield return null;
            }
            if(allowWin&&goals.Escaped)break;
            Expect(!goals.CaughtState&&Delta(player.transform.position,target).magnitude<.22f,
                $"Courier walked to reference ({x:F0},{y:F0}), world {player.transform.position:F2}, suspicion {goals.CurrentRisk:F2}.");
        }
        InputSystem.QueueStateEvent(keys,crouch?new KeyboardState(Key.LeftCtrl):new KeyboardState());
        yield return null;
    }
    static IEnumerable Interact(BTWPlayerController player,BTWInteractor ray,BTWInteractable target)
    {
        var centre=target.GetComponent<BoxCollider>().bounds.center;
        player.transform.rotation=Quaternion.LookRotation(Delta(player.transform.position,centre));
        foreach(var f in Frames(5))yield return f;
        for(int n=0;n<16&&ray.Current!=target;n++)
        {
            Vector3 angles=Quaternion.LookRotation(centre-player.playerCamera.transform.position).eulerAngles;
            float yaw=Mathf.DeltaAngle(player.transform.eulerAngles.y,angles.y);
            float pitch=Mathf.DeltaAngle(player.cameraPivot.localEulerAngles.x,angles.x);
            InputSystem.QueueDeltaStateEvent(mouse.delta,new Vector2(yaw,-pitch)/player.mouseSensitivity);
            foreach(var f in Frames(7))yield return f;
        }
        Expect(ray.Current==target,"The live shoulder-camera ray selected "+target.name+".");
        InputSystem.QueueStateEvent(keys,new KeyboardState(Key.E,Key.LeftCtrl));
        foreach(var f in Frames(4))yield return f;
        InputSystem.QueueStateEvent(keys,new KeyboardState(Key.LeftCtrl));
        yield return null;
    }
    static void Live(string name,BTWPlayerController player,Vector3 aim)
    {
        if (BTWCampaignValidation.Requested) return;
        var camera=player.playerCamera;
        Capture(Shot(name),camera.transform.position,aim);
    }
}
