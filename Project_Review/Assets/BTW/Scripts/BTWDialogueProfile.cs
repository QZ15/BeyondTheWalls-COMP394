using System;
using UnityEngine;

namespace BTW
{
    [CreateAssetMenu(menuName = "Beyond the Walls/Dialogue Profile")]
    public sealed class BTWDialogueProfile : ScriptableObject
    {
        [Serializable]
        public sealed class Line
        {
            public BTWObjectiveState.SceneMoment cue;
            [TextArea] public string subtitle;
            public AudioClip voice;
            [Min(0)] public int priority;
            [Min(.5f)] public float seconds = 2.8f;
            [Min(0)] public float cooldown = 15;
            public bool once = true;
        }

        public Line[] lines;
    }
}
