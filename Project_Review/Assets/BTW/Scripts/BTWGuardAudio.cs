using UnityEngine;

namespace BTW
{
    [RequireComponent(typeof(BTWGuardPatrol))]
    public sealed class BTWGuardAudio : MonoBehaviour
    {
        public BTWSceneAudio sceneAudio;
        public AudioSource emitter;
        public AudioClip noticed, detected, resumed;
        [Min(0)] public float investigationCooldown = 5;

        BTWGuardPatrol guard;
        bool investigating, alerted;
        float nextInvestigation;

        void Awake() => guard = GetComponent<BTWGuardPatrol>();

        void Update()
        {
            if (!sceneAudio || !sceneAudio.Ready || !emitter || !guard.enabled) return;
            float level = guard.Suspicion;
            if (!alerted && guard.State == BTWGuardPatrol.Behaviour.Chasing)
            {
                alerted = true;
                Play(detected, .7f);
            }
            if (!investigating && level >= .20f)
            {
                investigating = true;
                if (Time.time >= nextInvestigation)
                {
                    nextInvestigation = Time.time + investigationCooldown;
                    Play(noticed, .52f);
                }
            }
            if (investigating && level < .045f)
            {
                investigating = alerted = false;
                Play(resumed, .35f);
            }
        }

        void Play(AudioClip clip, float gain)
        {
            if (clip) emitter.PlayOneShot(clip, gain * BTWPreferences.Effects);
        }
    }
}
