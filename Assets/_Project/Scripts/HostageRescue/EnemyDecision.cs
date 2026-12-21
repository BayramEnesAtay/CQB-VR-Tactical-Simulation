using System;

namespace CQB.Rescue
{
    public enum EnemyAction { Idle, React, Move, Inactive }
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

        public static EnemyAction Select(EnemyBlackboard state)
        {
#if UNITY_EDITOR
            using var measurement = NpcEditorTiming.Sample(NpcEditorTiming.Scope.Decision);
#endif
            foreach (var child in Children)
                if (child.guard(state)) return child.action;
            return EnemyAction.Idle;
        }
    }
}
