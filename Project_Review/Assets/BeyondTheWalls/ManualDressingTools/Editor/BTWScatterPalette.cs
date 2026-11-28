using System;
using System.Collections.Generic;
using UnityEngine;

namespace BTW.ManualDressing
{
    [Serializable]
    public class PrefabChoice
    {
        public bool enabled = true;
        public GameObject prefab;
        public PrefabChoice(GameObject value) { prefab = value; }
    }

    [Serializable]
    public class ScatterSettings
    {
        public float radius = 2f;
        public int count = 12;
        public float spacing = .35f;
        public bool randomYaw = true, fullRotation = false, alignNormal = true;
        public float scaleMin = .8f, scaleMax = 1.2f;
        public float slopeMin = 0, slopeMax = 40;
        public LayerMask layers = ~0;
        public int seed = 12345;
        public float eraseRadius = 2f;
    }

    [CreateAssetMenu(menuName = "Beyond the Walls/Scatter Palette")]
    public class BTWScatterPalette : ScriptableObject
    {
        [TextArea] public string usage;
        public List<PrefabChoice> prefabs = new List<PrefabChoice>();
        public ScatterSettings settings = new ScatterSettings();
    }
}
