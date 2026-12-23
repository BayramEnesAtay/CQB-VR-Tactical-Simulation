using UnityEngine;

namespace CQB.Rescue
{
    public readonly struct TargetMemory
    {
        public readonly Transform Target;
        public readonly Vector3 LastPosition;
        public readonly float LastSeenAt;
        public readonly float ExpiresAt;
        public readonly bool Visible;
        public readonly bool Damageable;

        public TargetMemory(Transform target, Vector3 position, float seenAt, float expiresAt, bool visible, bool damageable = false)
        {
            Target = target;
            LastPosition = position;
            LastSeenAt = seenAt;
            ExpiresAt = expiresAt;
            Visible = visible;
            Damageable = damageable;
        }
    }

    public sealed class EnemyBlackboard
    {
        public bool Inactive { get; private set; }
        public bool ReactionPending { get; private set; }
        public bool ManualReactionPending { get; private set; }
        public bool MovePending { get; private set; }
        public bool CombatAvailable { get; private set; }
        public TargetMemory Target { get; private set; }
        public Vector3 LastSoundPosition { get; private set; }
        public float LastSoundAt { get; private set; } = float.NegativeInfinity;
        public EnemyResult? LastNavigationResult { get; private set; }
        public float LastInvestigatedSightAt { get; private set; } = float.NegativeInfinity;
        public float LastInvestigatedSoundAt { get; private set; } = float.NegativeInfinity;
        public float NextPatrolAt { get; private set; } = float.PositiveInfinity;

        public void NotifyEvent()
        {
            ReactionPending = ManualReactionPending = !Inactive;
        }
        public void RequestMove() => MovePending = !Inactive;
        public void FinishReaction() => ReactionPending = ManualReactionPending = false;
        public void FinishMove() => MovePending = false;

        public void SetCombatAvailable(bool available) => CombatAvailable = available;

        public void Observe(Transform target, Vector3 position, float now, float memorySeconds, bool damageable = false)
        {
            if (!Inactive && target)
                Target = new TargetMemory(target, position, now, now + memorySeconds, true, damageable);
        }

        public void LoseSight(float now)
        {
            if (!Target.Target || !Target.Target.gameObject.activeInHierarchy || now >= Target.ExpiresAt)
                Target = default;
            else if (Target.Visible)
                Target = new TargetMemory(Target.Target, Target.LastPosition, Target.LastSeenAt, Target.ExpiresAt, false, Target.Damageable);
        }

        public void ForgetTarget() => Target = default;

        public void NotifySound(Vector3 position, float now)
        {
            if (Inactive) return;
            LastSoundPosition = position;
            LastSoundAt = now;
            ReactionPending = true;
        }

        public void SetNavigationResult(EnemyResult result) => LastNavigationResult = result;
        public void FinishSightInvestigation(float seenAt) => LastInvestigatedSightAt = seenAt;
        public void FinishSoundInvestigation(float heardAt) => LastInvestigatedSoundAt = heardAt;
        public void SchedulePatrol(float time) => NextPatrolAt = time;

        public void ClearPerception()
        {
            ForgetTarget();
            FinishReaction();
            LastSoundPosition = default;
            LastSoundAt = float.NegativeInfinity;
            LastNavigationResult = null;
            LastInvestigatedSightAt = LastInvestigatedSoundAt = float.NegativeInfinity;
        }

        public void Deactivate()
        {
            Inactive = true;
            ReactionPending = MovePending = false;
            ClearPerception();
        }
    }
}
