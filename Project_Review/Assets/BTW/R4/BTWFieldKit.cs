using UnityEngine;
using UnityEngine.InputSystem;

namespace BTW
{
    [DefaultExecutionOrder(-30)]
    [RequireComponent(typeof(BTWPlayerController))]
    public sealed class BTWFieldKit : MonoBehaviour
    {
        [Range(1, 6)] public int capacity = 3;
        public float throwReach = 13, releaseDelay = .19f;
        public int Stones { get; private set; }
        public float Health { get; private set; } = 1;
        public float ThrowTime { get; private set; } = -10;
        public bool Busy => Time.time - ThrowTime < .49f;
        public Vector3 Landing { get; private set; }
        public bool ClearRelease { get; private set; }
        public bool HasLanding { get; private set; }
        public event System.Action<BTWInteractable> Collected;
        BTWPlayerController player;
        BTWObjectiveState objectives;
        Vector3 origin, launch;
        bool pending;
        readonly RaycastHit[] hits = new RaycastHit[16];

        void Awake() { player = GetComponent<BTWPlayerController>(); objectives = FindFirstObjectByType<BTWObjectiveState>(); }

        public bool CanCollect(BTWInteractable.InteractionKind kind) =>
            !player.ControlsLocked && !Busy && (kind != BTWInteractable.InteractionKind.Stone || Stones < capacity);

        public bool Collect(BTWInteractable item)
        {
            if (item.Used || !CanCollect(item.kind)) return false;
            if (item.kind == BTWInteractable.InteractionKind.Stone) Stones++;
            else if (item.kind == BTWInteractable.InteractionKind.Water) player.RestoreStamina();
            else Health = Mathf.Min(1, Health + .42f);
            Collected?.Invoke(item);
            objectives.Notify(item.kind == BTWInteractable.InteractionKind.Stone ? $"Stone packed   {Stones} / {capacity}" :
                item.kind == BTWInteractable.InteractionKind.Water ? "Water recovered. Stamina restored." : "Food recovered. Health restored.", 2);
            Sound(BTWCampaignConfig.Current.pickup, player.EyePosition, .55f);
            return true;
        }

        public void Hurt(float amount)
        {
            if (player.ControlsLocked || amount <= 0) return;
            Health = Mathf.Max(0, Health - amount);
            if (Health <= 0) objectives.Caught("Exhausted by the crossing, you could go no further.");
        }

        public void CancelAim() { pending = false; player.IsAiming = false; ThrowTime = -10; HasLanding = false; }

        void Update()
        {
            if (player.ControlsLocked || Time.timeScale <= 0 || Cursor.lockState != CursorLockMode.Locked)
            { CancelAim(); return; }
            var mouse = Mouse.current;
            player.IsAiming = Stones > 0 && mouse != null && mouse.rightButton.isPressed;
            if (pending && Time.time >= ThrowTime + releaseDelay)
            {
                pending = false;
                CalculateThrow();
                if (ClearRelease) Release();
            }
            if (!player.IsAiming || !mouse.rightButton.isPressed) return;
            CalculateThrow();
            if (mouse.leftButton.wasPressedThisFrame && ClearRelease && !Busy)
            { pending = true; ThrowTime = Time.time; }
        }

        void CalculateThrow()
        {
            var view = player.playerCamera;
            Ray sight = view.ViewportPointToRay(new Vector3(.5f, .5f));
            Vector3 eye = player.EyePosition;
            origin = eye + transform.right * .30f + transform.forward * .29f - Vector3.up * .12f;
            Vector3 reach = origin - eye;
            ClearRelease = !FirstHit(eye, reach.normalized, reach.magnitude + .06f, .06f, out _);
            float range = throwReach + Vector3.Distance(sight.origin, eye);
            Vector3 target = FirstHit(sight.origin, sight.direction, range, 0, out var aimHit) ? aimHit.point : sight.GetPoint(range);
            Vector3 offset = Vector3.ClampMagnitude(target - origin, throwReach);
            float duration = Mathf.Clamp(offset.magnitude / 10f, .35f, 1.35f);
            launch = offset / duration - Physics.gravity * (.5f * duration);
            Vector3 previous = origin;
            HasLanding = false;
            for (int i = 1; i <= 16; i++)
            {
                float t = i * .14f;
                Vector3 next = origin + launch * t + .5f * Physics.gravity * t * t;
                Vector3 leg = next - previous;
                if (FirstHit(previous, leg.normalized, leg.magnitude, .054f, out var hit))
                { Landing = hit.point; HasLanding = true; break; }
                previous = next;
            }
        }

        bool FirstHit(Vector3 start, Vector3 dir, float distance, float radius, out RaycastHit nearest)
        {
            int count = radius > 0 ? Physics.SphereCastNonAlloc(start, radius, dir, hits, distance, player.collisionMask, QueryTriggerInteraction.Ignore)
                : Physics.RaycastNonAlloc(start, dir, hits, distance, player.collisionMask, QueryTriggerInteraction.Ignore);
            float best = float.PositiveInfinity;
            nearest = default;
            for (int i = 0; i < count; i++)
                if (!hits[i].transform.IsChildOf(transform) && hits[i].distance < best)
                { nearest = hits[i]; best = nearest.distance; }
            return best < float.PositiveInfinity;
        }

        void Release()
        {
            var projectile = new GameObject("Thrown stone");
            projectile.transform.position = origin;
            var collider = projectile.AddComponent<SphereCollider>();
            collider.radius = .054f;
            Physics.IgnoreCollision(collider, player.GetComponent<CharacterController>());
            BTWFieldPlacement.AddStoneVisual(projectile.transform, .118f);
            var body = projectile.AddComponent<Rigidbody>();
            body.mass = .09f;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.linearVelocity = launch;
            projectile.AddComponent<BTWThrownStone>();
            Stones--;
            Sound(BTWCampaignConfig.Current.rustle, origin, .38f);
            Destroy(projectile, 5);
        }

        public static void Sound(AudioClip clip, Vector3 point, float gain)
        {
            if (clip) AudioSource.PlayClipAtPoint(clip, point, gain * BTWPreferences.Effects);
        }
    }
}
