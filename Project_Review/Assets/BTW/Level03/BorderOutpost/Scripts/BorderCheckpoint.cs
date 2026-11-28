using UnityEngine;

namespace BTW
{
    [RequireComponent(typeof(Collider))]
    public sealed class BorderCheckpoint : MonoBehaviour
    {
        public BorderProgression progression;
        public bool exit;

        void OnTriggerEnter(Collider other)
        {
            if (!progression || other.GetComponentInParent<BTWPlayerController>() != progression.objectives.player) return;
            if (exit) progression.objectives.TryEscape(BorderProgression.Route);
            else progression.EnterYard();
        }
    }
}
