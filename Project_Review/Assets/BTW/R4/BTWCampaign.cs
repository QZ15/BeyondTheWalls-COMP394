using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace BTW
{
    [DefaultExecutionOrder(-80)]
    public sealed partial class BTWCampaign : MonoBehaviour
    {
        public const string Menu = "BTW_MainMenu";
        public static readonly string[] Levels = { "BTW_Level1_Production_03", "BTW_Level2_R2_Polish", "BTW_Level3_R2_Polish" };
        public static readonly string[] Titles = { "The Occupied Village", "The Forest Road", "The Border Outpost" };
        enum Page { Playing, Title, Pause, Options, Controls, Result, Leaving }
        Page page, parent;
        BTWObjectiveState objectives;
        BTWPlayerController player;
        BTWInteractor interactor;
        BTWFieldKit kit;
        BTWVillageVisualPreset visuals;
        AudioSource menuAudio, scoreMusic, menuClick;
        int level, entryScore, chapterScore, supplies, completed;
        string loadStatus, loadError;
        bool loading, hadLock, focusOnNextDraw;
        float startTime;
        readonly HashSet<BTWObjectiveState.SceneMoment> rewards = new();
        const string SaveKey = "BTW.campaign.v1";
        [Serializable] public struct Checkpoint { public int chapter, score; }
        static bool ReadSave(out Checkpoint save)
        {
            save = default;
            if (!PlayerPrefs.HasKey(SaveKey)) return false;
            try { save = JsonUtility.FromJson<Checkpoint>(PlayerPrefs.GetString(SaveKey)); }
            catch (ArgumentException) { return false; }
            return save.chapter >= 0 && save.chapter < Levels.Length && save.score >= 0;
        }

        static void Save(int chapter, int score)
        {
            PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(new Checkpoint { chapter = chapter, score = score }));
            PlayerPrefs.Save();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            WebGLInput.captureAllKeyboardInput = false;
#endif
            SceneManager.sceneLoaded -= OnScene;
            SceneManager.sceneLoaded += OnScene;
        }
        static void OnScene(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == Menu) new GameObject("Campaign menu").AddComponent<BTWCampaign>();
            else if (Array.IndexOf(Levels, scene.name) >= 0)
            {
                var state = FindFirstObjectByType<BTWObjectiveState>();
                if (state && !state.GetComponent<BTWCampaign>()) state.gameObject.AddComponent<BTWCampaign>();
            }
        }

        void Awake()
        {
            Time.timeScale = 1; AudioListener.pause = false;
            level = Array.IndexOf(Levels, gameObject.scene.name);
            menuClick = gameObject.AddComponent<AudioSource>();
            menuClick.playOnAwake = false; menuClick.ignoreListenerPause = true;
            if (level < 0)
            {
                page = Page.Title; focusOnNextDraw = true;
                BTWPlayerController.SetCursorCaptured(false);
                menuAudio = gameObject.AddComponent<AudioSource>();
                menuAudio.loop = true; menuAudio.clip = BTWCampaignConfig.Current.menuWind;
                menuAudio.volume = .43f * BTWPreferences.Ambience;
                menuAudio.Play();
                scoreMusic = gameObject.AddComponent<AudioSource>();
                scoreMusic.loop = true; scoreMusic.clip = BTWCampaignConfig.Current.music;
                scoreMusic.volume = BTWPreferences.Music * .45f; scoreMusic.Play();
                return;
            }
            objectives = GetComponent<BTWObjectiveState>();
            player = objectives.player;
            player.CampaignControls = true;
            var config = BTWCampaignConfig.Current;
            player.walkSpeed = config.walkSpeed;
            player.crouchSpeed = config.crouchSpeed;
            player.sprintSpeed = config.sprintSpeed;
            interactor = player.GetComponent<BTWInteractor>();
            kit = player.gameObject.AddComponent<BTWFieldKit>();
            kit.Collected += Supply;
            visuals = player.playerCamera.GetComponent<BTWVillageVisualPreset>();
            objectives.Moment += Moment;
            if (ReadSave(out var save) && save.chapter == level) entryScore = save.score;
            startTime = Time.realtimeSinceStartup;
        }

        void Start()
        {
            Debug.Log("BTW_SCENE_READY "+gameObject.scene.name);
            if (!objectives)
            {
                if (BTWWebChapters.Available)
                {
                    int next = BTWWebChapters.Next; BTWWebChapters.Next = -1;
                    BeginWebChapter(next);
                }
                return;
            }
            if (level == 0) BTWVillageWebLighting.FillCampExit();
            BTWFieldPlacement.Populate(objectives);
            ApplyOptions();
        }

        void OnDestroy()
        {
            if (objectives) objectives.Moment -= Moment;
            if (kit) kit.Collected -= Supply;
            Time.timeScale = 1; AudioListener.pause = false;
        }

        void Supply(BTWInteractable item)
        {
            if (item.kind == BTWInteractable.InteractionKind.Stone) return;
            supplies++; chapterScore += 25;
        }

        void Moment(BTWObjectiveState.SceneMoment moment)
        {
            if (moment == BTWObjectiveState.SceneMoment.NearbyDanger || !rewards.Add(moment)) return;
            if (moment == BTWObjectiveState.SceneMoment.Caught || moment == BTWObjectiveState.SceneMoment.Escaped)
            {
                if (moment == BTWObjectiveState.SceneMoment.Escaped)
                {
                    completed++; chapterScore += 100 + (objectives.PursuitOccurred ? 0 : 150);
                    if (level + 1 < Levels.Length) Save(level + 1, entryScore + chapterScore);
                    else { PlayerPrefs.DeleteKey(SaveKey); PlayerPrefs.Save(); }
                }
                SetPage(Page.Result);
                return;
            }
            completed++; chapterScore += 100;
            if (moment == BTWObjectiveState.SceneMoment.FamilySupplies || moment == BTWObjectiveState.SceneMoment.ClinicMedicine ||
                moment == BTWObjectiveState.SceneMoment.CampSupplies)
            { supplies++; chapterScore += 25; }
        }

        void Update()
        {
            if (loading) return;
            var kb = Keyboard.current;
            if (kb == null) return;
            bool lostFocus = BTWVillageWebPointerCapture.LostBrowserFocus(out bool locked);
            if (page == Page.Playing && (lostFocus || kb.escapeKey.wasPressedThisFrame ||
                (hadLock && !locked && Time.realtimeSinceStartup > startTime + .4f))) SetPage(Page.Pause);
            else if (kb.escapeKey.wasPressedThisFrame)
            {
                if (page == Page.Pause) SetPage(Page.Playing);
                else if (page == Page.Controls || page == Page.Options) Back();
                else if (page == Page.Leaving) SetPage(Page.Title);
            }
            if (page == Page.Result && objectives.CaughtState && kb.rKey.wasPressedThisFrame) Load(Levels[level]);
            hadLock = page == Page.Playing && locked;
        }

        void SetPage(Page value)
        {
            if (value == Page.Options || value == Page.Controls) parent = page;
            page = value; focusOnNextDraw = true;
            Debug.Log("BTW_UI "+value);
            if (player)
            {
                bool play = page == Page.Playing;
                player.ControlsLocked = !play;
                if (!play) kit.CancelAim();
                Time.timeScale = play ? 1 : 0;
                AudioListener.pause = !play && page != Page.Result;
                BTWPlayerController.SetCursorCaptured(play);
                hadLock = false;
                startTime = Time.realtimeSinceStartup;
            }
        }

        void Back()
        {
            if (page == Page.Options) { BTWPreferences.Save(); ApplyOptions(); }
            SetPage(parent);
        }

        void ApplyOptions()
        {
            AudioListener.volume = BTWPreferences.Master;
            if (scoreMusic) scoreMusic.volume = BTWPreferences.Music * .45f;
            if (menuAudio) menuAudio.volume = .43f * BTWPreferences.Ambience;
            if (visuals) visuals.SetCinematic(BTWPreferences.Quality == 1);
            if (objectives) foreach (var sound in FindObjectsByType<BTWSceneAudio>(FindObjectsSortMode.None)) sound.ApplyVolumes();
        }

        void BeginWebChapter(int index)
        {
            loading=index>=0;
            loadStatus="Preparing the journey";
            StartCoroutine(BTWWebChapters.FromMenu(index,text=>loadStatus=text,reason=>{
                loading=false; loadError="Download interrupted. Select Continue to retry.";
                Debug.LogWarning("BTW chapter load: "+reason);
                BTWPlayerController.SetCursorCaptured(false);
            }));
        }

        void Load(string scene)
        {
            if (loading) return;
            loading = true; Time.timeScale = 1; AudioListener.pause = false;
            if (player) player.ControlsLocked = true;
            if (scene != Menu) BTWPlayerController.SetCursorCaptured(true);
            if (BTWWebChapters.Available)
            {
                int next=Array.IndexOf(Levels,scene);
                if(level<0 && next>=0) BeginWebChapter(next);
                else { BTWWebChapters.Next=next; SceneManager.LoadSceneAsync(Menu); }
            }
            else SceneManager.LoadSceneAsync(scene);
        }
    }
}
