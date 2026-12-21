using UnityEngine;
using UnityEngine.AI;

namespace CQB.Rescue
{
    [RequireComponent(typeof(NavMeshAgent))]
    public sealed class EnemyNavigation : MonoBehaviour
    {
        NavMeshAgent Agent { get; set; }
        void Awake() => Agent = GetComponent<NavMeshAgent>();
        public bool Moving => Agent.isOnNavMesh && Agent.velocity.sqrMagnitude > 0.01f;
        public bool Begin(Vector3 destination)
        {
#if UNITY_EDITOR
            using var measurement = NpcEditorTiming.Sample(NpcEditorTiming.Scope.NavRequest);
#endif
            return Agent.isOnNavMesh && Agent.SetDestination(destination);
        }
        public EnemyResult Poll(Vector3 destination)
        {
#if UNITY_EDITOR
            using var measurement = NpcEditorTiming.Sample(NpcEditorTiming.Scope.NavPoll);
#endif
            var agent = Agent;
            if (!agent.isOnNavMesh) return EnemyResult.Failure;
            if (agent.pathPending) return EnemyResult.Running;
            if (agent.pathStatus != NavMeshPathStatus.PathComplete) return EnemyResult.Failure;
            if (!agent.hasPath)
            {
                var offset = destination - agent.nextPosition;
                offset.y = 0;
                return offset.magnitude <= agent.stoppingDistance + 0.05f ? EnemyResult.Success : EnemyResult.Failure;
            }
            return agent.remainingDistance <= agent.stoppingDistance ? EnemyResult.Success : EnemyResult.Running;
        }
        public void Cancel()
        {
            if (Agent.isOnNavMesh) Agent.ResetPath();
        }
    }
}
