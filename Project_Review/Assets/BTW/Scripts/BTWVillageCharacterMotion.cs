using UnityEngine;

namespace BTW
{
    public sealed class BTWVillageCharacterMotion : MonoBehaviour
    {
        public Transform leftLeg, rightLeg, leftArm, rightArm;
        Vector3 previousPosition;
        float phase;
        float stride;

        void OnEnable() => previousPosition = transform.position;

        void LateUpdate()
        {
            float delta = Time.deltaTime;
            if (delta <= 0) return;
            var position = transform.position;
            var velocity = position - previousPosition;
            previousPosition = position;
            velocity.y = 0;
            float speed = Mathf.Min(velocity.magnitude / delta, 4.2f);
            float target = Mathf.InverseLerp(.12f, 2.3f, speed);
            stride = Mathf.MoveTowards(stride, target, delta * 5);
            phase += delta * Mathf.Lerp(5, 13, target);
            float swing = Mathf.Sin(phase) * stride;
            leftLeg.localRotation = Quaternion.Euler(swing * 31, 0, 0);
            rightLeg.localRotation = Quaternion.Euler(-swing * 31, 0, 0);
            leftArm.localRotation = Quaternion.Euler(-swing * 23, 0, 0);
            rightArm.localRotation = Quaternion.Euler(swing * 23, 0, 0);
        }
    }
}
