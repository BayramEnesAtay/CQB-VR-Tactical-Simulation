using UnityEngine;
namespace CQB.Training
{
    [DisallowMultipleComponent]
    public sealed class TrainingShotReporter : MonoBehaviour
    {
        public TrainingSessionController session;
        public void Report(Vector3 origin, TrainingTarget target)
        {
            if (session != null) session.RecordShot(origin, target);
        }
    }
}
