using UnityEngine;
using UnityEngine.AI;

namespace BTW
{
    [RequireComponent(typeof(NavMeshAgent))]
    public sealed class BTWGuardPatrol : MonoBehaviour
    {
        public Transform[] waypoints;
        public BTWPlayerController player;
        public BTWObjectiveState objectives;
        public float patrolSpeed = 1.05f;
        public float sightDistance = 11;
        public float fieldOfView = 84;
        public float guardEyeHeight = 1.66f;
        public float detectionSeconds = 2.6f;
        public float turnSpeed = 4;
        public LayerMask sightMask = ~0;
        public float Suspicion { get; private set; }

        NavMeshAgent agent;
        int waypointIndex;
        float pauseUntil;
        float nextSightCheck;
        bool playerVisible;
        readonly RaycastHit[] sightHits = new RaycastHit[32];

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            agent.speed = patrolSpeed;
            agent.angularSpeed = 110;
            agent.acceleration = 3;
            agent.radius = .26f;
            agent.height = 1.8f;
            agent.stoppingDistance = .32f;
            if (!player) player = FindFirstObjectByType<BTWPlayerController>();
            if (!objectives) objectives = FindFirstObjectByType<BTWObjectiveState>();
        }

        void Start()
        {
            // A scene can defer enabling the agent until its baked surface is registered.
            if (!agent.enabled && NavMesh.SamplePosition(transform.position, out var start, 3, NavMesh.AllAreas))
            {
                transform.position = start.position;
                agent.enabled = true;
            }
            if (!agent.isOnNavMesh)
            {
                if (NavMesh.SamplePosition(transform.position, out var sample, 3, NavMesh.AllAreas)) agent.Warp(sample.position);
            }
            if (!agent.isOnNavMesh)
            {
                Debug.LogWarning("BTW_GUARD no NavMesh at " + name + "; guard remains a stationary lookout.");
                return;
            }
            MoveToWaypoint();
        }

        public enum Behaviour { Patrol, Suspicious, Investigating, Searching, Chasing, Returning }
        public Behaviour State { get; private set; }
        [Header("Disturbance and pursuit")]
        public float hearingRadius = 11, searchDuration = 3.8f, pursuitSpeed = 3.25f;
        public float captureDistance = .95f, loseSightAfter = 1.65f;
        public Vector3 LastKnownPosition { get; private set; }
        float stateUntil, lastSeen, nextRoute, nextHearing;
        Quaternion searchHeading;
        NavMeshPath route;
        bool Navigable => agent && agent.enabled && agent.isOnNavMesh;
        static readonly System.Collections.Generic.HashSet<BTWGuardPatrol> listeners = new();
        void OnEnable() => listeners.Add(this);
        void OnDisable() => listeners.Remove(this);

        public static void HearImpact(Vector3 impact)
        {
            foreach (var guard in listeners) guard.InvestigateSound(impact);
        }

        public bool InvestigateSound(Vector3 point)
        {
            if (!Navigable || !objectives || objectives.CaughtState || objectives.Escaped || Time.timeScale == 0 ||
                State == Behaviour.Chasing || playerVisible || Time.time < nextHearing ||
                (point - transform.position).sqrMagnitude > hearingRadius * hearingRadius) return false;
            if (!Travel(point, patrolSpeed * 1.32f, 3)) return false;
            LastKnownPosition = point;
            Suspicion = Mathf.Max(Suspicion, .26f);
            nextHearing = Time.time + 1.15f;
            State = Behaviour.Investigating;
            stateUntil = Time.time + 10;
            return true;
        }

        void Update()
        {
            if (!player || !objectives || objectives.CaughtState || objectives.Escaped)
            {
                if (Navigable) agent.isStopped = true;
                return;
            }
            if (Time.deltaTime <= 0) return;
            var tuning = BTWCampaignConfig.Current.Profile;
            bool sense = Time.time >= nextSightCheck;
            if (sense)
            {
                nextSightCheck = Time.time + .13f;
                playerVisible = HasLineOfSight();
                if (playerVisible) { lastSeen = Time.time; LastKnownPosition = player.transform.position; }
            }
            float exposure = (player.Crouched ? .56f : 1) * (player.IsSprinting ? 1.32f : player.IsMoving ? 1 : .84f);
            float rate = playerVisible ? exposure * tuning.detection / Mathf.Max(.5f, detectionSeconds) : -tuning.decay;
            Suspicion = Mathf.Clamp01(Suspicion + Time.deltaTime * rate);
            if (State == Behaviour.Chasing) Suspicion = Mathf.Max(.68f, Suspicion);
            objectives.ReportRisk(this, Suspicion);
            if (playerVisible && Suspicion >= .995f && State != Behaviour.Chasing)
            {
                State = Behaviour.Chasing;
                objectives.MarkPursuit();
                nextRoute = 0;
            }
            if (State == Behaviour.Chasing)
            {
                if (playerVisible && (player.transform.position - transform.position).sqrMagnitude <= captureDistance * captureDistance && HasLineOfSight())
                { objectives.Caught("The patrol caught up with you."); return; }
                if (Time.time >= nextRoute)
                {
                    nextRoute = Time.time + .32f;
                    Travel(LastKnownPosition, pursuitSpeed * tuning.pursuit, 1.8f);
                }
                if (!playerVisible && Time.time - lastSeen > loseSightAfter)
                {
                    State = Behaviour.Investigating;
                    stateUntil = Time.time + 5;
                }
                return;
            }
            if (playerVisible && Suspicion > .13f)
            {
                State = Behaviour.Suspicious;
                if (Navigable) agent.isStopped = true;
                Face(LastKnownPosition);
                return;
            }
            if (State == Behaviour.Suspicious)
            {
                if (Travel(LastKnownPosition, patrolSpeed * 1.25f, 2))
                { State = Behaviour.Investigating; stateUntil = Time.time + 9; }
                else BeginSearch();
            }
            if (State == Behaviour.Investigating)
            {
                if (Arrived() || Time.time >= stateUntil) BeginSearch();
                return;
            }
            if (State == Behaviour.Searching)
            {
                transform.rotation = searchHeading * Quaternion.Euler(0, Mathf.Sin((stateUntil - Time.time) * 1.75f) * 46, 0);
                if (Time.time >= stateUntil)
                { State = Behaviour.Returning; MoveToWaypoint(); }
                return;
            }
            if (!Navigable || Time.time < pauseUntil || !Arrived()) return;
            if (State == Behaviour.Returning) State = Behaviour.Patrol;
            if (waypoints == null || waypoints.Length < 2) { agent.isStopped = true; return; }
            waypointIndex = (waypointIndex + 1) % waypoints.Length;
            MoveToWaypoint();
            pauseUntil = Time.time + .55f;
        }

        void BeginSearch()
        {
            State = Behaviour.Searching;
            stateUntil = Time.time + searchDuration;
            searchHeading = transform.rotation;
            if (Navigable) agent.isStopped = true;
        }

        void Face(Vector3 point)
        {
            Vector3 direction = Vector3.ProjectOnPlane(point - transform.position, Vector3.up);
            if (direction.sqrMagnitude > .01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), Time.deltaTime * turnSpeed * 45);
        }

        bool Arrived() => !Navigable || (!agent.pathPending && (!agent.hasPath || agent.remainingDistance < agent.stoppingDistance + .16f));

        bool Travel(Vector3 point, float speed, float sampleRadius)
        {
            if (!Navigable || !NavMesh.SamplePosition(point, out var sample, sampleRadius, agent.areaMask)) return false;
            route ??= new NavMeshPath();
            if (!agent.CalculatePath(sample.position, route) || route.status != NavMeshPathStatus.PathComplete) return false;
            agent.speed = speed;
            agent.isStopped = false;
            return agent.SetPath(route);
        }

        void MoveToWaypoint()
        {
            if (waypoints == null || waypoints.Length == 0) return;
            Transform waypoint = waypoints[waypointIndex];
            if (waypoint) Travel(waypoint.position, patrolSpeed, 2);
        }

        public bool HasLineOfSight()
        {
            if (!player) return false;
            Vector3 origin = transform.position + Vector3.up * guardEyeHeight;
            Vector3 target = player.EyePosition;
            Vector3 delta = target - origin;
            float range = sightDistance * (player.Crouched ? .78f : 1);
            if (delta.sqrMagnitude > range * range || delta.sqrMagnitude < .03f) return false;
            if (Vector3.Angle(transform.forward, delta) > fieldOfView * .5f) return false;
            int count = Physics.RaycastNonAlloc(origin, delta.normalized, sightHits, delta.magnitude,
                sightMask, QueryTriggerInteraction.Ignore);
            if (count == sightHits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var hit = sightHits[i].transform;
                if (!hit || hit.IsChildOf(transform) || hit.IsChildOf(player.transform)) continue;
                return false;
            }
            return true;
        }
    }
}
