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
using Object = UnityEngine.Object;

[InitializeOnLoad]
internal static partial class ForestRoadBuilder
{
    const string ValidationFlag = "BTW.ForestRoad.Validate";
    static Keyboard testKeyboard;
    static Mouse testMouse;
    static IEnumerator playRoute;
    static readonly List<string> assertions = new();
    static int testedFrame;

    static ForestRoadBuilder()
    {
        EditorApplication.playModeStateChanged+=state=>
        {
            if (state==PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(ValidationFlag,false))
            {
                SessionState.EraseBool(ValidationFlag);
                assertions.Clear();
                testKeyboard=InputSystem.AddDevice<Keyboard>();
                testMouse=InputSystem.AddDevice<Mouse>();
                testedFrame=-1;
                playRoute=ValidateRoute();
                EditorApplication.update+=AdvanceValidation;
            }
            if (state==PlayModeStateChange.EnteredEditMode && SessionState.GetBool(ValidationFlag+".quit",false))
            {
                SessionState.EraseBool(ValidationFlag+".quit");
                EditorApplication.Exit(SessionState.GetInt(ValidationFlag+".status",0));
            }
        };
    }

    [MenuItem("Beyond The Walls/Forest Road/Validate route in Play Mode")]
    public static void ValidatePlay()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        MakeFolders();
        EditorSceneManager.OpenScene(BTWCampaignValidation.Requested ? BTWCampaignBuild.Scenes[2] : Level,OpenSceneMode.Single);
        SessionState.SetBool(ValidationFlag,true);
        SessionState.SetBool(ValidationFlag+".quit",Application.isBatchMode ||
            Environment.GetCommandLineArgs().Contains("-btw-quit-test"));
        if (!Application.isBatchMode)
        {
            Type gameView=typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            if (gameView!=null) EditorWindow.GetWindow(gameView).Focus();
        }
        EditorApplication.isPlaying=true;
    }

    static void AdvanceValidation()
    {
        if (Time.frameCount==testedFrame) return;
        testedFrame=Time.frameCount;
        try
        {
            if (playRoute.MoveNext()) return;
        }
        catch (Exception ex)
        {
            if (assertions.Count==0 || !assertions.Last().StartsWith("FAIL",StringComparison.Ordinal))
                assertions.Add("FAIL "+ex.Message);
            Debug.LogException(ex);
        }
        EditorApplication.update-=AdvanceValidation;
        InputSystem.RemoveDevice(testKeyboard);
        InputSystem.RemoveDevice(testMouse);
        Time.timeScale=1;
        int failures=assertions.Count(a=>a.StartsWith("FAIL",StringComparison.Ordinal));
        assertions.Add($"{assertions.Count(a=>a.StartsWith("PASS",StringComparison.Ordinal))} passed; {failures} failed.");
        File.WriteAllLines(Path.Combine(Output,"Forest Play Mode.txt"),assertions);
        SessionState.SetInt(ValidationFlag+".status",failures==0 ? 0 : 1);
        if (BTWCampaignValidation.Requested) BTWCampaignValidation.Finish(assertions);
        EditorApplication.isPlaying=false;
    }

    static void Assert(bool pass,string description)
    {
        assertions.Add((pass?"PASS ":"FAIL ")+description);
        File.WriteAllLines(Path.Combine(Output,"Forest Play Mode.txt"),assertions);
        if (!pass) throw new InvalidOperationException(description);
    }

    static IEnumerator ValidateRoute()
    {
        var player=Object.FindFirstObjectByType<BTWPlayerController>();
        var interactor=player.GetComponent<BTWInteractor>();
        var objectives=Object.FindFirstObjectByType<BTWObjectiveState>();
        var scout=Object.FindFirstObjectByType<BTWGuardPatrol>();
        var nav=scout.GetComponent<NavMeshAgent>();
        var sound=Object.FindFirstObjectByType<BTWSceneAudio>();
        terrain=Object.FindFirstObjectByType<Terrain>();
        var targets=Object.FindObjectsByType<BTWInteractable>(FindObjectsSortMode.None).Where(item=>!item.IsFieldSupply).ToDictionary(item=>item.kind);
        var camp=targets[BTWInteractable.InteractionKind.ForestSupplies];
        var shelter=targets[BTWInteractable.InteractionKind.ForestRest];
        bool footstepsOnBridge=false;
        var deck=GameObject.Find("Continuous deck collider · wood").GetComponent<BoxCollider>();
        foreach (var frame in Wait(10)) yield return frame;
        Assert(player && interactor && player.GetComponent<BTWShoulderCamera>() && player.GetComponentInChildren<Animator>().avatar.isValid,
            "The benchmark player, Humanoid and shoulder camera initialized.");
        Assert(nav.isOnNavMesh,"The scout initialized on baked navigation.");
        var startGuard=scout.transform.position;
        float scoutTravel=0;
        Vector3 lastScout=startGuard;
        void SamplePatrol() { var pos=scout.transform.position; scoutTravel+=Vector3.Distance(pos,lastScout); lastScout=pos; }
        if (!Application.isBatchMode)
        {
            Type gameView=typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            if (gameView!=null) EditorWindow.GetWindow(gameView).Focus();
        }
        BTWPlayerController.SetCursorCaptured(true);
        foreach (var frame in Wait(6)) yield return frame;
        Assert(Cursor.lockState==CursorLockMode.Locked,"Unity accepted mouse capture.");
        Assert(sound.Ready && sound.ambientLoops.All(s=>s.isPlaying),"All seven ambient sources started after capture.");
        Assert(!objectives.TryEscape("Forest Road"),"The forest exit rejects an incomplete run.");
        shelter.Interact();
        Assert(!shelter.Used && objectives.CurrentForestStep==BTWObjectiveState.ForestStep.Scavenge,"Rest cannot skip either previous objective.");
        Assert(!objectives.CompleteForestStep(BTWObjectiveState.ForestStep.Cross),"The bridge objective cannot skip camp supplies.");

        Time.timeScale=2.6f;
        Vector2 starting=Flat(player.transform.position);
        foreach (var frame in Walk(player,new[]{new Vector2(-2.5f,-24.6f)},Key.LeftCtrl)) { SamplePatrol(); yield return frame; }
        Assert(Vector2.Distance(starting,Flat(player.transform.position))>1,"Crouch and WASD move the inherited controller.");
        foreach (var frame in Walk(player,new[]{new Vector2(-2.55f,-22.3f),new Vector2(-2.5f,-20.0f)},Key.LeftShift)) { SamplePatrol(); yield return frame; }
        Assert(player.Stamina<.98f,"Sprint drains the existing stamina meter.");
        Assert(scoutTravel>1f,$"Scout travelled {scoutTravel:F2} m on approach, net displacement {Vector3.Distance(startGuard,scout.transform.position):F2} m, state {scout.State}, path {nav.pathStatus}, destination {nav.destination}.");
        CapturePlaying("04 Camp gameplay",player,new Vector3(.4f,0,1));
        foreach (var frame in Walk(player,new[]{new Vector2(-1.65f,-17.6f),new Vector2(.8f,-16.30f),new Vector2(2.41f,-16.4f)})) yield return frame;
        foreach (var frame in Use(player,interactor,camp)) yield return frame;
        Assert(objectives.CurrentForestStep==BTWObjectiveState.ForestStep.Cross && !camp.collectedVisual.activeSelf,
            "E scavenged supplies through the camera ray, hid the pickup and advanced the HUD.");
        Assert(!objectives.TryEscape("Forest Road"),"Camp supplies alone do not unlock the exit.");
        foreach (var frame in Walk(player,new[]{new Vector2(-.65f,-15.4f),new Vector2(-.12f,-9.3f),new Vector2(0,-6.35f)})) yield return frame;

        // Wait at the southern approach until the scout has turned and gone east.
        InputSystem.QueueStateEvent(testKeyboard,new KeyboardState(Key.LeftCtrl));
        float timeout=Time.time+44;
        while (scout.transform.position.x<7.0f && Time.time<timeout && !objectives.CaughtState) yield return null;
        Assert(!objectives.CaughtState && scout.transform.position.x>=7.0f,"A usable patrol window opens while waiting at the bridge approach.");
        Vector3 beforeCross=player.transform.position;
        float crossingRisk=objectives.CurrentRisk;
        bool bridgePicture=false;
        foreach (var frame in Walk(player,new[]{new Vector2(0,-3.5f),new Vector2(0,0),new Vector2(0,3.4f),RiverArrival}))
        {
            if (Physics.Raycast(player.transform.position+Vector3.up*.18f,Vector3.down,out var hit,.48f,~0,QueryTriggerInteraction.Ignore)
                && hit.collider==deck) footstepsOnBridge=true;
            if (!bridgePicture && player.transform.position.z>-.75f)
            {
                CapturePlaying("07 Bridge gameplay",player,new Vector3(0,-.05f,1));
                bridgePicture=true;
            }
            crossingRisk=Mathf.Max(crossingRisk,objectives.CurrentRisk);
            yield return frame;
        }
        Assert(!objectives.CaughtState && objectives.CurrentForestStep==BTWObjectiveState.ForestStep.Rest
            && player.transform.position.z>beforeCross.z+10,$"The actual player crossed using the active scout window. Peak risk {crossingRisk:F2}.");
        Assert(footstepsOnBridge && deck.GetComponent<BTWSurfaceAudio>().surface==BTWStepSurface.Wood,
            "The inherited footstep ray intersects the bridge's wood surface override.");

        Assert(!objectives.TryEscape("Forest Road"),"The exit still requires shelter recovery after the crossing.");

        foreach (var frame in Walk(player,new[]{new Vector2(0,7.7f),new Vector2(.2f,10.0f),new Vector2(1.5f,12.65f),
            new Vector2(2.7f,13.64f),new Vector2(3.0f,15.26f)}))
            yield return frame;
        CapturePlaying("10 Shelter gameplay",player,new Vector3(.20f,.02f,1));
        foreach (var frame in Use(player,interactor,shelter)) yield return frame;
        Assert(objectives.CurrentForestStep==BTWObjectiveState.ForestStep.Leave && player.Stamina>.99f,
            "The shelter interaction restored stamina and unlocked the final objective.");
        foreach (var frame in Walk(player,new[]{new Vector2(4.8f,14.55f),new Vector2(7.2f,14.96f),new Vector2(10.75f,15.3f),
            new Vector2(13.25f,16.05f),new Vector2(15.70f,18.4f),new Vector2(18,19.55f),
            new Vector2(20,20.9f),new Vector2(21.15f,22.7f),Exit},allowEscape:true)) yield return frame;
        Assert(objectives.Escaped && objectives.EscapeRoute=="Forest Road" && player.ControlsLocked,
            $"The northeast exit completed all three steps and stopped the player. Caught={objectives.CaughtState}; position {player.transform.position:F2}.");

        if (player.CampaignControls) objectives.Restart();
        else InputSystem.QueueStateEvent(testKeyboard,new KeyboardState(Key.R));
        foreach (var frame in Wait(24)) yield return frame;
        var fresh=Object.FindFirstObjectByType<BTWObjectiveState>();
        Assert(fresh && fresh!=objectives && !fresh.Escaped && fresh.CurrentForestStep==BTWObjectiveState.ForestStep.Scavenge,
            "Retry reloads the forest and resets progression.");
        var restartedPlayer=fresh.player;
        var restartedScout=Object.FindFirstObjectByType<BTWGuardPatrol>();
        restartedPlayer.Teleport(new Vector3(-9,.37f,(LineZ(North,-9)+LineZ(South,-9))*.5f));
        Physics.SyncTransforms();
        foreach (var frame in Wait(12)) yield return frame;
        Assert(restartedPlayer.transform.position.z<-5.4f && restartedPlayer.transform.position.y>1.7f,
            "Entering the channel below the deck returns the player to the south landing.");
        restartedPlayer.Teleport(new Vector3(-.1f,BridgeDeck+.05f,2.32f));
        Physics.SyncTransforms();
        float observedUntil=Time.time+8;
        while (!fresh.CaughtState && Time.time<observedUntil) yield return null;
        Assert(restartedScout.Suspicion>.95f && fresh.CaughtState,
            "A player standing under the scout's gaze raises suspicion to capture in the same level.");
    }

    static Vector2 Flat(Vector3 point)=>new(point.x,point.z);

    static IEnumerable Walk(BTWPlayerController player,Vector2[] points,Key modifier=Key.None,bool allowEscape=false)
    {
        InputSystem.QueueStateEvent(testKeyboard,modifier==Key.None ? new KeyboardState(Key.W) : new KeyboardState(Key.W,modifier));
        foreach (var point in points)
        {
            float timeout=Time.time+18;
            while (Vector2.Distance(Flat(player.transform.position),point)>.19f && Time.time<timeout && !player.ControlsLocked)
            {
                Vector2 delta=point-Flat(player.transform.position);
                player.transform.rotation=Quaternion.LookRotation(new Vector3(delta.x,0,delta.y));
                yield return null;
            }
            if (allowEscape && player.ControlsLocked) break;
            if (modifier==Key.LeftCtrl) Assert(player.Crouched,"The controller was crouched during travel.");
            if (modifier==Key.LeftShift) Assert(player.IsSprinting,"The controller was sprinting during travel.");
            Assert(Vector2.Distance(Flat(player.transform.position),point)<=.22f,
                $"Controller reached {point:F2} at {player.transform.position:F2}.");
        }
        InputSystem.QueueStateEvent(testKeyboard,new KeyboardState());
        yield return null;
    }

    static IEnumerable Use(BTWPlayerController player,BTWInteractor interactor,BTWInteractable target)
    {
        var hit=target.GetComponent<BoxCollider>();
        Vector3 horizontal=hit.bounds.center-player.transform.position;
        horizontal.y=0;
        player.transform.rotation=Quaternion.LookRotation(horizontal);
        foreach (var frame in Wait(5)) yield return frame;
        for (int pass=0;pass<15 && interactor.Current!=target;pass++)
        {
            Vector3 euler=Quaternion.LookRotation(hit.bounds.center-player.playerCamera.transform.position).eulerAngles;
            float yaw=Mathf.DeltaAngle(player.transform.eulerAngles.y,euler.y);
            float pitch=Mathf.DeltaAngle(player.cameraPivot.localEulerAngles.x,euler.x);
            InputSystem.QueueDeltaStateEvent(testMouse.delta,new Vector2(yaw,-pitch)/player.mouseSensitivity);
            foreach (var frame in Wait(7)) yield return frame;
        }
        if (interactor.Current!=target)
        {
            Vector3 eye=player.EyePosition,point=hit.ClosestPoint(eye),delta=point-eye;
            var blockers=Physics.RaycastAll(eye,delta.normalized,delta.magnitude,interactor.interactionMask,QueryTriggerInteraction.Ignore);
            Debug.Log($"BTW_FOREST_TARGET eye={eye:F2} target={hit.bounds.center:F2} closest={point:F2} reach={delta.magnitude:F2} selected={interactor.Current} locked={player.ControlsLocked} blockers={string.Join(",",blockers.Select(b=>b.collider.name))}");
        }
        Assert(interactor.Current==target,"The shoulder camera selected "+target.name+" in reach.");
        InputSystem.QueueStateEvent(testKeyboard,new KeyboardState(Key.E));
        foreach (var frame in Wait(4)) yield return frame;
        InputSystem.QueueStateEvent(testKeyboard,new KeyboardState());
        yield return null;
        Assert(target.Used,"The E input used "+target.name+".");
    }

    static IEnumerable Wait(int frames)
    {
        for (int i=0;i<frames;i++) yield return null;
    }

    static void CapturePlaying(string name,BTWPlayerController player,Vector3 look)
    {
        if (BTWCampaignValidation.Requested) return;
        var camera=player.playerCamera;
        Capture(name,camera.transform.position,camera.transform.position+look.normalized*10);
    }
}
