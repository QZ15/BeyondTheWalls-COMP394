using UnityEngine;

namespace BTW
{
    [DisallowMultipleComponent]
    public sealed class BTWShoulderCamera : MonoBehaviour
    {
        [Range(.01f,.3f)] public float followTime = .075f;
        [Range(.01f,.2f)] public float turnTime = .032f;
        [Range(.01f,.5f)] public float restoreTime = .16f;
        [Range(.08f,.35f)] public float collisionRadius = .18f;
        [Min(0)] public float clearance = .08f;
        [Range(0,8)] public float sprintFov = 3f;

        readonly RaycastHit[] sweepHits = new RaycastHit[24];
        readonly Collider[] overlaps = new Collider[16];
        Vector3 smoothedAnchor;
        Quaternion smoothedRotation;
        Camera initializedCamera;
        float normalFov;
        float boomLength;
        float boomVelocity;
        bool cut = true;

        void OnEnable() => ResetPose();
        public void ResetPose() => cut = true;

        public float Follow(Camera camera, Transform pivot, Vector3 offset, LayerMask mask, bool sprinting)
        {
            float delta = Time.deltaTime;
            Vector3 anchor = pivot.position;
            Quaternion rotation = pivot.rotation;
            float nominalLength = offset.magnitude;
            if (initializedCamera != camera)
            {
                initializedCamera = camera;
                normalFov = camera.fieldOfView;
                cut = true;
            }
            if (cut || (smoothedAnchor - anchor).sqrMagnitude > 2)
            {
                smoothedAnchor = anchor;
                smoothedRotation = rotation;
                boomLength = nominalLength;
                boomVelocity = 0;
                cut = false;
            }
            else
            {
                smoothedAnchor = Vector3.Lerp(smoothedAnchor, anchor, Damp(delta, followTime));
                smoothedAnchor = Vector3.MoveTowards(anchor, smoothedAnchor, .18f);
                smoothedRotation = Quaternion.Slerp(smoothedRotation, rotation, Damp(delta, turnTime));
                smoothedRotation = Quaternion.RotateTowards(rotation, smoothedRotation, 4f);
            }

            // The live pivot is the cast origin. A damped origin can be on the wrong side of a wall.
            Vector3 path = smoothedAnchor + smoothedRotation * offset - anchor;
            float length = path.magnitude;
            Vector3 direction = path / Mathf.Max(.001f, length);
            float available = ClearDistance(anchor, direction, length, mask);
            if (available < boomLength)
            {
                boomLength = available;
                boomVelocity = 0;
            }
            else
                boomLength = Mathf.SmoothDamp(boomLength, available, ref boomVelocity, restoreTime, Mathf.Infinity, delta);

            Vector3 cameraPoint = anchor + direction * boomLength;
            if (OverlapsWorld(cameraPoint, mask))
            {
                // Sphere casts can omit geometry they start inside. Retest short, aligned samples.
                float testLength = boomLength;
                for (int sample = 0; sample < 6; sample++)
                {
                    testLength *= .67f;
                    var testPoint = anchor + direction * testLength;
                    if (OverlapsWorld(testPoint, mask)) continue;
                    boomLength = testLength;
                    cameraPoint = testPoint;
                    break;
                }
                if (OverlapsWorld(cameraPoint, mask))
                {
                    boomLength = 0;
                    cameraPoint = anchor;
                }
                boomVelocity = 0;
            }
            camera.transform.SetPositionAndRotation(cameraPoint, smoothedRotation);
            camera.fieldOfView = Mathf.Lerp(camera.fieldOfView, normalFov + (sprinting ? sprintFov : 0), Damp(delta, .22f));
            return boomLength;
        }

        float ClearDistance(Vector3 anchor, Vector3 direction, float length, LayerMask mask)
        {
            int count = Physics.SphereCastNonAlloc(anchor, collisionRadius, direction, sweepHits, length, mask,
                QueryTriggerInteraction.Ignore);
            float safe = length;
            for (int i = 0; i < count; i++)
            {
                if (sweepHits[i].transform.IsChildOf(transform)) continue;
                safe = Mathf.Min(safe, Mathf.Max(0, sweepHits[i].distance - clearance));
            }
            return safe;
        }

        bool OverlapsWorld(Vector3 position, LayerMask mask)
        {
            int count = Physics.OverlapSphereNonAlloc(position, collisionRadius, overlaps, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (!overlaps[i].transform.IsChildOf(transform)) return true;
            return false;
        }

        static float Damp(float delta, float time) => 1 - Mathf.Exp(-delta / Mathf.Max(.001f, time));
    }
}
