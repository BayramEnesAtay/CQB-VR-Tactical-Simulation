using UnityEngine;
using UnityEngine.Animations.Rigging;

namespace CQB.Rescue.Coop
{
    /// <summary>
    /// Drives a remote player's rigged humanoid Swat_TPose avatar from replicated
    /// head and hand target transforms. Called deterministically by RescueCoopPlayer
    /// so avatar pose updates stay strictly ordered after pose interpolation.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RemoteCoopAvatarDriver : MonoBehaviour
    {
        [Header("Replicated Targets")]
        public Transform headTarget;
        public Transform leftHandTarget;
        public Transform rightHandTarget;

        [Header("Avatar Components")]
        public Animator animator;
        public Transform headBone;
        public TwoBoneIKConstraint leftArm;
        public TwoBoneIKConstraint rightArm;
        public SkinnedMeshRenderer[] avatarRenderers;

        [Header("Body & Crouch")]
        public Vector3 bodyOffset = new(0f, 0f, -0.15f);
        [Min(0.5f)] public float turnSmoothSpeed = 12f;
        public bool alignBodyToTrackedHeight = true;
        [Min(0.5f)] public float referenceEyeHeight = 1.6f;
        [Min(0f)] public float maximumCrouchDepth = 0.7f;
        [Min(0.01f)] public float trackingBlendSeconds = 0.12f;

        [Header("Locomotion")]
        [Min(0.01f)] public float walkSpeed = 1.55f;
        [Min(0.01f)] public float runSpeed = 4.1f;
        [Min(0.01f)] public float runEnterSpeed = 3.05f;
        [Min(0.01f)] public float runExitSpeed = 2.75f;
        [Min(0.01f)] public float startEndSpeed = 0.92f;
        [Min(0.01f)] public float blendSeconds = 0.14f;

        static readonly int SpeedHash = Animator.StringToHash("Speed");
        static readonly int StepPhaseHash = Animator.StringToHash("StepPhase");
        static readonly int WalkRateHash = Animator.StringToHash("WalkRate");
        static readonly int RunRateHash = Animator.StringToHash("RunRate");
        static readonly int DeathTypeHash = Animator.StringToHash("DeathType");
        static readonly int IdleStateHash = Animator.StringToHash("Base Layer.Standing Base Pose");
        static readonly int StartingStateHash = Animator.StringToHash("Base Layer.Walk Start");
        static readonly int WalkingStateHash = Animator.StringToHash("Base Layer.Walking");
        static readonly int RunningStateHash = Animator.StringToHash("Base Layer.Running");
        static readonly int StoppingStateHash = Animator.StringToHash("Base Layer.Walk Stop");
        static readonly int DeathStateHash = Animator.StringToHash("Base Layer.Death");
        bool hasRunRateParam;
        bool checkedRunRateParam;
        bool hasDeathTypeParam;
        bool checkedDeathTypeParam;

        const float StartLength = 29f / 30f;
        const float LoopEntryPhase = 29f / 31f;

        bool hasValidPose;
        Vector3 previousBodyPos;
        bool hasPreviousBodyPos;
        float stepPhase;
        float lastStartRate = 1f;
        float currentGroundY;
        float cachedEyeHeight = 1.6f;
        Vector3 cachedLookAtPos;
        bool hasLookAt;
        bool isDowned;
        Vector3 lastHeadPos;
        Vector3 lastFlatForward = Vector3.forward;
        bool hasCachedTransform;

        public bool IsDowned => isDowned;

        public void SetDowned(bool downed, byte deathVariant = 0)
        {
            if (isDowned == downed)
            {
                if (downed && HasDeathParameter())
                {
                    animator.SetFloat(DeathTypeHash, deathVariant);
                }
                return;
            }

            isDowned = downed;
            if (downed)
            {
                hasLookAt = false;
                ResetArmWeights();
                if (animator != null && animator.isInitialized)
                {
                    animator.SetFloat(SpeedHash, 0f);
                    animator.SetFloat(StepPhaseHash, 0f);
                }
                stepPhase = 0f;

                if (HasDeathParameter())
                {
                    ApplyGroundedUprightPose(currentGroundY);
                    animator.SetFloat(DeathTypeHash, deathVariant);
                    animator.CrossFadeInFixedTime(DeathStateHash, 0.12f, 0);
                }
                else
                {
                    ApplyDownedPose(currentGroundY);
                }
            }
            else
            {
                hasPreviousBodyPos = false;
                if (animator != null && animator.isInitialized && HasDeathParameter())
                {
                    animator.CrossFadeInFixedTime(IdleStateHash, 0.15f, 0);
                }
                if (hasValidPose)
                {
                    SnapToTargets(currentGroundY, true);
                }
            }
        }

        bool HasDeathParameter()
        {
            if (animator == null || !animator.isInitialized) return false;
            if (!checkedDeathTypeParam)
            {
                checkedDeathTypeParam = true;
                hasDeathTypeParam = false;
                var parameters = animator.parameters;
                for (int i = 0; i < parameters.Length; i++)
                {
                    if (parameters[i].nameHash == DeathTypeHash) { hasDeathTypeParam = true; break; }
                }
            }
            return hasDeathTypeParam;
        }

        void ApplyGroundedUprightPose(float groundY)
        {
            Vector3 flatForward = lastFlatForward;
            if (headTarget != null)
            {
                Vector3 candidate = Vector3.ProjectOnPlane(headTarget.forward, Vector3.up);
                if (candidate.sqrMagnitude > 0.001f)
                {
                    flatForward = candidate.normalized;
                    lastFlatForward = flatForward;
                }
                lastHeadPos = headTarget.position;
                hasCachedTransform = true;
            }

            if (!hasCachedTransform) return;

            transform.position = new Vector3(lastHeadPos.x, groundY, lastHeadPos.z);
            transform.rotation = Quaternion.LookRotation(flatForward, Vector3.up);
        }

        void ApplyDownedPose(float groundY)
        {
            Vector3 flatForward = lastFlatForward;
            if (headTarget != null)
            {
                Vector3 candidate = Vector3.ProjectOnPlane(headTarget.forward, Vector3.up);
                if (candidate.sqrMagnitude > 0.001f)
                {
                    flatForward = candidate.normalized;
                    lastFlatForward = flatForward;
                }
                lastHeadPos = headTarget.position;
                hasCachedTransform = true;
            }

            if (!hasCachedTransform) return;

            if (HasDeathParameter())
            {
                transform.position = new Vector3(lastHeadPos.x, groundY, lastHeadPos.z);
                transform.rotation = Quaternion.LookRotation(flatForward, Vector3.up);
            }
            else
            {
                transform.position = new Vector3(lastHeadPos.x, groundY + 0.14f, lastHeadPos.z);
                transform.rotation = Quaternion.LookRotation(flatForward, Vector3.up) * Quaternion.Euler(-85f, 0f, 0f);
            }
        }

        void Awake()
        {
            if (animator == null)
            {
                animator = GetComponent<Animator>();
            }

            if (animator != null)
            {
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            }

            if (avatarRenderers != null)
            {
                for (int i = 0; i < avatarRenderers.Length; i++)
                {
                    if (avatarRenderers[i] != null)
                    {
                        avatarRenderers[i].updateWhenOffscreen = false;
                    }
                }
            }

            if (headBone != null)
            {
                headBone.localScale = Vector3.one;
            }

            ResetArmWeights();
        }

        void OnDisable()
        {
            hasPreviousBodyPos = false;
            hasLookAt = false;
            ResetArmWeights();
        }

        public void ResetPoseGuard()
        {
            hasValidPose = false;
            hasPreviousBodyPos = false;
            hasLookAt = false;
            stepPhase = 0f;
            ResetArmWeights();
        }

        public void SnapToTargets(float groundY, bool validPose, bool leftTracked = true, bool rightTracked = true)
        {
            currentGroundY = groundY;
            if (!validPose || headTarget == null)
            {
                ResetPoseGuard();
                return;
            }

            hasValidPose = true;
            Vector3 headPos = headTarget.position;
            lastHeadPos = headPos;
            hasCachedTransform = true;
            Vector3 flatForward = Vector3.ProjectOnPlane(headTarget.forward, Vector3.up);
            if (flatForward.sqrMagnitude > 0.001f)
            {
                flatForward.Normalize();
                lastFlatForward = flatForward;
            }
            else
            {
                flatForward = lastFlatForward;
            }

            if (isDowned)
            {
                ResetArmWeights();
                hasLookAt = false;
                ApplyDownedPose(currentGroundY);
                return;
            }

            transform.rotation = Quaternion.LookRotation(flatForward, Vector3.up);

            Vector3 worldOffset = transform.rotation * bodyOffset;
            Vector3 bodyPos = new(headPos.x + worldOffset.x, currentGroundY + bodyOffset.y, headPos.z + worldOffset.z);
            transform.position = bodyPos;
            previousBodyPos = bodyPos;
            hasPreviousBodyPos = true;

            cachedEyeHeight = headPos.y - currentGroundY;
            cachedLookAtPos = headPos + headTarget.forward * 2f;
            hasLookAt = true;

            if (leftArm != null) leftArm.weight = (leftTracked && leftHandTarget != null && HasValidHandTarget(leftHandTarget)) ? 1f : 0f;
            if (rightArm != null) rightArm.weight = (rightTracked && rightHandTarget != null && HasValidHandTarget(rightHandTarget)) ? 1f : 0f;

            if (animator != null && animator.isInitialized)
            {
                animator.SetFloat(SpeedHash, 0f);
                animator.SetFloat(StepPhaseHash, 0f);
                stepPhase = 0f;
            }
        }

        public void Tick(float groundY, float dt, bool validPose, bool leftTracked = true, bool rightTracked = true)
        {
            currentGroundY = groundY;
            if (!validPose || headTarget == null)
            {
                ResetArmWeights();
                hasLookAt = false;
                return;
            }

            if (!hasValidPose)
            {
                SnapToTargets(groundY, true, leftTracked, rightTracked);
                return;
            }

            if (isDowned)
            {
                ResetArmWeights();
                hasLookAt = false;
                ApplyDownedPose(groundY);
                return;
            }

            Vector3 headPos = headTarget.position;
            lastHeadPos = headPos;
            hasCachedTransform = true;
            Vector3 flatForward = Vector3.ProjectOnPlane(headTarget.forward, Vector3.up);
            if (flatForward.sqrMagnitude > 0.001f)
            {
                flatForward.Normalize();
                lastFlatForward = flatForward;
                Quaternion targetRot = Quaternion.LookRotation(flatForward, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Mathf.Clamp01(dt * turnSmoothSpeed));
            }

            Vector3 worldOffset = transform.rotation * bodyOffset;
            Vector3 targetBodyPos = new(headPos.x + worldOffset.x, currentGroundY + bodyOffset.y, headPos.z + worldOffset.z);
            transform.position = targetBodyPos;

            cachedEyeHeight = headPos.y - currentGroundY;
            cachedLookAtPos = headPos + headTarget.forward * 2f;
            hasLookAt = true;

            float armStep = dt / trackingBlendSeconds;
            if (leftArm != null)
            {
                float desired = (leftTracked && leftHandTarget != null && HasValidHandTarget(leftHandTarget)) ? 1f : 0f;
                leftArm.weight = Mathf.MoveTowards(leftArm.weight, desired, armStep);
            }
            if (rightArm != null)
            {
                float desired = (rightTracked && rightHandTarget != null && HasValidHandTarget(rightHandTarget)) ? 1f : 0f;
                rightArm.weight = Mathf.MoveTowards(rightArm.weight, desired, armStep);
            }

            SampleMotion(targetBodyPos, dt);
        }

        bool HasValidHandTarget(Transform target)
        {
            if (headTarget == null || target == null) return false;
            return !((target.position - headTarget.position).sqrMagnitude > 4f && target.position.sqrMagnitude < 0.0001f);
        }

        void ResetArmWeights()
        {
            if (leftArm != null) leftArm.weight = 0f;
            if (rightArm != null) rightArm.weight = 0f;
        }

        void SampleMotion(Vector3 currentBodyPos, float dt)
        {
            if (animator == null || dt <= 0f) return;

            if (!hasPreviousBodyPos)
            {
                previousBodyPos = currentBodyPos;
                hasPreviousBodyPos = true;
                UpdateWalk(0f, dt);
                return;
            }

            Vector3 delta = currentBodyPos - previousBodyPos;
            previousBodyPos = currentBodyPos;
            delta.y = 0f;
            float planarDistance = delta.magnitude;
            if (planarDistance > 1.5f)
            {
                UpdateWalk(0f, dt);
                return;
            }

            UpdateWalk(planarDistance / dt, dt);
        }

        void UpdateWalk(float speed, float dt)
        {
            if (!animator.isInitialized) return;
            if (!checkedRunRateParam)
            {
                checkedRunRateParam = true;
                hasRunRateParam = false;
                var parameters = animator.parameters;
                for (int i = 0; i < parameters.Length; i++)
                {
                    if (parameters[i].nameHash == RunRateHash) { hasRunRateParam = true; break; }
                }
            }

            int pose = (animator.IsInTransition(0)
                ? animator.GetNextAnimatorStateInfo(0)
                : animator.GetCurrentAnimatorStateInfo(0)).fullPathHash;

            bool moving = speed > (pose == WalkingStateHash || pose == StartingStateHash || pose == RunningStateHash ? 0.04f : 0.1f);
            animator.SetFloat(SpeedHash, speed);
            if (moving)
            {
                lastStartRate = Mathf.Clamp(speed / startEndSpeed, 1f, 2.8f);
                animator.SetFloat(WalkRateHash, Mathf.Clamp(speed / walkSpeed, 0.15f, 2f));
                if (hasRunRateParam) animator.SetFloat(RunRateHash, Mathf.Clamp(speed / runSpeed, 0.7f, 1.8f));
            }

            stepPhase = Mathf.MoveTowards(stepPhase, moving ? 1f : 0f, dt * lastStartRate / StartLength);
            animator.SetFloat(StepPhaseHash, stepPhase);

            if (moving && (pose == IdleStateHash || pose == StoppingStateHash))
                animator.CrossFadeInFixedTime(StartingStateHash, blendSeconds, 0);
            else if (!moving && (pose == WalkingStateHash || pose == StartingStateHash || pose == RunningStateHash))
                animator.CrossFadeInFixedTime(StoppingStateHash, blendSeconds, 0);
            else if (pose == StartingStateHash && stepPhase >= 1f)
            {
                if (hasRunRateParam && speed >= runEnterSpeed)
                    animator.CrossFadeInFixedTime(RunningStateHash, blendSeconds, 0);
                else
                    animator.CrossFade(WalkingStateHash, blendSeconds / StartLength, 0, LoopEntryPhase);
            }
            else if (pose == WalkingStateHash && hasRunRateParam && speed >= runEnterSpeed)
                animator.CrossFadeInFixedTime(RunningStateHash, blendSeconds, 0);
            else if (pose == RunningStateHash && speed < runExitSpeed)
                animator.CrossFadeInFixedTime(WalkingStateHash, blendSeconds, 0);
            else if (pose == StoppingStateHash && stepPhase <= 0f)
                animator.CrossFadeInFixedTime(IdleStateHash, blendSeconds, 0);
        }

        void OnAnimatorIK(int layerIndex)
        {
            if (layerIndex != 0 || isDowned || !hasValidPose || animator == null || !animator.isHuman)
                return;

            if (hasLookAt)
            {
                animator.SetLookAtWeight(0.65f, 0.15f, 0.85f, 0.1f, 0.5f);
                animator.SetLookAtPosition(cachedLookAtPos);
            }

            if (!alignBodyToTrackedHeight)
                return;

            if (!float.IsFinite(cachedEyeHeight) || cachedEyeHeight < 0.2f)
                return;

            float crouchDepth = Mathf.Clamp(referenceEyeHeight - cachedEyeHeight, 0f, maximumCrouchDepth);
            if (crouchDepth < 0.01f)
                return;

            Vector3 leftPosition = animator.GetIKPosition(AvatarIKGoal.LeftFoot);
            Vector3 rightPosition = animator.GetIKPosition(AvatarIKGoal.RightFoot);
            Quaternion leftRotation = animator.GetIKRotation(AvatarIKGoal.LeftFoot);
            Quaternion rightRotation = animator.GetIKRotation(AvatarIKGoal.RightFoot);

            animator.bodyPosition -= transform.up * crouchDepth;
            PlantFoot(AvatarIKGoal.LeftFoot, leftPosition, leftRotation);
            PlantFoot(AvatarIKGoal.RightFoot, rightPosition, rightRotation);
        }

        void PlantFoot(AvatarIKGoal foot, Vector3 position, Quaternion rotation)
        {
            animator.SetIKPositionWeight(foot, 1f);
            animator.SetIKRotationWeight(foot, 1f);
            animator.SetIKPosition(foot, position);
            animator.SetIKRotation(foot, rotation);
        }
    }
}
