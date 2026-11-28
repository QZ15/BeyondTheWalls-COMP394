using UnityEngine;
using UnityEngine.InputSystem;

namespace BTW
{
    [RequireComponent(typeof(BTWPlayerController))]
    public sealed class BTWInteractor : MonoBehaviour
    {
        public float reach = 2.4f;
        public LayerMask interactionMask = ~0;
        public event System.Action InteractionAccepted;
        public BTWInteractable Current { get; private set; }
        BTWPlayerController player;
        readonly RaycastHit[] hits = new RaycastHit[32];

        readonly Collider[] nearby = new Collider[24];
        BTWFieldKit kit;
        void Start() => kit = GetComponent<BTWFieldKit>();

        void Awake() { player = GetComponent<BTWPlayerController>(); }

        void Update()
        {
            Current = null;
            if (!player || !player.playerCamera || player.ControlsLocked || player.IsAiming || (kit && kit.Busy) || Cursor.lockState != CursorLockMode.Locked) return;
            Ray ray = player.playerCamera.ViewportPointToRay(new Vector3(.5f, .5f));
            bool thirdPerson = player.thirdPersonOffset != Vector3.zero;
            float cameraDistance = thirdPerson ? Vector3.Distance(ray.origin, player.EyePosition) : 0;
            int count = Physics.RaycastNonAlloc(ray, hits, reach + cameraDistance, interactionMask, QueryTriggerInteraction.Collide);
            float nearest = float.PositiveInfinity;
            Collider nearestCollider = null;
            Vector3 nearestPoint = default;
            for (int i = 0; i < count; i++)
            {
                if (!hits[i].collider || hits[i].collider.transform.IsChildOf(transform)) continue;
                // Exit and route triggers should not obscure medicine or other solid interaction targets.
                if (hits[i].collider.isTrigger && !hits[i].collider.GetComponentInParent<BTWInteractable>()) continue;
                if (hits[i].distance >= nearest) continue;
                nearest = hits[i].distance;
                nearestCollider = hits[i].collider;
                nearestPoint = hits[i].point;
            }
            if (nearestCollider)
            {
                var candidate = nearestCollider.GetComponentInParent<BTWInteractable>();
                if (candidate && candidate.CanUse &&
                    (!thirdPerson || WithinPlayerReach(nearestCollider, nearestPoint)))
                    Current = candidate;
            }
            if (kit && (!Current || Current.IsFieldSupply))
            {
                Vector3 eye = player.EyePosition;
                int n = Physics.OverlapSphereNonAlloc(eye, reach, nearby, interactionMask, QueryTriggerInteraction.Collide);
                float best = Current ? 0 : float.PositiveInfinity;
                for (int i = 0; i < n; i++)
                {
                    var col = nearby[i];
                    var item = col.GetComponentInParent<BTWInteractable>();
                    if (!item || !item.CanUse) continue;
                    Vector3 point = col.ClosestPoint(eye);
                    Vector3 toItem = col.bounds.center - ray.origin;
                    float alignment = Vector3.Dot(ray.direction,toItem.normalized);
                    if (!item.IsFieldSupply && alignment < .95f) continue;
                    float distance = (point - eye).sqrMagnitude;
                    if (!item.IsFieldSupply) distance -= reach * reach + alignment;
                    if (distance >= best || Vector3.Dot(transform.forward, point - transform.position) < -.20f ||
                        !WithinPlayerReach(col, point)) continue;
                    Current = item; best = distance;
                }
            }
            if (Current && Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
            {
                var target = Current;
                bool alreadyUsed = target.Used;
                target.Interact();
                if (!alreadyUsed && target.Used) InteractionAccepted?.Invoke();
            }
        }

        bool WithinPlayerReach(Collider target, Vector3 point)
        {
            Vector3 eye = player.EyePosition;
            Vector3 delta = point - eye;
            if (delta.sqrMagnitude > reach * reach) return false;
            int blockers = Physics.RaycastNonAlloc(eye, delta.normalized, hits, delta.magnitude, interactionMask,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < blockers; i++)
                if (hits[i].collider != target && !hits[i].transform.IsChildOf(transform)) return false;
            return true;
        }
    }
}
