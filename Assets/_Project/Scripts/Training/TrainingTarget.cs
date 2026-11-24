using UnityEngine;
namespace CQB.Training
{
    [DisallowMultipleComponent]
    public sealed class TrainingTarget : MonoBehaviour
    {
        public TrainingSessionController session;
        public void ResetTarget() => gameObject.SetActive(true);
        public void CompleteTarget() => gameObject.SetActive(false);
    }
}
