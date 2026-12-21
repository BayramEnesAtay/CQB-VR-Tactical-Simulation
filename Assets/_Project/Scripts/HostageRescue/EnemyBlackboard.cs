namespace CQB.Rescue
{
    public sealed class EnemyBlackboard
    {
        public bool Inactive { get; private set; }
        public bool ReactionPending { get; private set; }
        public bool MovePending { get; private set; }

        public void NotifyEvent() => ReactionPending = !Inactive;
        public void RequestMove() => MovePending = !Inactive;
        public void FinishReaction() => ReactionPending = false;
        public void FinishMove() => MovePending = false;

        public void Deactivate()
        {
            Inactive = true;
            ReactionPending = MovePending = false;
        }
    }
}
