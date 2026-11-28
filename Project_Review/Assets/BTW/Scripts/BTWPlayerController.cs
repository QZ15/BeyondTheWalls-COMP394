using UnityEngine;
using UnityEngine.InputSystem;

namespace BTW
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class BTWPlayerController : MonoBehaviour
    {
        public Camera playerCamera;
        public Transform cameraPivot;
        public float standingEyeHeight = 1.38f;
        public float crouchingEyeHeight = .88f;
        public float standingHeight = 1.55f;
        public float crouchingHeight = 1.08f;
        public float walkSpeed = 2.25f;
        public float crouchSpeed = 1.15f;
        public float sprintSpeed = 3.8f;
        public float mouseSensitivity = .085f;
        public LayerMask collisionMask = ~0;
        public bool captureCursorOnStart = true;
        public Vector3 thirdPersonOffset;
        public Transform characterVisual;
        public bool animateCrouchWithRig;

        public bool Crouched { get; private set; }
        public bool IsMoving { get; private set; }
        public bool IsSprinting { get; private set; }
        public bool ControlsLocked { get; set; }
        public float Stamina { get; private set; } = 1f;
        public float StaminaVisibility { get; private set; }
        public Vector3 EyePosition => thirdPersonOffset != Vector3.zero && cameraPivot ? cameraPivot.position :
            playerCamera ? playerCamera.transform.position : transform.position + Vector3.up * standingEyeHeight;

        [Min(0)] public float hideVisualDistance = .46f, revealVisualDistance = .61f;
        public bool CharacterVisible { get; private set; } = true;
        Renderer[] visualRenderers;
        CharacterController capsule;
        BTWShoulderCamera shoulderCamera;
        readonly Collider[] standingHits = new Collider[24];
        readonly RaycastHit[] boomHits = new RaycastHit[16];
        float verticalSpeed;
        float pitch;
        [Header("Locomotion")]
        [Min(.1f)] public float acceleration = 9, braking = 14, directionChange = 15;
        [Min(1)] public float turnDegrees = 460;
        [Min(.1f)] public float stanceRate = 3.5f;
        [Min(0)] public float regenerationDelay = .75f, staminaDrain = .17f, staminaRecovery = .16f;
        [Range(.05f, .8f)] public float sprintRecoveryThreshold = .26f;
        Vector3 velocity;
        Quaternion facing, modelAlignment;
        float recoverAfter, aimBlend;
        bool exhausted;
        public float GroundSpeed { get; private set; }
        public bool IsAiming { get; internal set; }
        public bool CampaignControls { get; internal set; }
        public Vector3 TravelDirection => velocity.normalized;

        void Awake()
        {
            capsule = GetComponent<CharacterController>();
            shoulderCamera = GetComponent<BTWShoulderCamera>();
            capsule.radius = .25f;
            capsule.height = standingHeight;
            capsule.center = Vector3.up * (standingHeight * .5f);
            capsule.stepOffset = .22f;
            capsule.slopeLimit = 44;
            capsule.skinWidth = .035f;
            if (!playerCamera) playerCamera = GetComponentInChildren<Camera>();
            if (!cameraPivot && playerCamera) cameraPivot = playerCamera.transform;
            if (cameraPivot) cameraPivot.localPosition = new Vector3(0, standingEyeHeight, 0);
            visualRenderers = characterVisual ? characterVisual.GetComponentsInChildren<Renderer>(true) : System.Array.Empty<Renderer>();
            facing = transform.rotation;
            modelAlignment = characterVisual ? Quaternion.Inverse(facing) * characterVisual.rotation : Quaternion.identity;
        }

        void Start()
        {
            if (captureCursorOnStart && !ControlsLocked) SetCursorCaptured(true);
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (keyboard == null) return;

            if (!CampaignControls && keyboard.escapeKey.wasPressedThisFrame) SetCursorCaptured(Cursor.lockState != CursorLockMode.Locked);
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && !ControlsLocked && Cursor.lockState != CursorLockMode.Locked)
                SetCursorCaptured(true);

            bool active = !ControlsLocked && Cursor.lockState == CursorLockMode.Locked;
            if (!active)
            {
                IsMoving = IsSprinting = IsAiming = false;
                velocity = Vector3.zero;
                GroundSpeed = 0;
                StaminaVisibility = Mathf.MoveTowards(StaminaVisibility, 0, Time.deltaTime * 2);
                return;
            }

            if (mouse != null)
            {
                Vector2 look = mouse.delta.ReadValue() * (mouseSensitivity * BTWPreferences.Sensitivity);
                transform.Rotate(0, look.x, 0);
                pitch = Mathf.Clamp(pitch + look.y * (BTWPreferences.InvertY ? 1 : -1), -65, 72);
                if (cameraPivot) cameraPivot.localRotation = Quaternion.Euler(pitch, 0, 0);
            }

            bool wantsCrouch = keyboard.cKey.isPressed ||
                (Application.platform != RuntimePlatform.WebGLPlayer && keyboard.leftCtrlKey.isPressed);
            Crouched = wantsCrouch || (capsule.height < standingHeight - .001f && !CanStand());
            float targetHeight = Crouched ? crouchingHeight : standingHeight;
            capsule.height = Mathf.MoveTowards(capsule.height, targetHeight, Time.deltaTime * stanceRate);
            capsule.center = Vector3.up * (capsule.height * .5f);
            if (cameraPivot)
            {
                Vector3 local = cameraPivot.localPosition;
                local.y = Mathf.Lerp(local.y, Crouched ? crouchingEyeHeight : standingEyeHeight, 12 * Time.deltaTime);
                cameraPivot.localPosition = local;
            }

            Vector2 input = Vector2.zero;
            if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) input.y += 1;
            if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) input.y -= 1;
            if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) input.x += 1;
            if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) input.x -= 1;
            input = Vector2.ClampMagnitude(input, 1);
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            bool intent = input.sqrMagnitude > .01f;
            bool sprint = intent && !Crouched && !IsAiming && !exhausted && keyboard.leftShiftKey.isPressed;
            float speed = Crouched ? crouchSpeed : IsAiming ? walkSpeed * .62f : sprint ? sprintSpeed : walkSpeed;
            Vector3 wish = transform.TransformDirection(new Vector3(input.x, 0, input.y)) * speed;
            float rate = !intent ? braking : Vector3.Dot(wish, velocity) < 0 ? directionChange : acceleration;
            velocity = Vector3.MoveTowards(velocity, wish, rate * dt);
            if (capsule.isGrounded && verticalSpeed < 0)
                verticalSpeed = -Mathf.Max(2, velocity.magnitude * Mathf.Tan(capsule.slopeLimit * Mathf.Deg2Rad));
            verticalSpeed = Mathf.Max(verticalSpeed - 19 * dt, -30);
            Vector3 before = transform.position;
            CollisionFlags flags = capsule.Move((velocity + Vector3.up * verticalSpeed) * dt);
            Vector3 travel = Vector3.ProjectOnPlane(transform.position - before, Vector3.up) / dt;
            GroundSpeed = travel.magnitude;
            if ((flags & CollisionFlags.Sides) != 0) velocity = Vector3.ClampMagnitude(travel, speed);
            IsMoving = GroundSpeed > (IsMoving ? .07f : .13f);
            IsSprinting = sprint && GroundSpeed > walkSpeed * 1.04f;
            if (IsSprinting)
            {
                Stamina = Mathf.Max(0, Stamina - dt * staminaDrain);
                recoverAfter = Time.time + regenerationDelay;
                if (Stamina <= .001f) exhausted = true;
            }
            else if (Time.time >= recoverAfter)
            {
                Stamina = Mathf.Min(1, Stamina + dt * staminaRecovery);
                if (Stamina >= sprintRecoveryThreshold) exhausted = false;
            }
            StaminaVisibility = Mathf.MoveTowards(StaminaVisibility, Stamina < .99f ? 1 : 0, dt * 3);
            if (characterVisual)
            {
                Vector3 heading = IsAiming ? transform.forward : intent ? wish : travel;
                if (heading.sqrMagnitude > .02f)
                    facing = Quaternion.RotateTowards(facing, Quaternion.LookRotation(heading), turnDegrees * dt);
                characterVisual.rotation = facing * modelAlignment;
            }
        }

        bool CanStand()
        {
            Vector3 lower = transform.position + Vector3.up * Mathf.Max(capsule.radius, capsule.height - capsule.radius);
            Vector3 upper = transform.position + Vector3.up * (standingHeight - capsule.radius);
            int count = Physics.OverlapCapsuleNonAlloc(lower, upper, capsule.radius * .94f, standingHits,
                collisionMask, QueryTriggerInteraction.Ignore);
            if (count == standingHits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                if (standingHits[i] && !standingHits[i].transform.IsChildOf(transform)) return false;
            }
            return true;
        }

        void LateUpdate()
        {
            if (thirdPersonOffset == Vector3.zero || !cameraPivot || !playerCamera) return;
            float length;
            aimBlend = Mathf.MoveTowards(aimBlend, IsAiming ? 1 : 0, Time.deltaTime * 5);
            if (shoulderCamera && shoulderCamera.isActiveAndEnabled)
                length = shoulderCamera.Follow(playerCamera, cameraPivot, Vector3.Lerp(thirdPersonOffset, thirdPersonOffset * .78f + Vector3.right * .10f, aimBlend), collisionMask, IsSprinting);
            else
                length = PositionLegacyCamera();
            UpdateCharacterFraming(length);
        }

        float PositionLegacyCamera()
        {
            float length = thirdPersonOffset.magnitude;
            Vector3 direction = cameraPivot.TransformDirection(thirdPersonOffset / length);
            Vector3 anchor = cameraPivot.position;
            int count = Physics.SphereCastNonAlloc(anchor, .16f, direction, boomHits, length, collisionMask,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (boomHits[i].distance < length && !boomHits[i].transform.IsChildOf(transform))
                    length = Mathf.Max(.06f, boomHits[i].distance - .07f);
            playerCamera.transform.position = anchor + direction * length;
            return length;
        }

        void UpdateCharacterFraming(float length)
        {
            if (characterVisual)
            {
                bool visible = length > (CharacterVisible ? hideVisualDistance : Mathf.Max(hideVisualDistance,revealVisualDistance));
                if (visible != CharacterVisible)
                {
                    CharacterVisible = visible;
                    foreach (var mesh in visualRenderers) if (mesh) mesh.forceRenderingOff = !visible;
                }
                if (!animateCrouchWithRig)
                {
                    var scale = characterVisual.localScale;
                    scale.y = capsule.height / standingHeight;
                    characterVisual.localScale = scale;
                }
            }
        }

        public static void SetCursorCaptured(bool captured)
        {
            Cursor.lockState = captured ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !captured;
        }

        public void RestoreStamina() { Stamina = 1f; exhausted = false; }

        public void Teleport(Vector3 feetPosition)
        {
            bool enabledBefore = capsule.enabled;
            capsule.enabled = false;
            transform.position = feetPosition;
            capsule.enabled = enabledBefore;
            verticalSpeed = -2;
            velocity = Vector3.zero;
            if (shoulderCamera) shoulderCamera.ResetPose();
        }

        void OnDisable()
        {
            if (Cursor.lockState == CursorLockMode.Locked) SetCursorCaptured(false);
        }
    }
}
