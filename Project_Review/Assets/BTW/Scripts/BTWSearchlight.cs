using UnityEngine;

namespace BTW
{
    public sealed class BTWSearchlight : MonoBehaviour
    {
        public Light beamLight;
        public GameObject beamVisual;
        public Transform rotatingHead;
        public BTWPlayerController player;
        public BTWObjectiveState objectives;
        public float sweepAngle = 55;
        public float sweepSpeed = .17f;
        public float phase;
        public float detectionRange = 36;
        public float exposureSeconds = 4;
        public LayerMask sightMask = ~0;
        public bool IsPowered { get; private set; } = true;

        Quaternion originalRotation;
        float exposure;
        float nextSightCheck;
        bool visible;
        readonly RaycastHit[] sightHits = new RaycastHit[32];

        void Awake()
        {
            if (!beamLight) beamLight = GetComponentInChildren<Light>();
            if (!rotatingHead) rotatingHead = transform;
            if (!player) player = FindFirstObjectByType<BTWPlayerController>();
            if (!objectives) objectives = FindFirstObjectByType<BTWObjectiveState>();
            originalRotation = rotatingHead.localRotation;
        }

        void Update()
        {
            if (!IsPowered) return;
            if (rotatingHead) rotatingHead.localRotation = originalRotation * Quaternion.Euler(0, Mathf.Sin(Time.time * sweepSpeed + phase) * sweepAngle, 0);
            if (!player || !objectives || objectives.CaughtState || objectives.Escaped) return;
            if (Time.time >= nextSightCheck)
            {
                nextSightCheck = Time.time + .15f;
                visible = InVisibleBeam(player.EyePosition);
            }
            exposure = Mathf.Clamp01(exposure + Time.deltaTime * (visible ? 1 / Mathf.Max(.5f, exposureSeconds) : -.5f));
            objectives.ReportRisk(this, exposure);
            if (exposure >= 1) objectives.Caught("The searchlight found you.");
        }

        public void SetPowered(bool powered)
        {
            IsPowered = powered;
            exposure = 0;
            visible = false;
            if (beamLight) beamLight.enabled = powered;
            if (beamVisual) beamVisual.SetActive(powered);
            if (objectives) objectives.ReportRisk(this, 0);
        }

        public bool InVisibleBeam(Vector3 point)
        {
            if (!IsPowered || !beamLight || !beamLight.enabled) return false;
            Vector3 delta = point - beamLight.transform.position;
            float distance = delta.magnitude;
            if (distance > Mathf.Min(detectionRange, beamLight.range) || distance < .1f) return false;
            if (Vector3.Angle(beamLight.transform.forward, delta) > beamLight.spotAngle * .5f) return false;
            int count = Physics.RaycastNonAlloc(beamLight.transform.position, delta.normalized, sightHits,
                distance, sightMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Transform hit = sightHits[i].transform;
                if (!hit || hit.IsChildOf(transform) || (player && hit.IsChildOf(player.transform))) continue;
                return false;
            }
            return true;
        }
    }
}

