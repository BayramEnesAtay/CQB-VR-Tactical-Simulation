using UnityEngine;

namespace CQB.Rescue
{
    public sealed class EnemyAnimation : MonoBehaviour
    {
        Animator model;
        int current;
        public void Show(string state)
        {
            if (!model) model = GetComponentInChildren<Animator>();
            int next = Animator.StringToHash(state);
            if (next == current) return;
            model.CrossFadeInFixedTime(next, 0.12f);
            current = next;
        }
    }
}
