using UnityEngine;

namespace BTW
{
    [RequireComponent(typeof(BTWPlayerController))]
    public sealed class BTWVillageWebPointerCapture : MonoBehaviour
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern void BTW_SetVillagePointerCapture(int enabled);

        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern int BTW_ReadBrowserInputState();

        BTWPlayerController player;
        bool captureEnabled;

        void Awake() => player = GetComponent<BTWPlayerController>();

        void OnEnable() => Update();

        void Update()
        {
            bool canCapture = !player.ControlsLocked;
            if (canCapture == captureEnabled) return;
            captureEnabled = canCapture;
            BTW_SetVillagePointerCapture(canCapture ? 1 : 0);
        }

        void OnDisable()
        {
            if (!captureEnabled) return;
            captureEnabled = false;
            BTW_SetVillagePointerCapture(0);
        }
#endif

        internal static bool LostBrowserFocus(out bool pointerLocked)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            int state = BTW_ReadBrowserInputState();
            pointerLocked = (state & 1) != 0;
            return (state & 2) != 0;
#else
            pointerLocked = Cursor.lockState == CursorLockMode.Locked;
            return false;
#endif
        }
    }
}
