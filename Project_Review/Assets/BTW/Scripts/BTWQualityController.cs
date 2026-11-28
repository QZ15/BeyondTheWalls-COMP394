using UnityEngine;
using UnityEngine.InputSystem;

namespace BTW
{
    public sealed class BTWQualityController : MonoBehaviour
    {
        public BTWObjectiveState objectives;
        public int courseIndex;
        public int portfolioIndex = 1;
        public bool startInPortfolio = true;

        void Start()
        {
            if (!objectives) objectives = FindFirstObjectByType<BTWObjectiveState>();
            SetProfile(startInPortfolio);
        }

        void Update()
        {
            if (Keyboard.current != null && Keyboard.current.f7Key.wasPressedThisFrame)
                SetProfile(QualitySettings.GetQualityLevel() != Mathf.Clamp(portfolioIndex, 0, QualitySettings.names.Length - 1));
        }

        public void SetProfile(bool portfolio)
        {
            int index = Mathf.Clamp(portfolio ? portfolioIndex : courseIndex, 0, QualitySettings.names.Length - 1);
            QualitySettings.SetQualityLevel(index, true);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = portfolio ? 90 : 60;
            if (objectives) objectives.Notify("Quality: " + QualitySettings.names[index], 2);
        }
    }
}

