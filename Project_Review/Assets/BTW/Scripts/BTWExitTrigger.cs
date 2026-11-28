using UnityEngine;

namespace BTW
{
    [RequireComponent(typeof(Collider))]
    public sealed class BTWExitTrigger : MonoBehaviour
    {
        public enum ExitKind { StandardGate, Drainage, Forest, ForestBridge, ForestRoad }
        public ExitKind kind;
        public BTWObjectiveState objectives;

        void Awake()
        {
            GetComponent<Collider>().isTrigger = true;
            if (!objectives) objectives = FindFirstObjectByType<BTWObjectiveState>();
        }

        void OnTriggerEnter(Collider other)
        {
            var player = other.GetComponentInParent<BTWPlayerController>();
            if (!player || !objectives) return;
            if (kind == ExitKind.Drainage) objectives.DiscoverDrainage();
            else if (kind == ExitKind.ForestBridge) objectives.CrossForestBridge();
            else if (kind == ExitKind.ForestRoad) objectives.TryEscape("Forest Road");
            else objectives.TryEscape(kind == ExitKind.Forest ? "Forest" : "StandardGate");
        }
    }
}
