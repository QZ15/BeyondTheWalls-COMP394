using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace BTW
{
    [RequireComponent(typeof(Animator))]
    public sealed class BTWVillageRigMotion : MonoBehaviour
    {
        public BTWPlayerController player;
        public NavMeshAgent agent;
        public bool smoothLocomotion;
        public BTWGuardPatrol guard;
        Animator animator;
        BTWInteractor interactor;
        string previousState;
        float interactionUntil;
        [Header("Original clip gait at source scale (metres per second)")]
        [Min(.1f)] public float nativeWalk = .94f, nativeCrouch = .71f;
        // The authored sprint cycle must plant faster than the calibrated walk at campaign speed.
        [Min(.1f)] public float nativeSprint = 4.4f;
        float actorScale = 1, playbackSpeed = 1f;
        const string Walk = "Walk", Run = "Run", Idle = "Idle", CrouchWalk = "CrouchWalk";

        void Awake()
        {
            animator = GetComponent<Animator>();
            animator.applyRootMotion = false;
            if (player) interactor = player.GetComponent<BTWInteractor>();
        }

        BTWFieldKit fieldKit;
        Transform upperArm, forearm, hand, head;
        Transform chest;
        GameObject heldStone;
        float poseWeight, reachStart = -10;
        Vector3 reachPoint;
        void Start()
        {
            if (!animator || !animator.isHuman) return;
            head = animator.GetBoneTransform(HumanBodyBones.Head);
            var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            var ankle = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            // The source animation rig has 0.813 m of standing hip-to-ankle height.
            if (hips && ankle) actorScale = Mathf.Clamp((hips.position.y - ankle.position.y) / .813f, .55f, 1.65f);
            if (!player) return;
            chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            fieldKit = player.GetComponent<BTWFieldKit>();
            upperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            forearm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            if (hand && fieldKit)
            {
                heldStone = new GameObject("Stone in hand");
                heldStone.transform.SetParent(hand,false);
                // FBX bone hierarchies can carry import scale. Keep the stone palm-sized in world space.
                Vector3 scale = hand.lossyScale;
                heldStone.transform.localScale = new Vector3(1/Mathf.Max(.001f,Mathf.Abs(scale.x)),
                    1/Mathf.Max(.001f,Mathf.Abs(scale.y)),1/Mathf.Max(.001f,Mathf.Abs(scale.z)));
                BTWFieldPlacement.AddStoneVisual(heldStone.transform,.092f);
                heldStone.SetActive(false);
            }
        }

        void LateUpdate()
        {
            if (Time.deltaTime <= 0) return;
            if (guard && head && (guard.State == BTWGuardPatrol.Behaviour.Investigating || guard.State == BTWGuardPatrol.Behaviour.Suspicious))
            {
                Vector3 gaze = guard.LastKnownPosition - guard.transform.position;
                float yaw = Vector3.SignedAngle(guard.transform.forward, Vector3.ProjectOnPlane(gaze, Vector3.up), Vector3.up);
                head.rotation = Quaternion.AngleAxis(Mathf.Clamp(yaw, -28, 28), Vector3.up) * head.rotation;
            }
            if (!fieldKit || !upperArm || !forearm || !hand) return;
            float reachTime = (Time.time-reachStart)/.60f;
            if (reachTime >= 0 && reachTime < 1 && !player.ControlsLocked && !player.IsAiming)
            {
                float weight = Mathf.Sin(reachTime*Mathf.PI);
                if (chest) chest.rotation = Quaternion.AngleAxis(16*weight,player.transform.right) * chest.rotation;
                PoseSegment(upperArm,forearm,reachPoint-upperArm.position,weight*.74f);
                PoseSegment(forearm,hand,reachPoint-forearm.position,weight*.78f);
            }
            else if (!player.IsMoving && !player.IsAiming && !player.ControlsLocked && head)
            {
                float phase = Mathf.Repeat(Time.time,14)/14;
                float glance = phase < .36f ? Mathf.Sin(phase/.36f*Mathf.PI) : 0;
                head.rotation = Quaternion.AngleAxis(glance*9,Vector3.up) * head.rotation;
            }
            bool throwing = fieldKit.Busy;
            bool showStone = player.CharacterVisible && (player.IsAiming || throwing) && fieldKit.Stones > 0 &&
                (!throwing || Time.time-fieldKit.ThrowTime < fieldKit.releaseDelay);
            if (heldStone && heldStone.activeSelf != showStone) heldStone.SetActive(showStone);
            poseWeight = Mathf.MoveTowards(poseWeight, player.IsAiming || throwing ? 1 : 0, Time.deltaTime * 8);
            if (poseWeight <= 0) return;
            float release = throwing ? Mathf.SmoothStep(0, 1, (Time.time-fieldKit.ThrowTime-.08f)/.17f) : 0;
            Vector3 upper = Vector3.Lerp(new Vector3(.68f,.18f,-.60f),new Vector3(.23f,.40f,.88f),release);
            Vector3 lower = Vector3.Lerp(new Vector3(-.16f,.94f,.22f),new Vector3(-.08f,-.07f,.98f),release);
            PoseSegment(upperArm, forearm, player.transform.TransformDirection(upper), poseWeight);
            PoseSegment(forearm, hand, player.transform.TransformDirection(lower), poseWeight);
        }

        static void PoseSegment(Transform bone, Transform child, Vector3 direction, float weight)
        {
            var correction = Quaternion.FromToRotation(child.position-bone.position,direction);
            bone.rotation = Quaternion.Slerp(Quaternion.identity,correction,weight) * bone.rotation;
        }

        void OnEnable()
        {
            previousState = null;
            interactionUntil = 0;
            if (smoothLocomotion && interactor) interactor.InteractionAccepted += OnAcceptedInteraction;
        }

        void OnDisable()
        {
            if (interactor) interactor.InteractionAccepted -= OnAcceptedInteraction;
        }

        void OnAcceptedInteraction()
        {
            interactionUntil = Time.time + .65f;
            if (interactor && interactor.Current && interactor.Current.IsFieldSupply)
            { reachStart = Time.time; reachPoint = interactor.Current.transform.position; }
        }

        void Update()
        {
            if (!smoothLocomotion && player && !player.ControlsLocked && !player.Crouched && interactor && interactor.Current &&
                Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
                interactionUntil = Time.time + .75f;

            if (smoothLocomotion)
            {
                UpdateBlendedMotion();
                return;
            }
            string state = player
                ? PlayerState()
                : agent && agent.isOnNavMesh && agent.velocity.sqrMagnitude > .03f ? "Walk" : "Idle";
            if (state == previousState) return;
            previousState = state;
            animator.CrossFadeInFixedTime(state, .13f);
        }

        void UpdateBlendedMotion()
        {
            float guardSpeed = agent && agent.isOnNavMesh ? agent.velocity.magnitude : 0;
            string state = player ? PlayerState() : guardSpeed > 2.1f ? Run : guardSpeed > (previousState == Walk ? .10f : .19f) ? Walk : Idle;
            float actual = player ? player.GroundSpeed : guardSpeed;
            float reference = actorScale * (state == Run ? nativeSprint : state == CrouchWalk ? nativeCrouch : nativeWalk);
            float targetRate = state == Walk || state == Run || state == CrouchWalk
                ? Mathf.Clamp(actual / Mathf.Max(.1f, reference), .40f, 2.15f) : 1;
            playbackSpeed = Mathf.Lerp(playbackSpeed, targetRate, 1 - Mathf.Exp(-Time.deltaTime * 12));
            animator.speed = playbackSpeed;
            if (state == previousState) return;
            bool preserveStride = (state == Walk || state == Run) && (previousState == Walk || previousState == Run);
            if (preserveStride)
            {
                float phase = Mathf.Repeat(animator.GetCurrentAnimatorStateInfo(0).normalizedTime, 1);
                animator.CrossFade(state, .15f, 0, phase);
            }
            else
            {
                bool stanceChange = state.StartsWith("Crouch") || (previousState?.StartsWith("Crouch") ?? false);
                float transition = previousState == null ? 0 : stanceChange ? .18f : .13f;
                if (guard && guard.Suspicion > .18f && state == Idle) transition = .095f;
                animator.CrossFadeInFixedTime(state, transition);
            }
            previousState = state;
        }

        string PlayerState()
        {
            if (player.ControlsLocked) return "Idle";
            if (Time.time < interactionUntil && !player.IsMoving && !player.Crouched) return "Interact";
            if (player.Crouched) return player.IsMoving ? "CrouchWalk" : "CrouchIdle";
            if (Time.time < interactionUntil && (!smoothLocomotion || !player.IsMoving)) return "Interact";
            if (smoothLocomotion && player.IsMoving) interactionUntil = 0;
            if (player.IsSprinting) return "Run";
            return player.IsMoving ? "Walk" : "Idle";
        }
    }
}
