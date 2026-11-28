using UnityEngine;

namespace BTW
{
    public enum BTWStepSurface { Stone, Dirt, Wood, Grass, Mud }

    // Optional override for stairs, bridges, doors and other authored collision surfaces.
    public sealed class BTWSurfaceAudio : MonoBehaviour
    {
        public BTWStepSurface surface;
    }
}
