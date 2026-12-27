using System;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace CQB.Rescue
{
    public sealed class HostageNavigation : MonoBehaviour
    {
        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int WalkRateHash = Animator.StringToHash("WalkRate");

        public HostageDecision decision;
        public NavMeshAgent agent;
        public Transform player;
        internal RescueZone EvacuationZone { get; set; }
        [SerializeField, Min(0f)] private float evacuationStoppingRange = 0.2f;
        public Animator animator;
        public HostagePoseController posture;

        [SerializeField] private float repathInterval = 0.3f;
        [SerializeField] private float stoppingRange = 1.4f;
        [SerializeField] private float playerMoveThreshold = 0.35f;
        [SerializeField] private float doorRecheckInterval = 0.9f;
        [SerializeField] private float navMeshSampleRadius = 0.45f;
        [SerializeField] private float speedDampTime = 0.12f;

        private NavMeshPath reusablePath;
        private Vector3 lastTargetPlayerPos;
        private bool hasLastTargetPlayerPos;
        private bool hasValidPath;
        private bool isFollowing;
        private float repathTimer;
        private float doorRecheckTimer;
        private Vector3 lastStepPosition;
        private bool hasLastStepPosition;
        private bool wasStepping;
        public bool NetworkProxyMode { get; private set; }
        public float CurrentPlanarSpeed
        {
            get
            {
                if (agent == null || !agent.enabled || !agent.isOnNavMesh) return 0f;
                Vector3 velocity = agent.velocity;
                return Mathf.Sqrt(velocity.x * velocity.x + velocity.z * velocity.z);
            }
        }

        public event Action<float> PlanarMoved;
        public event Action MotionStopped;

        public void SetFollowTarget(Transform target)
        {
            if (player == target) return;
            player = target;
            hasLastTargetPlayerPos = false;
            repathTimer = 0f;
            doorRecheckTimer = 0f;
        }

        public void SetNetworkProxyMode(bool enabled)
        {
            if (NetworkProxyMode == enabled) return;
            NetworkProxyMode = enabled;
            if (enabled)
            {
                StopAgent();
                if (agent != null) agent.enabled = false;
            }
            else if (agent != null)
            {
                agent.enabled = true;
            }
        }

        public void ApplyNetworkSpeed(float speed)
        {
            if (animator != null)
            {
                animator.SetFloat(SpeedHash, speed, speedDampTime, Time.deltaTime);
                animator.SetFloat(WalkRateHash, Mathf.Clamp(speed / 1.35f, 0.25f, 1.35f), speedDampTime, Time.deltaTime);
            }
        }

        private void Awake()
        {
            if (decision == null)
                decision = GetComponent<HostageDecision>();
            if (agent == null)
                agent = GetComponent<NavMeshAgent>();
            if (animator == null)
                animator = GetComponent<Animator>();
            if (posture == null)
                posture = GetComponent<HostagePoseController>();

            reusablePath = new NavMeshPath();
            ConfigureComponents();
        }

        private void OnEnable()
        {
            hasLastStepPosition = false;
            wasStepping = false;
            ConfigureComponents();

            if (decision != null)
            {
                decision.Changed += HandleDecisionChanged;
                HandleDecisionChanged(decision.State);
            }
            else
            {
                isFollowing = false;
                StopAgent();
            }
        }

        private void OnDisable()
        {
            if (decision != null)
                decision.Changed -= HandleDecisionChanged;

            if (wasStepping)
                MotionStopped?.Invoke();
            wasStepping = false;
            hasLastStepPosition = false;

            isFollowing = false;
            StopAgent();
        }

        private void Update()
        {
            if (NetworkProxyMode)
                return;

            float dt = Time.deltaTime;
            UpdateAnimator(dt);

            if (!isFollowing)
                return;

            if (posture != null && !posture.CanMove)
            {
                StopAgent();
                repathTimer = 0f;
                return;
            }

            if (player == null || agent == null || !agent.enabled || !agent.isOnNavMesh)
            {
                StopAgent();
                return;
            }

            if (hasValidPath && agent.hasPath && agent.pathStatus != NavMeshPathStatus.PathComplete)
                StopAgent();

            doorRecheckTimer -= dt;
            repathTimer -= dt;
            if (repathTimer > 0f)
                return;

            repathTimer = repathInterval;
            EvaluateNavigation();
        }

        private void ConfigureComponents()
        {
            if (animator != null)
                animator.applyRootMotion = false;

            if (agent != null)
            {
                agent.stoppingDistance = stoppingRange;
                agent.autoRepath = false;
            }
        }

        private void HandleDecisionChanged(HostageState nextState)
        {
            isFollowing = nextState == HostageState.Following;

            if (isFollowing)
            {
                if (agent != null)
                {
                    agent.stoppingDistance = stoppingRange;
                    agent.autoRepath = false;
                }

                repathTimer = 0f;
                doorRecheckTimer = 0f;
                hasLastTargetPlayerPos = false;
                hasValidPath = false;
            }
            else
            {
                StopAgent();
            }
        }

        private void EvaluateNavigation()
        {
            // The escort's usual spacing can leave the hostage outside the trigger.
            bool evacuating = EvacuationZone && !EvacuationZone.SuppressLocalRescue &&
                EvacuationZone.ContainsPlayer(player.position);
            Vector3 playerPos = evacuating ? EvacuationZone.Destination : player.position;
            float range = evacuating ? evacuationStoppingRange : stoppingRange;
            if (agent.stoppingDistance != range)
            {
                agent.stoppingDistance = range;
                hasLastTargetPlayerPos = false;
            }
            if (Vector3.ProjectOnPlane(playerPos - transform.position, Vector3.up).sqrMagnitude <= range * range)
            {
                StopAgent();
                return;
            }
            float moveThresholdSqr = playerMoveThreshold * playerMoveThreshold;
            bool playerMoved = !hasLastTargetPlayerPos ||
                               (playerPos - lastTargetPlayerPos).sqrMagnitude >= moveThresholdSqr;

            bool pathMissingOrBroken = !hasValidPath ||
                                       !agent.hasPath ||
                                       agent.isPathStale ||
                                       agent.pathStatus != NavMeshPathStatus.PathComplete;

            bool doorRecheckDue = doorRecheckTimer <= 0f;

            if (!playerMoved && !pathMissingOrBroken && !doorRecheckDue)
            {
                if (agent.isStopped)
                    agent.isStopped = false;
                return;
            }

            doorRecheckTimer = doorRecheckInterval;

            NavMeshQueryFilter filter = new NavMeshQueryFilter
            {
                agentTypeID = agent.agentTypeID,
                areaMask = agent.areaMask
            };

            if (!NavMesh.SamplePosition(playerPos, out NavMeshHit targetHit, navMeshSampleRadius, filter))
            {
                StopAgent();
                return;
            }

            if (reusablePath == null)
                reusablePath = new NavMeshPath();

            reusablePath.ClearCorners();
            bool calculated = NavMesh.CalculatePath(agent.nextPosition, targetHit.position, filter, reusablePath);

            if (!calculated || reusablePath.status != NavMeshPathStatus.PathComplete)
            {
                StopAgent();
                return;
            }

            if (agent.SetPath(reusablePath))
            {
                agent.isStopped = false;
                hasValidPath = true;
                lastTargetPlayerPos = playerPos;
                hasLastTargetPlayerPos = true;
            }
            else
            {
                StopAgent();
            }
        }

        private void StopAgent()
        {
            hasValidPath = false;
            hasLastTargetPlayerPos = false;

            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                if (!agent.isStopped)
                    agent.isStopped = true;

                if (agent.hasPath)
                    agent.ResetPath();

                agent.velocity = Vector3.zero;
            }
        }

        private void UpdateAnimator(float deltaTime)
        {
            float speed = 0f;
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                Vector3 velocity = agent.velocity;
                float planarSqr = velocity.x * velocity.x + velocity.z * velocity.z;
                if (planarSqr > 0.0001f)
                    speed = Mathf.Sqrt(planarSqr);
            }

            if (animator != null)
            {
                animator.SetFloat(SpeedHash, speed, speedDampTime, deltaTime);
                animator.SetFloat(WalkRateHash, Mathf.Clamp(speed / 1.35f, 0.25f, 1.35f), speedDampTime, deltaTime);
            }

            Vector3 currentPosition = transform.position;
            float dist = 0f;
            if (!hasLastStepPosition)
            {
                lastStepPosition = currentPosition;
                hasLastStepPosition = true;
            }
            else
            {
                Vector3 delta = currentPosition - lastStepPosition;
                delta.y = 0f;
                dist = delta.magnitude;
                lastStepPosition = currentPosition;
            }

            bool canStep = isFollowing && (posture == null || posture.CanMove) && agent != null && agent.enabled && agent.isOnNavMesh && speed > 0.08f;
            if (dist > 1.5f)
            {
                if (wasStepping)
                {
                    wasStepping = false;
                    MotionStopped?.Invoke();
                }
                return;
            }

            if (canStep && dist > 0.0001f)
            {
                wasStepping = true;
                PlanarMoved?.Invoke(dist);
            }
            else if (!canStep && wasStepping)
            {
                wasStepping = false;
                MotionStopped?.Invoke();
            }
        }
    }
}
