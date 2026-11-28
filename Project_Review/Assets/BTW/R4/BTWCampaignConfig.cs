using System;
using UnityEngine;

namespace BTW
{
    [CreateAssetMenu(menuName = "Beyond The Walls/Campaign settings")]
    public sealed class BTWCampaignConfig : ScriptableObject
    {
        [Serializable]
        public struct DifficultyProfile
        {
            public float detection, decay, pursuit;
            public int extraSupplies;
            public DifficultyProfile(float detection, float decay, float pursuit, int extra)
            { this.detection = detection; this.decay = decay; this.pursuit = pursuit; extraSupplies = extra; }
        }
        public DifficultyProfile easy = new(.73f, .48f, .88f, 2);
        public DifficultyProfile medium = new(1, .36f, 1, 1);
        public DifficultyProfile hard = new(1.25f, .27f, 1.12f, 0);
        public DifficultyProfile Profile => BTWPreferences.Difficulty == 0 ? easy : BTWPreferences.Difficulty == 2 ? hard : medium;
        [Header("Courier travel speeds (metres per second)")]
        [Min(.1f)] public float walkSpeed = 1.56f, crouchSpeed = .96f, sprintSpeed = 3.75f;
        public GameObject stoneSource;
        public Texture2D menuImage;
        public AudioClip rustle, impact, pickup, menuWind, music;
        public AudioClip[] grass, mud;
        public TerrainLayer[] grassLayers, mudLayers;
        public Material waterMaterial, foodMaterial, stoneMaterial;
        static BTWCampaignConfig current;
        public static BTWCampaignConfig Current => current ? current : current = Resources.Load<BTWCampaignConfig>("Campaign") ?? CreateInstance<BTWCampaignConfig>();
    }
}
