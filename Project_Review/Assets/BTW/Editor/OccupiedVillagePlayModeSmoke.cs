using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BTW;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

[InitializeOnLoad]
internal static class OccupiedVillagePlayModeSmoke
{
    const string ScenePath = "Assets/BTW/Level01/OccupiedVillage/Scenes/BTW_Level1_TheOccupiedVillage.unity";
    const string RevisedScenePath = "Assets/BTW/Level01/OccupiedVillage/Scenes/BTW_Level1_Production_02.unity";
    const string ThirdScenePath = "Assets/BTW/Level01/OccupiedVillage/Scenes/BTW_Level1_Production_03.unity";
    const string Work = "Logs";
    static bool UsesHumanoidRigs => SceneManager.GetActiveScene().path is RevisedScenePath or ThirdScenePath;
    const float MetresPerPixel = 10f / 179f;

    static readonly Vector2[] MainRoute =
    {
        new(733, 893), new(733, 799), new(725, 772), new(702, 744), new(674, 725), new(590, 725), new(558, 705), new(558, 601),
        new(542, 578), new(512, 565), new(472, 553), new(456, 533), new(471, 501), new(503, 449), new(529, 422), new(562, 407),
        new(690, 411), new(724, 405), new(754, 385), new(889, 385), new(913, 378), new(928, 356), new(928, 255), new(943, 231),
        new(1008, 188), new(1124, 188), new(1154, 180), new(1179, 152), new(1190, 109), new(1190, 89), new(1190, 40)
    };

    static readonly Vector2[] FamilyTurn = { new(558, 641), new(507, 628), new(475, 637) };
    static readonly Vector2[] ClinicTurn = { new(567, 410), new(601, 381), new(598, 362) };
    static readonly Vector2[] PowerTurn = { new(927, 366), new(972, 381), new(1026, 402), new(1081, 414), new(1120, 421) };

    static Vector3 P(float x, float y, float height = 0) =>
        new((x - 766f) * MetresPerPixel, height, (515f - y) * MetresPerPixel);
    static Vector3 P(Vector2 point, float height = 0) => P(point.x, point.y, height);
    static Vector2 Map(float x, float z) => new(x / MetresPerPixel + 766, 515 - z / MetresPerPixel);
    const string TestFlag = "BTW.OccupiedVillage.PlaySmoke";
    static IEnumerator smoke;
    static readonly List<string> playResults = new();
    static Keyboard keyboard;
    static Mouse mouse;
    static int lastFrame;
    static float savedTimeScale;

    static OccupiedVillagePlayModeSmoke()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(TestFlag, false))
            {
                SessionState.EraseBool(TestFlag);
                playResults.Clear();
                savedTimeScale = Time.timeScale;
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse = InputSystem.AddDevice<Mouse>();
                smoke = PlaySmoke();
                lastFrame = -1;
                EditorApplication.update += ContinueSmoke;
            }
        };
    }

    [MenuItem("Beyond The Walls/Validate Occupied Village in Play Mode")]
    internal static void StartPlaySmoke()
    {
        string activeScenePath = SceneManager.GetActiveScene().path;
        if ((activeScenePath != ScenePath && activeScenePath != RevisedScenePath && activeScenePath != ThirdScenePath) || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Open the production scene in Edit Mode before running the smoke test.");
        SessionState.SetBool(TestFlag, true);
        EditorApplication.isPlaying = true;
    }

    static void ContinueSmoke()
    {
        if (Time.frameCount == lastFrame) return;
        lastFrame = Time.frameCount;
        try
        {
            if (smoke.MoveNext()) return;
        }
        catch (Exception error)
        {
            playResults.Add("FAIL " + error);
        }
        EditorApplication.update -= ContinueSmoke;
        if (keyboard != null) InputSystem.RemoveDevice(keyboard);
        if (mouse != null) InputSystem.RemoveDevice(mouse);
        Time.timeScale = savedTimeScale;
        Directory.CreateDirectory(Work);
        File.WriteAllLines(Work + "/OccupiedVillage-PlaySmoke.txt", playResults);
        Debug.Log("Occupied Village smoke test finished. See Logs/OccupiedVillage-PlaySmoke.txt.");
        if (BTWCampaignValidation.Requested) BTWCampaignValidation.Finish(playResults);
        EditorApplication.isPlaying = false;
    }

    static IEnumerator PlaySmoke()
    {
        var player = Object.FindFirstObjectByType<BTWPlayerController>();
        var objective = Object.FindFirstObjectByType<BTWObjectiveState>();
        var interactor = player.GetComponent<BTWInteractor>();
        var controller = player.GetComponent<CharacterController>();
        var targets = Object.FindObjectsByType<BTWInteractable>(FindObjectsSortMode.None).Where(item => !item.IsFieldSupply).ToDictionary(x => x.kind);
        var power = Object.FindFirstObjectByType<BTWPowerController>();
        var guards = Object.FindObjectsByType<BTWGuardPatrol>(FindObjectsSortMode.None);
        void Check(bool pass, string description)
        {
            playResults.Add((pass ? "PASS " : "FAIL ") + description);
            if (!pass) File.WriteAllLines(Work + "/play-partial.txt", playResults);
        }
        for (int i = 0; i < 10; i++) yield return null;
        if (BTWCampaignValidation.Requested)
        {
            foreach (var frame in BTWCampaignValidation.FieldSystems(player, objective, keyboard, mouse, Check)) yield return frame;
        }
        Check(guards.All(guard => guard.GetComponent<NavMeshAgent>().isOnNavMesh), "All three guard agents started on the baked NavMesh.");
        var patrolStart = guards.Select(g => g.transform.position).ToArray();
        float until = Time.time + 2;
        while (Time.time < until) yield return null;
        Check(guards.Select((guard, index) => Vector3.Distance(guard.transform.position, patrolStart[index])).All(d => d > .18f),
            "All three agents entered their patrol circuits.");
        if (UsesHumanoidRigs)
        {
            var headings = Object.FindObjectsByType<BTWVillageRigMotion>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Select(rig => (name: rig.transform.parent.name, heading: ActorHeading(rig))).ToArray();
            Check(headings.Length == 4 && headings.All(actor => actor.heading > .75f),
                "All four animated rigs face forward during idle or patrol. " +
                string.Join(", ", headings.Select(actor => $"{actor.name} {actor.heading:F2}")));

            var cameraData = player.playerCamera.GetUniversalAdditionalCameraData();
            bool balanced = cameraData.antialiasing == AntialiasingMode.FastApproximateAntialiasing;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.F6));
            for (int i = 0; i < 3; i++) yield return null;
            bool cinematic = cameraData.antialiasing == AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.F6));
            for (int i = 0; i < 3; i++) yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            Check(balanced && cinematic && cameraData.antialiasing == AntialiasingMode.FastApproximateAntialiasing,
                "F6 switched Balanced to Cinematic and back.");
        }
        if (SceneManager.GetActiveScene().path == ThirdScenePath)
        {
            BTWPlayerController.SetCursorCaptured(true);
            var shoulder = player.GetComponent<BTWShoulderCamera>();
            float fullBoom = Vector3.Distance(player.cameraPivot.position, player.playerCamera.transform.position);
            var blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Vector3 back = player.playerCamera.transform.position - player.cameraPivot.position;
            blocker.transform.SetPositionAndRotation(player.cameraPivot.position + back * .49f, Quaternion.LookRotation(back));
            blocker.transform.localScale = new Vector3(.65f, .8f, .12f);
            Physics.SyncTransforms();
            for (int i = 0; i < 4; i++) yield return null;
            float shortBoom = Vector3.Distance(player.cameraPivot.position, player.playerCamera.transform.position);
            Object.Destroy(blocker);
            float restore = Time.time + .85f;
            while (Time.time < restore) yield return null;
            float restoredBoom = Vector3.Distance(player.cameraPivot.position, player.playerCamera.transform.position);
            Check(shoulder && shortBoom < fullBoom * .67f && restoredBoom > fullBoom * .90f,
                $"Camera retracts on a blocking surface and restores its boom ({fullBoom:F2}m → {shortBoom:F2}m → {restoredBoom:F2}m).");
            var sound = Object.FindFirstObjectByType<BTWSceneAudio>();
            Check(sound && sound.Ready && sound.ambientLoops.All(source => source.isPlaying),
                "Audio is armed and all configured ambience emitters start after game capture.");
            if (player.playerCamera && File.Exists("Temp/BTW-ProductionReviewPath.txt"))
            {
                string folder = File.ReadAllText("Temp/BTW-ProductionReviewPath.txt").Trim();
                ScreenCapture.CaptureScreenshot(Path.Combine(folder, "editor-play-start.png"));
            }
        }
        Time.timeScale = 2;
        // Isolate interaction, collision and sequence checks from patrol timing.
        foreach (var guard in guards) guard.enabled = false;
        Check(power.IsPowered && objective.lockedVillageGate.activeSelf && !objective.TryEscape("Forest"), "Exit rejects the initial state.");
        targets[BTWInteractable.InteractionKind.Medicine].Interact();
        targets[BTWInteractable.InteractionKind.Generator].Interact();
        Check(!objective.medicineCollected && !objective.generatorDisabled && power.IsPowered,
            "Clinic and generator reject out-of-order use without consuming the interactables.");
        BTWPlayerController.SetCursorCaptured(true);
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.LeftCtrl));
        var spawn = player.transform.position;
        float movementEnd = Time.time + .38f;
        while (Time.time < movementEnd) yield return null;
        Check(player.Crouched && Vector3.Distance(player.transform.position, spawn) > .11f, "W + Ctrl crouches and moves the gameplay controller.");
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.LeftShift));
        movementEnd = Time.time + .38f;
        while (Time.time < movementEnd) yield return null;
        Check(player.IsSprinting && player.Stamina < 1, "Shift sprints and drains stamina.");
        if (UsesHumanoidRigs)
        {
            float heading = ActorHeading(player.GetComponentInChildren<BTWVillageRigMotion>(true));
            Check(heading > .75f, $"Courier sprint faces along the movement axis. Heading {heading:F2}.");
        }
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        yield return null;
        // Sweep the actual gameplay capsule continuously over the route and interact via the game camera.
        player.Teleport(P(MainRoute[0], .025f));
        var points = new List<Vector2>();
        points.AddRange(MainRoute.Skip(1).Take(7));
        points.AddRange(FamilyTurn);
        if (!Sweep(controller, points, out string routeError)) throw new InvalidOperationException("Camp to Family: " + routeError);
        Check(true, "Gameplay capsule swept from holding camp to the Family House.");
        foreach (var step in AimAndUse(player, interactor, targets[BTWInteractable.InteractionKind.Family], Check)) yield return step;
        Check(objective.familyVisited && !objective.TryEscape("Forest"), "Family interaction advances to Clinic and keeps the gate locked.");
        points.Clear();
        points.AddRange(FamilyTurn.Reverse().Skip(1));
        points.AddRange(MainRoute.Skip(8).Take(9));
        points.AddRange(ClinicTurn.Skip(1));
        if (!Sweep(controller, points, out routeError)) throw new InvalidOperationException("Family to Clinic: " + routeError);
        Check(true, "Gameplay capsule swept from Family House to Clinic.");
        foreach (var step in AimAndUse(player, interactor, targets[BTWInteractable.InteractionKind.Medicine], Check)) yield return step;
        Check(objective.medicineCollected && !objective.TryEscape("Forest"), "Clinic interaction advances to Generator and keeps the gate locked.");
        points.Clear();
        points.AddRange(ClinicTurn.Reverse().Skip(1));
        points.AddRange(MainRoute.Skip(16).Take(6));
        points.AddRange(PowerTurn.Skip(1));
        if (!Sweep(controller, points, out routeError)) throw new InvalidOperationException("Clinic to Generator: " + routeError);
        Check(true, "Gameplay capsule swept from Clinic to Generator.");
        foreach (var step in AimAndUse(player, interactor, targets[BTWInteractable.InteractionKind.Generator], Check)) yield return step;
        Check(objective.generatorDisabled && !power.IsPowered && !objective.lockedVillageGate.activeSelf,
            "Generator interaction turns off power and opens the physical checkpoint.");
        points.Clear();
        points.AddRange(PowerTurn.Reverse().Skip(1));
        points.AddRange(MainRoute.Skip(22).TakeWhile(point => point.y >= 89));
        points.Add(new Vector2(1190, 66));
        if (!Sweep(controller, points, out routeError)) throw new InvalidOperationException("Generator to exit: " + routeError);
        for (int i = 0; i < 20 && !objective.Escaped; i++) yield return null;
        Check(objective.Escaped && player.ControlsLocked, "Crossing the open gate triggers completion and locks the player controls.");

        if (player.CampaignControls) objective.Restart();
        else InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.R));
        for (int i = 0; i < 12 && objective; i++) yield return null;
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        yield return null;
        player = Object.FindFirstObjectByType<BTWPlayerController>();
        objective = Object.FindFirstObjectByType<BTWObjectiveState>();
        power = Object.FindFirstObjectByType<BTWPowerController>();
        Check(player && objective && power && !objective.familyVisited && power.IsPowered && objective.lockedVillageGate.activeSelf,
            "Retry reloads Level 1 at its initial objective and power state.");
        if (!player || !objective) yield break;
        guards = Object.FindObjectsByType<BTWGuardPatrol>(FindObjectsSortMode.None);
        var sentry = guards.First(g => g.name == "Clinic patrol");
        foreach (var guard in guards)
        {
            if (guard == sentry) continue;
            guard.enabled = false;
            var agent = guard.GetComponent<NavMeshAgent>();
            if (agent.isOnNavMesh) agent.isStopped = true;
        }
        sentry.waypoints = new[] { sentry.waypoints[0] };
        sentry.GetComponent<NavMeshAgent>().Warp(sentry.waypoints[0].position);
        bool eyeContact = false;
        foreach (float angle in new[] { 0f, 45f, 90f, 135f, 180f, 225f, 270f, 315f })
        {
            sentry.transform.rotation = Quaternion.Euler(0, angle, 0);
            Vector3 inFront = sentry.transform.position + sentry.transform.forward * 2.7f;
            if (Physics.CheckCapsule(inFront + Vector3.up * .34f, inFront + Vector3.up * 1.28f, .25f, 1,
                QueryTriggerInteraction.Ignore)) continue;
            player.Teleport(inFront + Vector3.up * .03f);
            Physics.SyncTransforms();
            if (!sentry.HasLineOfSight()) continue;
            eyeContact = true;
            break;
        }
        Check(eyeContact, "A positioned player is visible to the Clinic sentry.");
        float detectionEnd = Time.time + 7;
        bool suspicion = false;
        while (eyeContact && !objective.CaughtState && Time.time < detectionEnd)
        {
            suspicion |= objective.CurrentRisk > .10f;
            yield return null;
        }
        Check(suspicion && objective.CaughtState && player.ControlsLocked, "Guard sight raises suspicion and resolves to capture in the open.");
        if (BTWCampaignValidation.Requested)
        {
            objective.Restart();
            for (int frame=0;frame<16;frame++) yield return null;
            foreach (var frame in WalkLiveVillage(Check)) yield return frame;
        }
    }

    static IEnumerable WalkLiveVillage(Action<bool,string> check)
    {
        var player = Object.FindFirstObjectByType<BTWPlayerController>();
        var state = Object.FindFirstObjectByType<BTWObjectiveState>();
        var interactor = player.GetComponent<BTWInteractor>();
        var targets = Object.FindObjectsByType<BTWInteractable>(FindObjectsSortMode.None)
            .Where(item=>!item.IsFieldSupply).ToDictionary(item=>item.kind);
        var guards = Object.FindObjectsByType<BTWGuardPatrol>(FindObjectsSortMode.None);
        check(guards.All(g=>g.enabled), "Fresh village run starts with all three live patrols.");
        BTWPlayerController.SetCursorCaptured(true);
        Time.timeScale=2;
        IEnumerable Walk(IEnumerable<Vector2> points)
        {
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.W,Key.LeftCtrl));
            foreach (var p in points)
            {
                Vector3 goal=P(p);
                float until=Time.realtimeSinceStartup+9;
                while (!state.CaughtState && !state.Escaped && Time.realtimeSinceStartup<until)
                {
                    Vector3 delta=Vector3.ProjectOnPlane(goal-player.transform.position,Vector3.up);
                    if (delta.sqrMagnitude<.032f) break;
                    player.transform.rotation=Quaternion.LookRotation(delta);yield return null;
                }
                if(state.Escaped)break;
                if(state.CaughtState || Time.realtimeSinceStartup>=until)
                    throw new InvalidOperationException($"Live village route stopped at {Map(player.transform.position.x,player.transform.position.z)} toward {p}, caught={state.CaughtState}");
            }
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.LeftCtrl));
            for(int i=0;i<8;i++)yield return null;
        }
        foreach(var frame in Walk(MainRoute.Skip(1).Take(7).Concat(FamilyTurn)))yield return frame;
        foreach(var frame in AimAndUse(player,interactor,targets[BTWInteractable.InteractionKind.Family],check))yield return frame;
        foreach(var frame in Walk(FamilyTurn.Reverse().Skip(1).Concat(MainRoute.Skip(8).Take(9)).Concat(ClinicTurn.Skip(1))))yield return frame;
        foreach(var frame in AimAndUse(player,interactor,targets[BTWInteractable.InteractionKind.Medicine],check))yield return frame;
        foreach(var frame in Walk(ClinicTurn.Reverse().Skip(1).Concat(MainRoute.Skip(16).Take(6)).Concat(PowerTurn.Skip(1))))yield return frame;
        foreach(var frame in AimAndUse(player,interactor,targets[BTWInteractable.InteractionKind.Generator],check))yield return frame;
        foreach(var frame in Walk(PowerTurn.Reverse().Skip(1).Concat(MainRoute.Skip(22))))yield return frame;
        check(state.Escaped && !state.CaughtState,"Full live-patrol village route completed using movement, camera selection, E and the physical exit.");
        var checkpoint=JsonUtility.FromJson<BTWCampaign.Checkpoint>(PlayerPrefs.GetString("BTW.campaign.v1"));
        check(checkpoint.chapter==1 && checkpoint.score==(state.PursuitOccurred?450:600),"Completion saved the next chapter with the expected unique rewards.");
    }

    static float ActorHeading(BTWVillageRigMotion rig)
    {
        var animator = rig.GetComponent<Animator>();
        Vector3 left = animator.GetBoneTransform(HumanBodyBones.LeftToes).position
            - animator.GetBoneTransform(HumanBodyBones.LeftFoot).position;
        Vector3 right = animator.GetBoneTransform(HumanBodyBones.RightToes).position
            - animator.GetBoneTransform(HumanBodyBones.RightFoot).position;
        Vector3 heading = Vector3.ProjectOnPlane(left + right, Vector3.up).normalized;
        return Vector3.Dot(rig.transform.parent.forward, heading);
    }

    static bool Sweep(CharacterController player, IEnumerable<Vector2> path, out string failure)
    {
        foreach (Vector2 waypoint in path)
        {
            Vector3 target = P(waypoint);
            for (int attempt = 0; attempt < 650; attempt++)
            {
                Vector3 delta = target - player.transform.position;
                delta.y = 0;
                if (delta.sqrMagnitude < .005f) break;
                Vector3 before = player.transform.position;
                player.Move(Vector3.ClampMagnitude(delta, .21f) + Vector3.down * .045f);
                if (float.IsNaN(player.transform.position.x) ||
                    (before - player.transform.position).sqrMagnitude < .00001f || attempt == 649)
                {
                    failure = $"stalled at {Map(before.x, before.z):F1} en route to {waypoint:F1}";
                    return false;
                }
            }
        }
        failure = null;
        return true;
    }

    static IEnumerable AimAndUse(BTWPlayerController player, BTWInteractor interactor, BTWInteractable target,
        Action<bool, string> check)
    {
        var hitbox = target.GetComponentInChildren<BoxCollider>(true);
        var horizontal = hitbox.bounds.center - player.transform.position;
        horizontal.y = 0;
        player.transform.rotation = Quaternion.LookRotation(horizontal);
        for (int i = 0; i < 2; i++) yield return null;
        for (int pass = 0; pass < 10 && interactor.Current != target; pass++)
        {
            Vector3 delta = hitbox.bounds.center - player.playerCamera.transform.position;
            Vector3 euler = Quaternion.LookRotation(delta).eulerAngles;
            float yaw = Mathf.DeltaAngle(player.transform.eulerAngles.y, euler.y);
            float pitch = Mathf.DeltaAngle(player.cameraPivot.localEulerAngles.x, euler.x);
            InputSystem.QueueDeltaStateEvent(mouse.delta, new Vector2(yaw, -pitch) / player.mouseSensitivity);
            int settle = player.GetComponent<BTWShoulderCamera>() ? 7 : 1;
            for (int frame = 0; frame < settle; frame++) yield return null;
        }
        check(interactor.Current == target, "Shoulder camera and reach selected " + target.name + ".");
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
        for (int i = 0; i < 3; i++) yield return null;
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        yield return null;
        check(target.Used, "E used " + target.name + ".");
        if (!target.Used) throw new InvalidOperationException("Could not use " + target.name + ".");
    }

}
