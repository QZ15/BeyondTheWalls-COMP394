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
internal static class BTWCampaignValidation
{
    public static bool Requested => Environment.GetCommandLineArgs().Contains("-btw-r4");
    static string Review => Environment.GetEnvironmentVariable("BTW_R4_REVIEW") ?? "Logs";
    const string SaveKey = "BTW.campaign.v1";
    static BTWCampaignValidation()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool("BTW.R4.done",false))
            {
                SessionState.EraseBool("BTW.R4.done");
                EditorApplication.Exit(SessionState.GetInt("BTW.R4.exit",1));
            }
        };
    }

    public static void Run()
    {
        if (!Requested) throw new ArgumentException("Specify -btw-r4 and BTW_R4_CHAPTER=1, 2 or 3.");
        Directory.CreateDirectory(Review);
        SessionState.SetString("BTW.R4.previous",PlayerPrefs.GetString(SaveKey,""));
        int chapter = int.Parse(Environment.GetEnvironmentVariable("BTW_R4_CHAPTER") ?? "1");
        if (chapter == 2) { ForestRoadBuilder.ValidatePlay(); return; }
        if (chapter == 3) { BorderOutpostBuilder.ValidatePlay(); return; }
        EditorSceneManager.OpenScene(BTWCampaignBuild.Scenes[1]);
        var view = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
        if(view != null && !Application.isBatchMode) EditorWindow.GetWindow(view).Focus();
        OccupiedVillagePlayModeSmoke.StartPlaySmoke();
    }

    public static void Finish(List<string> results)
    {
        var previous = SessionState.GetString("BTW.R4.previous","");
        if (previous == "") PlayerPrefs.DeleteKey(SaveKey); else PlayerPrefs.SetString(SaveKey,previous);
        PlayerPrefs.Save();
        File.WriteAllLines(Path.Combine(Review,"chapter-"+Environment.GetEnvironmentVariable("BTW_R4_CHAPTER")+".txt"),results);
        SessionState.SetInt("BTW.R4.exit",results.Any(line=>line.StartsWith("FAIL")) ? 1 : 0);
        SessionState.SetBool("BTW.R4.done",true);
    }

    public static IEnumerable FieldSystems(BTWPlayerController player,BTWObjectiveState objectives,
        Keyboard keyboard,Mouse mouse,Action<bool,string> check)
    {
        var kit = player.GetComponent<BTWFieldKit>();
        var controller = player.GetComponent<CharacterController>();
        var interact = player.GetComponent<BTWInteractor>();
        var origin = player.transform.position;
        var orientation = player.transform.rotation;
        BTWPlayerController.SetCursorCaptured(true);
        for(int i=0;i<12;i++) yield return null;
        check(kit && kit.Stones == 0 && kit.Health == 1,"Fresh field inventory and health.");
        var stone = Object.FindObjectsByType<BTWInteractable>(FindObjectsSortMode.None)
            .Where(item=>item.kind==BTWInteractable.InteractionKind.Stone)
            .OrderBy(item=>(item.transform.position-origin).sqrMagnitude).First();
        Vector3 direction=Vector3.ProjectOnPlane(stone.transform.position-origin,Vector3.up);
        player.transform.rotation=Quaternion.LookRotation(direction);
        for(int i=0;i<8;i++) yield return null;
        check(interact.Current==stone,"Spawn stone accessible through the contextual interactor.");
        InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.E));
        for(int i=0;i<4;i++)yield return null;
        InputSystem.QueueStateEvent(keyboard,new KeyboardState());
        check(kit.Stones==1 && stone.Used,"E collected the stone once.");
        stone.Interact(); check(kit.Stones==1,"Repeated pickup gives no duplicate stone.");
        InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(MouseButton.Right));
        for(int i=0;i<5;i++)yield return null;
        check(player.IsAiming && !interact.Current,"Aiming hides unrelated interactions.");
        InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Escape));
        for(int i=0;i<4;i++)yield return null;
        check(Time.timeScale==0 && !player.IsAiming && player.ControlsLocked && Cursor.visible,"Pausing while aiming releases the cursor and freezes gameplay.");
        float frozen=Time.time;
        InputSystem.QueueStateEvent(keyboard,new KeyboardState());
        InputSystem.QueueStateEvent(mouse,new MouseState());
        for(int i=0;i<5;i++)yield return null;
        check(Mathf.Approximately(frozen,Time.time),"Scaled simulation time remains frozen.");
        InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Escape));
        for(int i=0;i<4;i++)yield return null;
        InputSystem.QueueStateEvent(keyboard,new KeyboardState());
        check(Time.timeScale>0 && !player.ControlsLocked && Cursor.lockState==CursorLockMode.Locked,"Resume restores gameplay input.");
        if (Time.timeScale<=0) throw new InvalidOperationException("Resume did not release the paused simulation.");
        InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(MouseButton.Right));
        for(int i=0;i<6;i++)yield return null;
        bool clearance=kit.ClearRelease;
        InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(MouseButton.Right).WithButton(MouseButton.Left));
        bool projectile=false;
        float deadline=Time.time+1;
        while(Time.time<deadline) { projectile |= Object.FindFirstObjectByType<BTWThrownStone>()!=null; yield return null; }
        InputSystem.QueueStateEvent(mouse,new MouseState());
        check(clearance && kit.Stones==0 && projectile,"Aim + throw releases one physical projectile.");
        var guards=Object.FindObjectsByType<BTWGuardPatrol>(FindObjectsSortMode.None);
        var guard=guards.OrderByDescending(g=>(g.transform.position-origin).sqrMagnitude).First();
        Vector3 point=guard.transform.position+guard.transform.right*.6f;
        check(!guard.InvestigateSound(point+Vector3.right*100),"Distant noise is ignored.");
        var spare = Object.FindObjectsByType<BTWInteractable>(FindObjectsSortMode.None)
            .First(item=>item.kind==BTWInteractable.InteractionKind.Stone && !item.Used);
        spare.Interact();
        // Place the courier on the same baked route behind the guard for a reproducible hearing test.
        Vector3 behind=guard.transform.position-guard.transform.forward*3;
        if (!NavMesh.SamplePosition(behind,out var stand,2.5f,NavMesh.AllAreas))
            throw new InvalidOperationException("No navigable position for the hearing fixture");
        player.Teleport(stand.position+Vector3.up*.05f);
        Vector3 aim=guard.transform.position+guard.transform.right*1.6f;
        player.transform.rotation=Quaternion.LookRotation(Vector3.ProjectOnPlane(aim-player.transform.position,Vector3.up));
        InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.LeftCtrl));
        InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(MouseButton.Right));
        for(int i=0;i<10;i++)yield return null;
        Vector3 angles=Quaternion.LookRotation(aim-player.playerCamera.transform.position).eulerAngles;
        float pitch=Mathf.DeltaAngle(player.cameraPivot.localEulerAngles.x,angles.x);
        InputSystem.QueueDeltaStateEvent(mouse.delta,new Vector2(0,-pitch/player.mouseSensitivity));
        for(int i=0;i<10;i++)yield return null;
        Vector3 predicted=kit.Landing;
        InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(MouseButton.Right).WithButton(MouseButton.Left));
        deadline=Time.time+3;
        bool heard=false,searchSeen=false, cooldown=false;
        while(Time.time<deadline)
        {
            if(guard.State==BTWGuardPatrol.Behaviour.Investigating)
            {
                heard=true;
                if(!cooldown) cooldown=!guard.InvestigateSound(guard.LastKnownPosition+Vector3.right*.25f);
            }
            searchSeen |= guard.State==BTWGuardPatrol.Behaviour.Searching;
            if(heard)break;
            yield return null;
        }
        check(kit.Stones==0 && heard && (guard.LastKnownPosition-predicted).magnitude<2,
            $"A courier-thrown stone initiated local investigation at the predicted landing area. Predicted {predicted:F2}, heard {guard.LastKnownPosition:F2}.");
        check(cooldown,"A repeated disturbance during the hearing cooldown cannot immediately redirect the guard.");
        if(heard)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(Review,"guard-investigation.png"));
            yield return null; yield return null;
        }
        InputSystem.QueueStateEvent(mouse,new MouseState());
        InputSystem.QueueStateEvent(keyboard,new KeyboardState());
        player.Teleport(origin);player.transform.rotation=orientation;
        deadline=Time.time+15; bool searched=searchSeen;
        while(Time.time<deadline && guard.State!=BTWGuardPatrol.Behaviour.Patrol)
        { searched |= guard.State==BTWGuardPatrol.Behaviour.Searching; yield return null; }
        check(searched && guard.State==BTWGuardPatrol.Behaviour.Patrol,"Investigation, finite search and patrol return.");
        var rotation=guard.transform.rotation;
        bool occlusionTested=false;
        foreach(float yaw in new[]{0f,60f,120f,180f,240f,300f})
        {
            guard.transform.rotation=Quaternion.Euler(0,yaw,0);
            player.Teleport(guard.transform.position+guard.transform.forward*2.5f+Vector3.up*.02f);
            Physics.SyncTransforms();
            if(!guard.HasLineOfSight())continue;
            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.SetPositionAndRotation((player.EyePosition+guard.transform.position+Vector3.up*guard.guardEyeHeight)*.5f,
                guard.transform.rotation);
            wall.transform.localScale=new Vector3(2,2,.24f);Physics.SyncTransforms();
            occlusionTested=!guard.HasLineOfSight();Object.Destroy(wall);break;
        }
        check(occlusionTested,"An opaque intervening collider blocks confirmed sight.");
        guard.transform.rotation=rotation;player.Teleport(origin);Physics.SyncTransforms();
        InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.LeftCtrl));
        deadline=Time.time+.30f;while(Time.time<deadline)yield return null;
        var ceiling=GameObject.CreatePrimitive(PrimitiveType.Cube);
        ceiling.transform.localScale=new Vector3(1,.12f,1);
        ceiling.transform.position=player.transform.position+Vector3.up*(player.crouchingHeight+.16f);
        Physics.SyncTransforms();
        InputSystem.QueueStateEvent(keyboard,new KeyboardState());
        deadline=Time.time+.3f;while(Time.time<deadline)yield return null;
        check(player.Crouched && controller.height < player.standingHeight-.1f,"Blocked overhead clearance keeps the physical capsule crouched.");
        Object.Destroy(ceiling);
        deadline=Time.time+.4f;while(Time.time<deadline)yield return null;
        check(!player.Crouched && Mathf.Abs(controller.height-player.standingHeight)<.01f,"Clear overhead space restores the stance.");
        var platform=GameObject.CreatePrimitive(PrimitiveType.Cube);
        platform.transform.position=origin+Vector3.up*50+orientation*Vector3.forward*16;
        platform.transform.rotation=orientation;
        platform.transform.localScale=new Vector3(5,.2f,45);
        player.Teleport(origin+Vector3.up*50.15f);player.transform.rotation=orientation;
        InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.W,Key.LeftShift));
        bool sprinted=false, exhausted=false;
        deadline=Time.time+8;
        while(Time.time<deadline)
        {
            sprinted|=player.IsSprinting;
            if(sprinted && !player.IsSprinting && player.Stamina<.02f){exhausted=true;break;}
            yield return null;
        }
        check(exhausted,"Sustained sprint depletes stamina and forces a walk.");
        deadline=Time.time+.35f;bool oscillated=false;
        while(Time.time<deadline){oscillated |=player.IsSprinting;yield return null;}
        check(!oscillated,"Exhaustion hysteresis prevents immediate sprint cycling.");
        InputSystem.QueueStateEvent(keyboard,new KeyboardState());
        for(int i=0;i<15;i++) yield return null;
        var field=Object.FindObjectsByType<BTWInteractable>(FindObjectsSortMode.None);
        field.First(i=>i.kind==BTWInteractable.InteractionKind.Water).Interact();
        check(player.Stamina==1,"A water pickup restores stamina to its cap.");
        kit.Hurt(.32f);var food=field.First(i=>i.kind==BTWInteractable.InteractionKind.Food);food.Interact();
        check(food.Used && kit.Health==1,"Food restores lost health to its cap.");
        for(int i=0;i<kit.capacity+1;i++)
        {
            var sample=new GameObject("Capacity fixture").AddComponent<BTWInteractable>();
            sample.kind=BTWInteractable.InteractionKind.Stone;sample.objectives=objectives;sample.Interact();
            if(i==kit.capacity)check(!sample.Used && kit.Stones==kit.capacity,"A full pouch leaves the extra rock collectable.");
            Object.Destroy(sample.gameObject);
        }
        Object.Destroy(platform);
        var config=BTWCampaignConfig.Current;
        check(config.easy.detection<config.medium.detection && config.medium.detection<config.hard.detection &&
            config.easy.extraSupplies>config.hard.extraSupplies,"All three configured difficulty profiles differ.");
        player.Teleport(origin);player.transform.rotation=orientation;
    }
}
