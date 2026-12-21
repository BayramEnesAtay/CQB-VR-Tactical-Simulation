using UnityEngine;

namespace CQB.Rescue
{
    [RequireComponent(typeof(EnemyNavigation), typeof(EnemyPerception), typeof(EnemyAnimation))]
    public sealed class EnemyScenarioActor : MonoBehaviour
    {
        public Transform marker;
        [SerializeField, Min(0.05f)] float tickInterval = 0.15f;
        [SerializeField, Min(0.1f)] float reactionSeconds = 1f;
        [SerializeField, Min(0.25f)] float blockedPathRetrySeconds = 1.5f;
        readonly EnemyBlackboard state = new EnemyBlackboard();
        EnemyNavigation navigation;
        EnemyAnimation poses;
        EnemyPerception perception;
        EnemyAction? active;
        float reactionEnd;
        float retryAt;

        void Awake()
        {
            navigation = GetComponent<EnemyNavigation>();
            poses = GetComponent<EnemyAnimation>();
            perception = GetComponent<EnemyPerception>();
        }
        void OnEnable()
        {
            perception.Heard += state.NotifyEvent;
            InvokeRepeating(nameof(Tick), 0, tickInterval);
        }
        void OnDisable()
        {
            perception.Heard -= state.NotifyEvent;
            CancelInvoke();
            navigation.Cancel();
            active = null;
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
        }
        void Tick()
        {
#if UNITY_EDITOR
            using var measurement = NpcEditorTiming.Sample(NpcEditorTiming.Scope.Tick);
#endif
            var next = EnemyDecision.Select(state);
            if (next == EnemyAction.Move && Time.time < retryAt) next = EnemyAction.Idle;
            if (next != active)
            {
                if (active == EnemyAction.Move) navigation.Cancel();
                active = next;
                if (next == EnemyAction.React) reactionEnd = Time.time + reactionSeconds;
                if (next == EnemyAction.Move && !marker)
                {
                    state.FinishMove();
                    return;
                }
                if (next == EnemyAction.Move)
                {
                    if (!navigation.Begin(marker.position))
                        retryAt = Time.time + blockedPathRetrySeconds;
                    // Let the NavMesh update once before reading the newly requested path.
                    return;
                }
            }
            switch (next)
            {
                case EnemyAction.React:
                    poses.Show("React");
                    if (Time.time >= reactionEnd) state.FinishReaction();
                    break;
                case EnemyAction.Move:
                    poses.Show(navigation.Moving ? "Walk" : "Idle");
                    if (!marker)
                    {
                        state.FinishMove();
                        break;
                    }
                    var result = navigation.Poll(marker.position);
                    if (result == EnemyResult.Failure)
                    {
                        navigation.Cancel();
                        retryAt = Time.time + blockedPathRetrySeconds;
                    }
                    else if (result == EnemyResult.Success)
                    {
                        navigation.Cancel();
                        state.FinishMove();
                    }
                    break;
                case EnemyAction.Inactive: poses.Show("Inactive"); break;
                default: poses.Show("Idle"); break;
            }
        }
    }
}
