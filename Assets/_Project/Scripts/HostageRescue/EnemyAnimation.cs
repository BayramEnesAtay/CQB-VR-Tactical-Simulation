using UnityEngine;

namespace CQB.Rescue
{
    public sealed class EnemyAnimation : MonoBehaviour
    {
        static readonly int WalkRate = Animator.StringToHash("WalkRate");
        Animator model;
        int current;
        Quaternion facing;
        float walkRate = 1f;

        void Awake()
        {
            model = GetComponentInChildren<Animator>();
            enabled = false;
        }

        public void Show(string state)
        {
            if (!model) model = GetComponentInChildren<Animator>();
            if (!model) return;
            int next = Animator.StringToHash(state);
            if (next == current) return;
            model.CrossFadeInFixedTime(next, 0.18f);
            current = next;
        }

        public void ShowLocomotion(float speed, float interval)
        {
            StopFacing();
            float desiredRate = Mathf.Clamp(speed / 1.55f, 0.2f, 1.5f);
            walkRate = Mathf.MoveTowards(walkRate, desiredRate, interval * 4f);
            if (model) model.SetFloat(WalkRate, walkRate);
            Show(speed > 0.08f ? "Walk" : "Idle");
        }

        public void Face(Vector3 point)
        {
            Vector3 direction = point - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.01f) return;
            facing = Quaternion.LookRotation(direction);
            enabled = Quaternion.Angle(transform.rotation, facing) > 0.5f;
        }

        public void StopFacing() => enabled = false;

        // Enabled only while a stationary pose is turning toward an observed point.
        void LateUpdate()
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, facing, 120f * Time.deltaTime);
            if (Quaternion.Angle(transform.rotation, facing) <= 0.5f) enabled = false;
        }
    }
}
