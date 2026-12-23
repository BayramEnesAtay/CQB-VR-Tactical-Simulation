using UnityEngine;

namespace CQB.Rescue
{
    public sealed class EnemyAnimation : MonoBehaviour
    {
        static readonly int WalkRate = Animator.StringToHash("WalkRate");
        static readonly int Aim = Animator.StringToHash("Aim");
        Animator model;
        [SerializeField] Transform weaponVisual;
        [SerializeField, Min(0.01f)] float recoilSeconds = 0.12f;
        [SerializeField, Range(0f, 15f)] float recoilAngle = 4f;
        int current;
        Quaternion facing;
        Quaternion weaponRest;
        float recoilRemaining;
        bool turning;
        bool aimCullingOverride;
        AnimatorCullingMode previousCullingMode;
        float walkRate = 1f;

        void Awake()
        {
            model = GetComponentInChildren<Animator>();
            if (weaponVisual) weaponRest = weaponVisual.localRotation;
            enabled = false;
        }

        public void ConfigureWeapon(Transform visual) => weaponVisual = visual;

        public void Show(string state)
        {
            if (!model) model = GetComponentInChildren<Animator>();
            if (!model) return;
            int next = Animator.StringToHash(state);
            if (next == current) return;
            // Combat uses an animated muzzle even when the player is looking away.
            if (next == Aim && !aimCullingOverride)
            {
                previousCullingMode = model.cullingMode;
                model.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                aimCullingOverride = true;
            }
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
            turning = Quaternion.Angle(transform.rotation, facing) > 0.5f;
            enabled = turning || recoilRemaining > 0f;
        }

        public void StopFacing()
        {
            turning = false;
            enabled = recoilRemaining > 0f;
        }

        public void PlayShot()
        {
            if (!weaponVisual) return;
            recoilRemaining = recoilSeconds;
            enabled = true;
        }

        public void StopShot()
        {
            recoilRemaining = 0f;
            if (weaponVisual) weaponVisual.localRotation = weaponRest;
            if (aimCullingOverride && model)
            {
                model.cullingMode = previousCullingMode;
                aimCullingOverride = false;
                current = 0;
            }
            enabled = turning;
        }

        public void ResetPose()
        {
            StopShot();
            StopFacing();
            current = 0;
        }

        // Enabled only during a turn or the short weapon recoil animation.
        void LateUpdate()
        {
            if (turning)
            {
                transform.rotation = Quaternion.RotateTowards(transform.rotation, facing, 120f * Time.deltaTime);
                turning = Quaternion.Angle(transform.rotation, facing) > 0.5f;
            }
            if (recoilRemaining > 0f && weaponVisual)
            {
                recoilRemaining = Mathf.Max(0f, recoilRemaining - Time.deltaTime);
                weaponVisual.localRotation = weaponRest * Quaternion.Euler(-recoilAngle * recoilRemaining / recoilSeconds, 0f, 0f);
            }
            enabled = turning || recoilRemaining > 0f;
        }
    }
}
