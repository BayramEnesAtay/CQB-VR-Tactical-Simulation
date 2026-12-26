using System;
using UnityEngine;
using Unity.Profiling;

namespace CQB.Rescue
{
    [RequireComponent(typeof(EnemyNavigation), typeof(EnemyPerception), typeof(EnemyAnimation))]
    public sealed class EnemyScenarioActor : MonoBehaviour
    {
        static readonly ProfilerMarker TickMarker = new("CQB.Rescue.Enemy.Tick");
        public Transform marker;
        [SerializeField, Min(0.05f)] float tickInterval = 0.15f;
        [SerializeField, Min(0.1f)] float reactionSeconds = 1f;
        [SerializeField, Min(0.25f)] float blockedPathRetrySeconds = 1.5f;
        [Header("Autonomous scenario behavior")]
        [SerializeField] bool autonomousEnabled = true;
        [SerializeField, Min(0.5f)] float patrolWaitSeconds = 4f;
        [SerializeField, Min(1f)] float soundMemorySeconds = 6f;
        [SerializeField, Min(0.2f)] float protectionHoldSeconds = 0.8f;
        [SerializeField, Min(1)] int investigationAttempts = 2;
        [SerializeField] EnemyAction[] autonomousPriorities = { EnemyAction.Engage, EnemyAction.Observe, EnemyAction.Investigate, EnemyAction.Patrol };
        readonly EnemyBlackboard state = new EnemyBlackboard();
        public EnemyBlackboard State => state;
        public EnemyAction CurrentAction => active ?? EnemyAction.Idle;
        public bool AutonomousEnabled => autonomousEnabled;
        public bool NetworkProxyMode { get; private set; }
        public Vector3 CurrentAimPoint => state.Target.LastPosition;
        public event Action ShotFired;
        EnemyNavigation navigation;
        EnemyAnimation poses;
        EnemyPerception perception;
        EnemyCombat combat;
        Health health;
        EnemyAction? active;
        float reactionEnd;
        float retryAt;
        Vector3 home;
        Vector3 destination;
        bool patrolOutward = true;
        bool pathRequested;
        int attempts;
        bool investigationSight;
        float investigationAt;
        float protectStarted;
        float protectReleaseAt;
        float protectSoundAt;

        void Awake()
        {
            navigation = GetComponent<EnemyNavigation>();
            poses = GetComponent<EnemyAnimation>();
            perception = GetComponent<EnemyPerception>();
            combat = GetComponent<EnemyCombat>();
            health = GetComponent<Health>();
            home = transform.position;
        }
        internal bool PlaceAtStartPosition(Vector3 point, Transform patrol)
        {
            var agent = GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (!agent.isOnNavMesh || !agent.Warp(point)) return false;
            home = transform.position;
            marker = patrol;
            return true;
        }

        void OnEnable()
        {
            perception.SoundHeard += OnSoundHeard;
            if (health) health.Depleted += Deactivate;
            if (health && !health.IsAlive) state.Deactivate();
            state.SchedulePatrol(Time.time + patrolWaitSeconds);
            if (NetworkProxyMode)
            {
                CancelInvoke();
                return;
            }
            if (state.Inactive)
            {
                Tick();
                return;
            }
            InvokeRepeating(nameof(Tick), 0, tickInterval);
        }

        public void SetNetworkProxyMode(bool enabled)
        {
            if (NetworkProxyMode == enabled) return;
            NetworkProxyMode = enabled;
            if (enabled)
            {
                CancelInvoke();
                if (combat) combat.Cancel();
                if (navigation) navigation.Cancel();
                var agent = GetComponent<UnityEngine.AI.NavMeshAgent>();
                if (agent) agent.enabled = false;
                active = null;
            }
            else
            {
                var agent = GetComponent<UnityEngine.AI.NavMeshAgent>();
                if (agent) agent.enabled = true;
                if (isActiveAndEnabled && !state.Inactive)
                {
                    InvokeRepeating(nameof(Tick), 0, tickInterval);
                }
            }
        }

        public void ApplyNetworkVisualState(EnemyAction action, float speed, Vector3 aimPoint, bool hasAim)
        {
            if (!poses) poses = GetComponent<EnemyAnimation>();
            if (!poses) return;

            if (active != action)
            {
                if (active == EnemyAction.Engage) poses.StopShot();
                poses.StopFacing();
                active = action;
            }

            switch (action)
            {
                case EnemyAction.Engage:
                    poses.Show("Aim");
                    if (hasAim) poses.Face(aimPoint);
                    break;
                case EnemyAction.Observe:
                    poses.Show("Idle");
                    if (hasAim) poses.Face(aimPoint);
                    break;
                case EnemyAction.React:
                    poses.Show("React");
                    break;
                case EnemyAction.Protect:
                    poses.Show("Crouch");
                    break;
                case EnemyAction.Move:
                case EnemyAction.Patrol:
                case EnemyAction.Investigate:
                    poses.ShowLocomotion(speed, tickInterval);
                    break;
                case EnemyAction.Inactive:
                    if (health && !health.IsAlive) { poses.SetDeathVariant(Health.ComputeDeathVariant(transform, health.LastZone, health.LastHitOrigin, health.HasLastHitOrigin)); poses.Show("Defeated"); } else { poses.Show("Inactive"); }
                    break;
                default:
                    poses.Show("Idle");
                    break;
            }
        }

        public void PlayNetworkShot()
        {
            if (!poses) poses = GetComponent<EnemyAnimation>();
            if (poses) poses.PlayShot();
        }
        void OnDisable()
        {
            perception.SoundHeard -= OnSoundHeard;
            if (health) health.Depleted -= Deactivate;
            CancelInvoke();
            if (combat) combat.Cancel();
            navigation.Cancel();
            poses.ResetPose();
            state.ClearPerception();
            active = null;
        }
        void OnSoundHeard(Vector3 position) => state.NotifySound(position, Time.time);
        public void SetAutonomousEnabled(bool value)
        {
            if (autonomousEnabled == value) return;
            autonomousEnabled = value;
            if (active == EnemyAction.Patrol || active == EnemyAction.Investigate || active == EnemyAction.Observe || active == EnemyAction.Protect || active == EnemyAction.Engage)
            {
                LeaveAction();
                active = null;
            }
            state.SchedulePatrol(Time.time + patrolWaitSeconds);
        }
        [ContextMenu("Request marker movement")]
        public void RequestMove() => state.RequestMove();
        [ContextMenu("Preview reaction")]
        public void React() => state.NotifyEvent();
        [ContextMenu("End NPC activity")]
        public void Deactivate()
        {
            state.Deactivate();
            if (isActiveAndEnabled) Tick();
            CancelInvoke();
        }
        void Tick()
        {
            using var profiler = TickMarker.Auto();
#if UNITY_EDITOR
            using var measurement = NpcEditorTiming.Sample(NpcEditorTiming.Scope.Tick);
#endif
            float now = Time.time;
            if (!state.Inactive) perception.PollVision(state, now);
            state.SetCombatAvailable(combat && combat.Available);
            var next = EnemyDecision.Select(state, autonomousEnabled, now, soundMemorySeconds, autonomousPriorities);
            if (next != active)
            {
                LeaveAction();
                active = next;
                attempts = 0;
                retryAt = now;
                if (next == EnemyAction.React) reactionEnd = now + reactionSeconds;
                if (next == EnemyAction.Patrol || next == EnemyAction.Move) SetMarkerDestination(next);
                if (next == EnemyAction.Investigate) SetInvestigationDestination(now);
                if (next == EnemyAction.Protect) BeginProtection(now);
                if (next == EnemyAction.Engage) combat.Begin(now);
            }
            switch (next)
            {
                case EnemyAction.React:
                    poses.Show("React");
                    if (now >= reactionEnd) state.FinishReaction();
                    break;
                case EnemyAction.Protect:
                    UpdateProtection(now);
                    break;
                case EnemyAction.Observe:
                    poses.Show("Idle");
                    poses.Face(state.Target.LastPosition);
                    break;
                case EnemyAction.Engage:
                    poses.Show("Aim");
                    poses.Face(state.Target.LastPosition);
                    if (combat.Tick(state.Target, now)) { poses.PlayShot(); ShotFired?.Invoke(); }
                    break;
                case EnemyAction.Move:
                case EnemyAction.Patrol:
                case EnemyAction.Investigate:
                    UpdateMovement(next, now);
                    break;
                case EnemyAction.Inactive: if (health && !health.IsAlive) { poses.SetDeathVariant(Health.ComputeDeathVariant(transform, health.LastZone, health.LastHitOrigin, health.HasLastHitOrigin)); poses.Show("Defeated"); } else { poses.Show("Inactive"); } break;
                default: poses.Show("Idle"); break;
            }
        }

        void LeaveAction()
        {
            if (active == EnemyAction.Move || active == EnemyAction.Patrol || active == EnemyAction.Investigate)
                navigation.Cancel();
            if (active == EnemyAction.Engage && combat) combat.Cancel();
            poses.StopShot();
            pathRequested = false;
            poses.StopFacing();
        }

        void SetMarkerDestination(EnemyAction action)
        {
            if (!marker)
            {
                FinishMovement(action, Time.time, false);
                return;
            }
            destination = action == EnemyAction.Patrol && !patrolOutward ? home : marker.position;
        }

        void SetInvestigationDestination(float now)
        {
            investigationSight = EnemyDecision.HasSightMemory(state, now);
            investigationAt = investigationSight ? state.Target.LastSeenAt : state.LastSoundAt;
            Vector3 point = investigationSight ? state.Target.LastPosition : state.LastSoundPosition;
            if (!navigation.TryProject(point, out destination)) FinishMovement(EnemyAction.Investigate, now, false);
        }

        void UpdateMovement(EnemyAction action, float now)
        {
            if (active != action) return;
            if (action == EnemyAction.Move && !marker)
            {
                FinishMovement(action, now, false);
                return;
            }
            if (action == EnemyAction.Move && (marker.position - destination).sqrMagnitude > 0.04f)
            {
                navigation.Cancel();
                pathRequested = false;
                destination = marker.position;
                retryAt = now;
            }
            poses.ShowLocomotion(navigation.Speed, tickInterval);
            if (!pathRequested)
            {
                if (now < retryAt) return;
                attempts++;
                pathRequested = navigation.Begin(destination);
                state.SetNavigationResult(pathRequested ? EnemyResult.Running : EnemyResult.Failure);
                if (!pathRequested) RetryOrFinish(action, now);
                return;
            }
            var result = navigation.Poll(destination);
            state.SetNavigationResult(result);
            if (result == EnemyResult.Failure) RetryOrFinish(action, now);
            else if (result == EnemyResult.Success) FinishMovement(action, now, true);
        }

        void RetryOrFinish(EnemyAction action, float now)
        {
            navigation.Cancel();
            pathRequested = false;
            if (action == EnemyAction.Patrol || (action == EnemyAction.Investigate && attempts >= investigationAttempts))
                FinishMovement(action, now, false);
            else
                retryAt = now + blockedPathRetrySeconds;
        }

        void FinishMovement(EnemyAction action, float now, bool arrived)
        {
            navigation.Cancel();
            pathRequested = false;
            state.SetNavigationResult(arrived ? EnemyResult.Success : EnemyResult.Failure);
            if (action == EnemyAction.Move) state.FinishMove();
            else if (action == EnemyAction.Patrol)
            {
                if (arrived) patrolOutward = !patrolOutward;
                state.SchedulePatrol(now + patrolWaitSeconds);
            }
            else if (action == EnemyAction.Investigate)
            {
                if (investigationSight) state.FinishSightInvestigation(investigationAt);
                else state.FinishSoundInvestigation(investigationAt);
                state.SchedulePatrol(now + patrolWaitSeconds);
            }
            active = null;
            poses.Show("Idle");
        }

        void BeginProtection(float now)
        {
            protectStarted = now;
            protectSoundAt = state.LastSoundAt;
            protectReleaseAt = now + 0.82f + protectionHoldSeconds;
        }

        void UpdateProtection(float now)
        {
            if (state.LastSoundAt > protectSoundAt)
            {
                protectSoundAt = state.LastSoundAt;
                protectReleaseAt = Mathf.Max(protectReleaseAt, now + protectionHoldSeconds);
            }
            if (now < protectStarted + 0.82f) poses.Show("Duck");
            else if (now < protectReleaseAt) poses.Show("Crouch");
            else if (now < protectReleaseAt + 1.2f) poses.Show("Recover");
            else state.FinishReaction();
        }
    }
}
