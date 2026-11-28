using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BTW;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

[InitializeOnLoad]
internal static class BTWFootstepValidation
{
    static IEnumerator work;
    static readonly List<string> results = new();
    static bool Enabled => Environment.GetCommandLineArgs().Contains("-btw-footsteps");

    static BTWFootstepValidation()
    {
        if (!Enabled) return;
        EditorApplication.playModeStateChanged += change =>
        {
            if (change == PlayModeStateChange.EnteredPlayMode)
            {
                work = Check();
                EditorApplication.update += Tick;
            }
            if (change == PlayModeStateChange.EnteredEditMode && SessionState.GetBool("BTW.footsteps.finished", false))
            {
                SessionState.EraseBool("BTW.footsteps.finished");
                EditorApplication.Exit(SessionState.GetInt("BTW.footsteps.exit", 1));
            }
        };
    }

    public static void Run()
    {
        if (!Enabled) throw new ArgumentException("Supply -btw-footsteps.");
        EditorSceneManager.OpenScene(BTWCampaignBuild.Scenes[1]);
        var gameView = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
        if (gameView != null) EditorWindow.GetWindow(gameView).Focus();
        EditorApplication.isPlaying = true;
    }

    static void Verify(bool pass, string line) => results.Add((pass ? "PASS " : "FAIL ") + line);
    static void Tick()
    {
        try { if (work.MoveNext()) return; }
        catch (Exception e) { Verify(false, e.ToString()); }
        EditorApplication.update -= Tick;
        string dir = Environment.GetEnvironmentVariable("BTW_R4_REVIEW") ?? "Logs";
        Directory.CreateDirectory(dir);
        File.WriteAllLines(Path.Combine(dir,"footsteps-play-mode.txt"), results);
        SessionState.SetInt("BTW.footsteps.exit", results.Any(r=>r.StartsWith("FAIL")) ? 1 : 0);
        SessionState.SetBool("BTW.footsteps.finished", true);
        EditorApplication.isPlaying = false;
    }

    static IEnumerator Check()
    {
        foreach (BTWStepSurface surface in Enum.GetValues(typeof(BTWStepSurface)))
        {
            var bank = Resources.LoadAll<AudioClip>("Footfalls/" + surface);
            Verify(bank.Length >= 5 && bank.All(c=>c.channels == 1 && c.length < .27f),
                surface + " bank imports " + bank.Length + " short mono recordings.");
        }

        var keyboard = InputSystem.AddDevice<Keyboard>();
        var mouse = InputSystem.AddDevice<Mouse>();
        var classify = typeof(BTWFootstepAudio).GetMethod("GroundSurface", BindingFlags.Instance | BindingFlags.NonPublic);
        var observed = new HashSet<BTWStepSurface>();
        foreach (string name in BTWCampaign.Levels)
        {
            if (SceneManager.GetActiveScene().name != name) SceneManager.LoadScene(name);
            int frames = Time.frameCount + 18;
            while (Time.frameCount < frames) yield return null;

            var player = Object.FindFirstObjectByType<BTWPlayerController>();
            var emitters = Object.FindObjectsByType<BTWFootstepAudio>(FindObjectsSortMode.None);
            var voice = emitters.Single(e=>e.player == player);
            var source = voice.GetComponent<AudioSource>();
            var guardVoices=emitters.Where(e=>e.player != player).Select(e=>e.GetComponent<AudioSource>()).ToArray();
            Verify(guardVoices.Length > 0 && guardVoices.All(a=>a.spatialBlend > .9f),
                name + " guards retain their positional AudioSources.");

            InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(MouseButton.Left));
            frames = Time.frameCount + 5;
            while (Time.frameCount < frames) yield return null;
            InputSystem.QueueStateEvent(mouse,new MouseState());

            // Sample authored collision overrides and representative painted terrain pixels.
            var start = player.transform.position;
            var facing = player.transform.rotation;
            foreach (var tag in Object.FindObjectsByType<BTWSurfaceAudio>(FindObjectsSortMode.None))
            {
                var collider=tag.GetComponentInChildren<Collider>();
                if (!collider || !collider.enabled || collider.isTrigger) continue;
                var b=collider.bounds;
                player.Teleport(new Vector3(b.center.x,b.max.y+.025f,b.center.z));
                var surface=(BTWStepSurface)classify.Invoke(voice,new object[]{null});
                if(surface==tag.surface) observed.Add(surface);
            }
            foreach (var terrain in Terrain.activeTerrains)
            {
                var data=terrain.terrainData;
                for(int z=1;z<=16;z++)
                    for(int x=1;x<=16;x++)
                    {
                        var pos=terrain.transform.position + new Vector3(x*data.size.x/17,0,z*data.size.z/17);
                        pos.y=terrain.SampleHeight(pos)+terrain.transform.position.y+.025f;
                        player.Teleport(pos);
                        observed.Add((BTWStepSurface)classify.Invoke(voice,new object[]{null}));
                    }
            }

            player.Teleport(start);
            player.transform.rotation=facing;
            // Follow the flat approach after the chapter-specific spawn or use the unobstructed route fixtures.
            Vector3 origin = name == BTWCampaign.Levels[0] ? new Vector3(8.1f,.07f,7.5f) :
                name == BTWCampaign.Levels[1] ? new Vector3(-2.5f,2.29f,-24.4f) : new Vector3(-5.5f,.065f,-26f);
            player.Teleport(origin); player.transform.rotation=Quaternion.identity;
            int flush=Time.frameCount+12;
            while(Time.frameCount<flush) yield return null;
            float minInterval=float.PositiveInfinity;
            float walkInterval=0, sprintInterval=0;
            foreach (var mode in new[]{Key.None,Key.LeftCtrl,Key.LeftShift})
            {
                player.Teleport(origin);
                player.transform.rotation=Quaternion.identity;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                float until=Time.time+.32f;
                while(Time.time<until && !player.ControlsLocked) yield return null;
                AudioClip last = source.clip;
                var samples = new List<AudioClip>();
                float lastAt=-10;
                var intervals=new List<float>();
                int sprintFrames=0;
                InputSystem.QueueStateEvent(keyboard,mode==Key.None?new KeyboardState(Key.W):new KeyboardState(Key.W,mode));
                until=Time.time+1.9f;
                while(Time.time<until)
                {
                    if(player.IsSprinting) sprintFrames++;
                    if (source.clip && source.clip != last)
                    {
                        last=source.clip;
                        samples.Add(last);
                        if(lastAt>=0) intervals.Add(Time.time-lastAt);
                        minInterval=Mathf.Min(minInterval,Time.time-lastAt);
                        lastAt=Time.time;
                    }
                    yield return null;
                }
                string gait= mode == Key.None ? "walk" : mode == Key.LeftCtrl ? "crouch" : "sprint";
                var cadence=intervals.Count==0 ? 0 : intervals.Min();
                if(mode==Key.None) walkInterval=cadence;
                if(mode==Key.LeftShift) sprintInterval=cadence;
                Verify(samples.Count>=2 && samples.All(c=>c.frequency==44100 && c.length<.27f),
                    name + " " + gait + " played " + samples.Count + " contacts: " + string.Join(", ",samples.Select(c=>c.name)) +
                    $" (shortest interval {cadence:F3}s, {sprintFrames} sprint frames).");
            }
            Verify(sprintInterval>0 && sprintInterval<walkInterval,name+" sprint step spacing is shorter than walking.");
            Verify(minInterval >= .106f, $"{name} minimum observed same-voice spacing {minInterval:F3}s.");
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Escape));
            frames=Time.frameCount+6;
            while(Time.frameCount<frames) yield return null;
            var pausedClip=source.clip;
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.W));
            float stop=Time.realtimeSinceStartup+.4f;
            while(Time.realtimeSinceStartup<stop) yield return null;
            Verify(Time.timeScale==0 && AudioListener.pause && source.clip==pausedClip, name+" pause stopped new footfalls.");
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Escape));
            frames=Time.frameCount+6;
            while(Time.frameCount<frames) yield return null;
            Verify(Time.timeScale>0 && !AudioListener.pause,name + " resumes the existing audio mix.");
            InputSystem.QueueStateEvent(keyboard,new KeyboardState());
            SceneManager.LoadScene(name);
            frames=Time.frameCount+12;
            while(Time.frameCount<frames) yield return null;
            Verify(!voice && Object.FindObjectsByType<BTWFootstepAudio>(FindObjectsSortMode.None).Count(e=>e.player)!=0,
                name+" reload disposed the old footstep voice.");
        }
        Verify(observed.SetEquals(Enum.GetValues(typeof(BTWStepSurface)).Cast<BTWStepSurface>()),
            "Production colliders resolve " + string.Join(", ",observed.OrderBy(s=>s)) + ".");
        InputSystem.RemoveDevice(keyboard);
        InputSystem.RemoveDevice(mouse);
    }
}
