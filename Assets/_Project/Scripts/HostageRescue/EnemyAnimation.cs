using System;
using UnityEngine;
using Unity.Profiling;

namespace CQB.Rescue
{
    public sealed class EnemyAnimation : MonoBehaviour
    {
        static readonly ProfilerMarker PoseMarker = new("CQB.Rescue.Enemy.Pose");
        static readonly int WalkRate = Animator.StringToHash("WalkRate");
        static readonly int DeathType = Animator.StringToHash("DeathType");
        static readonly int Aim = Animator.StringToHash("Aim");
        static readonly int Walk = Animator.StringToHash("Walk");
        bool hasDeathType;
        bool checkedDeathType;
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
        Quaternion previousModelRotation;
        Vector3 aimPosition;
        bool hasAimPosition;
        float walkRate = 1f;
        bool walking;
        Vector3 lastWalkPosition;
        bool hasLastWalkPosition;

        public event Action<float> PlanarMoved;
        public event Action MotionStopped;

        void Awake()
        {
            model = GetComponentInChildren<Animator>();
            DeathGrounding.Attach(model);
            if (weaponVisual) weaponRest = weaponVisual.localRotation;
            enabled = false;
        }

        public void ConfigureWeapon(Transform visual) => weaponVisual = visual;

        public void SetDeathVariant(byte variant)
        {
            if (!model) model = GetComponentInChildren<Animator>();
            if (!model || !model.isInitialized) return;
            if (!checkedDeathType)
            {
                checkedDeathType = true;
                hasDeathType = false;
                var parameters = model.parameters;
                for (int i = 0; i < parameters.Length; i++)
                {
                    if (parameters[i].nameHash == DeathType) { hasDeathType = true; break; }
                }
            }
            if (hasDeathType) model.SetFloat(DeathType, variant);
        }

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
                previousModelRotation = model.transform.localRotation;
                model.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                aimCullingOverride = true;
            }
            model.CrossFadeInFixedTime(next, 0.18f);
            current = next;

            bool nextWalking = next == Walk;
            if (nextWalking && !walking)
            {
                walking = true;
                lastWalkPosition = transform.position;
                hasLastWalkPosition = true;
                enabled = true;
            }
            else if (!nextWalking && walking)
            {
                walking = false;
                hasLastWalkPosition = false;
                MotionStopped?.Invoke();
                enabled = turning || recoilRemaining > 0f || hasAimPosition;
            }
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
            if (aimCullingOverride)
            {
                aimPosition = point;
                hasAimPosition = true;
            }
            Vector3 direction = point - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.01f) return;
            facing = Quaternion.LookRotation(direction);
            turning = Quaternion.Angle(transform.rotation, facing) > 0.5f;
            enabled = turning || recoilRemaining > 0f || hasAimPosition || walking;
        }

        public void StopFacing()
        {
            turning = false;
            enabled = recoilRemaining > 0f || hasAimPosition || walking;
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
                model.transform.localRotation = previousModelRotation;
                aimCullingOverride = false;
                hasAimPosition = false;
                current = 0;
            }
            enabled = turning || hasAimPosition || walking;
        }

        public void ResetPose()
        {
            StopShot();
            StopFacing();
            current = 0;
            if (walking)
            {
                walking = false;
                hasLastWalkPosition = false;
                MotionStopped?.Invoke();
            }
            enabled = false;
        }

        void OnDisable()
        {
            if (walking)
            {
                walking = false;
                hasLastWalkPosition = false;
                current = 0;
                MotionStopped?.Invoke();
            }
        }

        // Enabled during a turn, the combat aiming pose, weapon recoil, or walking.
        void LateUpdate()
        {
            using var profiler = PoseMarker.Auto();
            if (turning)
            {
                transform.rotation = Quaternion.RotateTowards(transform.rotation, facing, 120f * Time.deltaTime);
                turning = Quaternion.Angle(transform.rotation, facing) > 0.5f;
            }
            if (hasAimPosition && weaponVisual && model)
            {
                // The retargeted aiming clip has a lateral rifle heading. Correct the visual
                // rig yaw as a whole so the weapon and both animated hands stay aligned.
                Vector3 barrel = Vector3.ProjectOnPlane(-weaponVisual.forward, Vector3.up);
                Vector3 desired = Vector3.ProjectOnPlane(aimPosition - weaponVisual.position, Vector3.up);
                if (barrel.sqrMagnitude > 0.01f && desired.sqrMagnitude > 0.01f)
                {
                    float yaw = Vector3.SignedAngle(barrel, desired, Vector3.up);
                    if (Mathf.Abs(yaw) > 0.1f)
                        model.transform.rotation = Quaternion.AngleAxis(yaw, Vector3.up) * model.transform.rotation;
                }
            }
            if (recoilRemaining > 0f && weaponVisual)
            {
                recoilRemaining = Mathf.Max(0f, recoilRemaining - Time.deltaTime);
                weaponVisual.localRotation = weaponRest * Quaternion.Euler(-recoilAngle * recoilRemaining / recoilSeconds, 0f, 0f);
            }
            if (walking)
            {
                Vector3 position = transform.position;
                if (!hasLastWalkPosition)
                {
                    lastWalkPosition = position;
                    hasLastWalkPosition = true;
                }
                else
                {
                    Vector3 delta = position - lastWalkPosition;
                    delta.y = 0f;
                    float dist = delta.magnitude;
                    lastWalkPosition = position;
                    if (dist > 1.5f)
                        MotionStopped?.Invoke();
                    else if (dist > 0.0001f)
                        PlanarMoved?.Invoke(dist);
                }
            }
            enabled = turning || recoilRemaining > 0f || hasAimPosition || walking;
        }
    }
}
