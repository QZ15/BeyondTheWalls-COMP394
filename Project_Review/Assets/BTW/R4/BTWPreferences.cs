using UnityEngine;

namespace BTW
{
    public static class BTWPreferences
    {
        public static float Sensitivity { get; private set; }
        public static bool InvertY { get; private set; }
        public static float Master, Music, Ambience, Effects, Voice;
        public static int Difficulty, Quality;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Load()
        {
            Master = PlayerPrefs.GetFloat("BTW.master", .85f);
            Music = PlayerPrefs.GetFloat("BTW.music", .65f);
            Ambience = PlayerPrefs.GetFloat("BTW.ambience", .78f);
            Effects = PlayerPrefs.GetFloat("BTW.effects", .9f);
            Voice = PlayerPrefs.GetFloat("BTW.voice", 1);
            SetLook(PlayerPrefs.GetFloat("BTW.look", 1), PlayerPrefs.GetInt("BTW.invert") == 1);
            Difficulty = Mathf.Clamp(PlayerPrefs.GetInt("BTW.difficulty", 1), 0, 2);
            Quality = PlayerPrefs.GetInt("BTW.quality", 0);
            AudioListener.volume = Master;
        }

        public static void SetLook(float value, bool invert) { Sensitivity = Mathf.Clamp(value, .25f, 3); InvertY = invert; }
        public static void Save()
        {
            PlayerPrefs.SetFloat("BTW.master", Master);
            PlayerPrefs.SetFloat("BTW.music", Music);
            PlayerPrefs.SetFloat("BTW.ambience", Ambience);
            PlayerPrefs.SetFloat("BTW.effects", Effects);
            PlayerPrefs.SetFloat("BTW.voice", Voice);
            PlayerPrefs.SetFloat("BTW.look", Sensitivity);
            PlayerPrefs.SetInt("BTW.invert", InvertY ? 1 : 0);
            PlayerPrefs.SetInt("BTW.difficulty", Difficulty);
            PlayerPrefs.SetInt("BTW.quality", Quality);
            PlayerPrefs.Save();
            AudioListener.volume = Master;
        }
    }
}
