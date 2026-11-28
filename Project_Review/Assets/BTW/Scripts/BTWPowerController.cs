using UnityEngine;

namespace BTW
{
    public sealed class BTWPowerController : MonoBehaviour
    {
        public BTWSearchlight[] searchlights;
        public Light[] poweredLights;
        public AudioSource generatorHum;
        public BTWObjectiveState objectives;
        public bool IsPowered { get; private set; } = true;

        void Awake()
        {
            if (!objectives) objectives = FindFirstObjectByType<BTWObjectiveState>();
            if (searchlights == null || searchlights.Length == 0) searchlights = FindObjectsByType<BTWSearchlight>(FindObjectsSortMode.None);
        }

        public void DisablePower()
        {
            if (!IsPowered) return;
            IsPowered = false;
            if (searchlights != null)
                foreach (var searchlight in searchlights) if (searchlight) searchlight.SetPowered(false);
            if (poweredLights != null)
                foreach (var lamp in poweredLights) if (lamp) lamp.enabled = false;
            if (generatorHum) generatorHum.Stop();
            if (objectives) objectives.DisableGenerator();
            Debug.Log("BTW_POWER disabled searchlights=" + (searchlights == null ? 0 : searchlights.Length));
        }

        public void ResetPower()
        {
            IsPowered = true;
            if (searchlights != null)
                foreach (var searchlight in searchlights) if (searchlight) searchlight.SetPowered(true);
            if (poweredLights != null)
                foreach (var lamp in poweredLights) if (lamp) lamp.enabled = true;
        }
    }
}
