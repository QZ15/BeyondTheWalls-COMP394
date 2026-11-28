using System;
using UnityEngine;
using UnityEngine.AI;

namespace BTW
{
    [RequireComponent(typeof(AudioSource))]
    public sealed class BTWFootstepAudio : MonoBehaviour
    {
        [Serializable]
        public struct TerrainSurface
        {
            public TerrainLayer layer;
            public BTWStepSurface surface;
        }

        public BTWSceneAudio sound;
        public BTWPlayerController player;
        public AudioClip[] stone, dirt, wood;
        public TerrainSurface[] terrainSurfaces;
        public AudioClip landing;
        public LayerMask groundMask = ~0;
        public BTWStepSurface defaultSurface = BTWStepSurface.Stone;
        [Min(.1f)] public float walkStep = 1.02f, sprintStep = 1.46f, crouchStep = .73f;
        [Range(0, 1)] public float level = .55f;

        AudioSource source;
        float sourceGain;
        CharacterController controller;
        NavMeshAgent agent;
        Vector3 previousPosition;
        float stepDistance, lowestAirSpeed;
        bool wasGrounded;
        readonly RaycastHit[] hits = new RaycastHit[12];

        Transform leftFoot, rightFoot;
        Animator rig;
        static readonly AudioClip[][] Recorded = new AudioClip[5][];
        readonly AudioClip[] lastSample = new AudioClip[5];
        readonly AudioClip[] earlierSample = new AudioClip[5];
        int previousGait;
        float previousPhase, lastStep, frozenPhaseTime;
        bool fallbackRight;
        void Start()
        {
            rig = GetComponentInChildren<Animator>();
            if (!rig || !rig.isHuman) return;
            leftFoot = rig.GetBoneTransform(HumanBodyBones.LeftFoot);
            rightFoot = rig.GetBoneTransform(HumanBodyBones.RightFoot);
        }

        // Contacts measured on the imported UAL walk, sprint and crouch cycles.
        static readonly int Walk = Animator.StringToHash("Walk"), Run = Animator.StringToHash("Run"),
            CrouchWalk = Animator.StringToHash("CrouchWalk");

        static bool Crossed(float from, float to, float marker) =>
            Mathf.FloorToInt(to - marker) > Mathf.FloorToInt(from - marker);

        void Awake()
        {
            source = GetComponent<AudioSource>();
            sourceGain = source.volume;
            if (player) controller = player.GetComponent<CharacterController>();
            agent = GetComponent<NavMeshAgent>();
        }

        void OnEnable()
        {
            previousPosition = transform.position;
            wasGrounded = !controller || controller.isGrounded;
            stepDistance = lowestAirSpeed = 0;
            previousGait = 0;
            lastStep = float.NegativeInfinity;
        }

        void LateUpdate()
        {
            Vector3 movement = transform.position - previousPosition;
            previousPosition = transform.position;
            if (Time.deltaTime <= 0 || movement.sqrMagnitude > 2.25f || !sound || !sound.Ready ||
                (controller && player.ControlsLocked) || (agent && !agent.isOnNavMesh))
            {
                ResetCadence();
                lowestAirSpeed = 0;
                wasGrounded = !controller || controller.isGrounded;
                return;
            }
            bool grounded = !controller || controller.isGrounded;
            if (!grounded)
            {
                lowestAirSpeed = Mathf.Min(lowestAirSpeed, movement.y / Time.deltaTime);
                ResetCadence();
            }
            if (grounded && !wasGrounded && lowestAirSpeed < -1.8f)
                Play(landing, level * Mathf.Clamp01(-lowestAirSpeed / 5));
            if (grounded) lowestAirSpeed = 0;
            wasGrounded = grounded;
            movement.y = 0;
            if (!grounded || movement.magnitude < .10f * Time.deltaTime)
            {
                ResetCadence();
                return;
            }

            bool crouch = player && player.Crouched;
            bool sprint = player ? player.IsSprinting : movement.magnitude / Time.deltaTime > 2.1f;
            float distance = crouch ? crouchStep : sprint ? sprintStep : walkStep;
            stepDistance += movement.magnitude;
            if (!Footfall(distance, out var foot) || Time.time - lastStep < .115f) return;
            lastStep = Time.time;
            stepDistance = 0;
            var surface = GroundSurface(foot);
            var bank = Bank(surface);
            if (bank == null || bank.Length == 0) return;
            float stance = crouch ? .44f : sprint ? 1f : .71f;
            Play(Choose(bank, surface), level * stance * (player ? 1f : .8f));
        }

        void ResetCadence()
        {
            stepDistance = frozenPhaseTime = 0;
            previousGait = 0;
        }

        bool Footfall(float distance, out Transform foot)
        {
            foot = null;
            if (rig && rig.isActiveAndEnabled && leftFoot && rightFoot)
            {
                var state = rig.IsInTransition(0) && rig.GetAnimatorTransitionInfo(0).normalizedTime >= .5f
                    ? rig.GetNextAnimatorStateInfo(0) : rig.GetCurrentAnimatorStateInfo(0);
                int gait = state.shortNameHash;
                if (gait == Walk || gait == Run || gait == CrouchWalk)
                {
                    float phase = state.normalizedTime;
                    float from = previousPhase;
                    bool continuous = gait == previousGait && phase >= from && phase - from < .45f;
                    previousPhase = phase;
                    previousGait = gait;
                    frozenPhaseTime = continuous && phase == from ? frozenPhaseTime + Time.deltaTime : 0;
                    if (frozenPhaseTime < .24f)
                    {
                        if (!continuous || stepDistance < .10f) return false;
                        if (Crossed(from, phase, gait == CrouchWalk ? .99f : .985f)) foot = leftFoot;
                        else if (Crossed(from, phase, gait == Run ? .525f : .49f)) foot = rightFoot;
                        return foot != null;
                    }
                }
                else if (!rig.IsInTransition(0) && rig.isHuman && gait != 0)
                {
                    // An idle or interaction pose cannot emit a step.
                    ResetCadence();
                    return false;
                }
                else return false;
            }
            // The fallback is exclusive to an unavailable or culled animation clock.
            if (stepDistance < distance) return false;
            fallbackRight = !fallbackRight;
            foot = fallbackRight ? rightFoot : leftFoot;
            return true;
        }

        AudioClip[] Bank(BTWStepSurface surface)
        {
            int index = (int)surface;
            var clips = Recorded[index] ??= Resources.LoadAll<AudioClip>("Footfalls/" + surface);
            if (clips.Length != 0) return clips;
            var config = BTWCampaignConfig.Current;
            return surface switch
            {
                BTWStepSurface.Grass => config.grass,
                BTWStepSurface.Mud => config.mud,
                BTWStepSurface.Wood => wood,
                BTWStepSurface.Dirt => dirt,
                _ => stone
            };
        }

        AudioClip Choose(AudioClip[] bank, BTWStepSurface surface)
        {
            int s = (int)surface;
            int start = UnityEngine.Random.Range(0, bank.Length);
            AudioClip choice = bank[start];
            for (int i = 0; i < bank.Length; i++)
            {
                var candidate = bank[(start + i) % bank.Length];
                if (!candidate || (bank.Length > 1 && candidate == lastSample[s]) ||
                    (bank.Length > 2 && candidate == earlierSample[s])) continue;
                choice = candidate;
                break;
            }
            earlierSample[s] = lastSample[s];
            lastSample[s] = choice;
            return choice;
        }

        void Play(AudioClip clip, float gain)
        {
            if (!clip) return;
            // This dedicated voice retains the authored mixer group and 3D rolloff.
            source.Stop();
            source.pitch = UnityEngine.Random.Range(.985f, 1.015f);
            source.volume = sourceGain * gain * BTWPreferences.Effects;
            source.clip = clip;
            source.Play();
        }

        BTWStepSurface GroundSurface(Transform foot)
        {
            if (foot && Mathf.Abs(foot.position.y - transform.position.y) < .46f &&
                Probe(foot.position + Vector3.up * .16f, .62f, out var contact))
                return SurfaceAt(contact);
            return Probe(transform.position + Vector3.up * .25f, .75f, out var ground)
                ? SurfaceAt(ground) : defaultSurface;
        }

        bool Probe(Vector3 origin, float depth, out RaycastHit ground)
        {
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, hits,
                depth, groundMask, QueryTriggerInteraction.Ignore);
            ground = default;
            float distance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.transform.IsChildOf(transform) || hit.collider is CharacterController ||
                    (hit.rigidbody && !hit.rigidbody.isKinematic) || hit.distance >= distance) continue;
                distance = hit.distance;
                ground = hit;
            }
            return ground.collider;
        }

        BTWStepSurface SurfaceAt(RaycastHit ground)
        {
            var explicitSurface = ground.collider.GetComponentInParent<BTWSurfaceAudio>();
            if (ground.collider is TerrainCollider terrain && terrain.terrainData.alphamapLayers > 0)
            {
                var data = terrain.terrainData;
                Vector3 relative = ground.point - terrain.transform.position;
                int x = Mathf.Clamp((int)(relative.x / data.size.x * data.alphamapWidth), 0, data.alphamapWidth - 1);
                int z = Mathf.Clamp((int)(relative.z / data.size.z * data.alphamapHeight), 0, data.alphamapHeight - 1);
                var weights = data.GetAlphamaps(x, z, 1, 1);
                int top = 0;
                for (int i = 1; i < weights.GetLength(2); i++)
                    if (weights[0, 0, i] > weights[0, 0, top]) top = i;
                var selected = data.terrainLayers[top];
                var config = BTWCampaignConfig.Current;
                if (MatchesLayer(config.grassLayers, selected)) return BTWStepSurface.Grass;
                if (MatchesLayer(config.mudLayers, selected)) return BTWStepSurface.Mud;
                if (terrainSurfaces != null) foreach (var mapping in terrainSurfaces)
                    if (mapping.layer == selected) return mapping.surface;
            }
            return explicitSurface ? explicitSurface.surface : defaultSurface;
        }
        static bool MatchesLayer(TerrainLayer[] mapped, TerrainLayer selected)
        {
            if (!selected || mapped == null) return false;
            foreach (var layer in mapped)
                if (layer == selected || (BTWWebChapters.Available && layer && layer.name == selected.name &&
                    layer.tileSize == selected.tileSize && layer.diffuseTexture && selected.diffuseTexture &&
                    layer.diffuseTexture.name == selected.diffuseTexture.name)) return true;
            return false;
        }
    }
}
