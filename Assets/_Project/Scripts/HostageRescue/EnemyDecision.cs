using System;

namespace CQB.Rescue
{
    public enum EnemyAction { Idle, React, Move, Inactive, Observe, Investigate, Patrol, Protect, Engage }
    public enum EnemyResult { Running, Success, Failure }

    // Reactive priority selector. Leaves retain their state in the action runner.
    public static class EnemyDecision
    {
        // Ordered, guarded leaves of the root selector. Guards only read per-NPC state.
        static readonly (Predicate<EnemyBlackboard> guard, EnemyAction action)[] Children =
        {
            (state => state.Inactive, EnemyAction.Inactive),
            (state => state.ReactionPending, EnemyAction.React),
            (state => state.MovePending, EnemyAction.Move)
        };
        static readonly EnemyAction[] DefaultPriorities = { EnemyAction.Engage, EnemyAction.Observe, EnemyAction.Investigate, EnemyAction.Patrol };

        public static EnemyAction Select(EnemyBlackboard state)
        {
#if UNITY_EDITOR
            using var measurement = NpcEditorTiming.Sample(NpcEditorTiming.Scope.Decision);
#endif
            foreach (var child in Children)
                if (child.guard(state)) return child.action;
            return EnemyAction.Idle;
        }

        public static EnemyAction Select(EnemyBlackboard state, bool autonomous, float now,
            float soundMemorySeconds, EnemyAction[] priorities)
        {
            if (!autonomous) return Select(state);
#if UNITY_EDITOR
            using var measurement = NpcEditorTiming.Sample(NpcEditorTiming.Scope.Decision);
#endif
            if (state.Inactive) return EnemyAction.Inactive;
            if (state.ManualReactionPending) return EnemyAction.React;
            if (state.MovePending) return EnemyAction.Move;
            if (state.ReactionPending) return EnemyAction.Protect;

            var order = priorities != null && priorities.Length > 0 ? priorities : DefaultPriorities;
            foreach (var candidate in order)
            {
                switch (candidate)
                {
                    case EnemyAction.Engage:
                        if (state.CombatAvailable && state.Target.Damageable && state.Target.Target &&
                            state.Target.Visible && now < state.Target.ExpiresAt) return EnemyAction.Engage;
                        break;
                    case EnemyAction.Observe:
                        if (state.Target.Target && state.Target.Visible && now < state.Target.ExpiresAt)
                            return EnemyAction.Observe;
                        break;
                    case EnemyAction.Investigate:
                        if (HasSightMemory(state, now) || HasSoundMemory(state, now, soundMemorySeconds))
                            return EnemyAction.Investigate;
                        break;
                    case EnemyAction.Patrol:
                        if (now >= state.NextPatrolAt) return EnemyAction.Patrol;
                        break;
                }
            }
            return EnemyAction.Idle;
        }

        public static bool HasSightMemory(EnemyBlackboard state, float now) =>
            state.Target.Target && !state.Target.Visible && now < state.Target.ExpiresAt &&
            state.Target.LastSeenAt > state.LastInvestigatedSightAt;

        public static bool HasSoundMemory(EnemyBlackboard state, float now, float duration) =>
            now >= state.LastSoundAt && now < state.LastSoundAt + duration &&
            state.LastSoundAt > state.LastInvestigatedSoundAt;
    }
}
