using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BTW
{
    public sealed class BTWSceneAudio : MonoBehaviour
    {
        [Serializable]
        public struct Cue
        {
            public BTWObjectiveState.SceneMoment moment;
            public AudioSource source;
            public AudioClip clip;
            [Range(0, 1)] public float gain;
        }

        public BTWObjectiveState objectives;
        public BTWDialogueProfile dialogue;
        public AudioSource voice;
        public AudioSource[] ambientLoops;
        public BTWPowerController power;
        public Cue[] cues;
        public bool subtitles = true;
        public bool Ready { get; private set; }

        readonly Dictionary<BTWDialogueProfile.Line, float> lastLines = new();
        BTWDialogueProfile.Line activeLine;
        float lineEnd;
        GUIStyle subtitleStyle;

        float[] ambientLevels;
        public void ApplyVolumes()
        {
            if (voice) voice.volume = BTWPreferences.Voice;
            if (ambientLoops == null) return;
            if (ambientLevels == null)
            {
                ambientLevels = new float[ambientLoops.Length];
                for (int i = 0; i < ambientLoops.Length; i++) ambientLevels[i] = ambientLoops[i] ? ambientLoops[i].volume : 0;
            }
            for (int i = 0; i < ambientLoops.Length; i++)
                if (ambientLoops[i]) ambientLoops[i].volume = ambientLevels[i] * BTWPreferences.Ambience;
        }

        void OnEnable()
        {
            if (objectives) objectives.Moment += PlayMoment;
        }

        void OnDisable()
        {
            if (objectives) objectives.Moment -= PlayMoment;
            if (ambientLoops != null)
                foreach (var loop in ambientLoops) if (loop) loop.Stop();
            if (voice) voice.Stop();
            activeLine = null;
            lastLines.Clear();
            Ready = false;
        }

        void Update()
        {
            if (Ready || (Cursor.lockState != CursorLockMode.Locked &&
                !(Mouse.current?.leftButton.wasPressedThisFrame ?? false))) return;
            Ready = true;
            if (ambientLoops == null) return;
            foreach (var loop in ambientLoops)
                if (loop && loop.clip && (!power || loop != power.generatorHum || power.IsPowered))
                    loop.Play();
        }

        void PlayMoment(BTWObjectiveState.SceneMoment moment)
        {
            if (Ready && cues != null)
                foreach (var cue in cues)
                    if (cue.moment == moment && cue.source && cue.clip)
                        cue.source.PlayOneShot(cue.clip, cue.gain * BTWPreferences.Effects);

            if (!dialogue || dialogue.lines == null) return;
            foreach (var line in dialogue.lines)
            {
                if (line == null || line.cue != moment) continue;
                if (lastLines.TryGetValue(line, out float last) && (line.once || Time.time - last < line.cooldown)) continue;
                if (activeLine != null && Time.time < lineEnd && activeLine.priority >= line.priority) continue;
                lastLines[line] = Time.time;
                activeLine = line;
                lineEnd = Time.time + Mathf.Max(line.seconds, line.voice ? line.voice.length : 0);
                if (voice)
                {
                    voice.Stop();
                    if (Ready && line.voice) voice.PlayOneShot(line.voice);
                }
                break;
            }
        }

        void OnGUI()
        {
            if ((objectives && objectives.player && objectives.player.ControlsLocked) || !subtitles || activeLine == null || Time.time >= lineEnd ||
                string.IsNullOrEmpty(activeLine.subtitle) || Event.current.type != EventType.Repaint) return;
            float previousAlpha = GUI.color.a;
            Color previousColor = GUI.color;
            int previousDepth = GUI.depth;
            GUI.depth = -10;
            subtitleStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
            subtitleStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(Screen.height * .024f), 15, 30);
            float width = Mathf.Min(Screen.width * .84f, 660);
            float height = subtitleStyle.CalcHeight(new GUIContent(activeLine.subtitle), width - 24) + 12;
            var box = new Rect((Screen.width-width)*.5f, Screen.height*.90f-height, width, height);
            float fade = Mathf.Min(1, (lineEnd - Time.time) * 4) * previousAlpha;
            GUI.color = new Color(0,0,0,.74f * fade);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = new Color(1,1,1,fade);
            GUI.Label(box, activeLine.subtitle, subtitleStyle);
            GUI.color = previousColor;
            GUI.depth = previousDepth;
        }
    }
}
