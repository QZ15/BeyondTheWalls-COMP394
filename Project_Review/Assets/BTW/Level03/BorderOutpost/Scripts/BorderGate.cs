using UnityEngine;

namespace BTW
{
    public sealed class BorderGate : MonoBehaviour
    {
        public Transform westLeaf, eastLeaf;
        public float travel = 3.45f;
        public float seconds = 1.65f;
        public bool IsOpen { get; private set; }
        public bool IsOpening { get; private set; }
        Vector3 westClosed, eastClosed;
        float started;

        void Awake()
        {
            if (westLeaf) westClosed = westLeaf.localPosition;
            if (eastLeaf) eastClosed = eastLeaf.localPosition;
        }

        public bool BeginOpening()
        {
            if (!westLeaf || !eastLeaf || IsOpening || IsOpen) return false;
            started = Time.time;
            IsOpening = true;
            return true;
        }

        void FixedUpdate()
        {
            if (!IsOpening) return;
            float t = Mathf.Clamp01((Time.time - started) / Mathf.Max(.2f, seconds));
            float distance = Mathf.SmoothStep(0, travel, t);
            westLeaf.localPosition = westClosed - Vector3.right * distance;
            eastLeaf.localPosition = eastClosed + Vector3.right * distance;
            if (t < 1) return;
            IsOpen = true;
            IsOpening = false;
        }
    }
}
