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
        [Min(0.01f)] public float startEndSpeed = 0.92f;
        [Min(0.01f)] public float blendSeconds = 0.14f;

        static readonly int SpeedHash = Animator.StringToHash("Speed");
        static readonly int StepPhaseHash = Animator.StringToHash("StepPhase");
        static readonly int WalkRateHash = Animator.StringToHash("WalkRate");
        static readonly int IdleStateHash = Animator.StringToHash("Base Layer.Standing Base Pose");
        static readonly int StartingStateHash = Animator.StringToHash("Base Layer.Walk Start");
        static readonly int WalkingStateHash = Animator.StringToHash("Base Layer.Walking");
        static readonly int StoppingStateHash = Animator.StringToHash("Base Layer.Walk Stop");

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

        public void SetDowned(bool downed)
        {
            if (isDowned == downed) return;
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
                ApplyDownedPose(currentGroundY);
            }
            else
            {
                hasPreviousBodyPos = false;
                if (hasValidPose)
                {
                    SnapToTargets(currentGroundY, true);
                }
            }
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

            transform.position = new Vector3(lastHeadPos.x, groundY + 0.14f, lastHeadPos.z);
            transform.rotation = Quaternion.LookRotation(flatForward, Vector3.up) * Quaternion.Euler(-85f, 0f, 0f);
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

        public void SnapToTargets(float groundY, bool validPose)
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

            float initialArmWeight = HasValidHandTargets() ? 1f : 0f;
            if (leftArm != null) leftArm.weight = leftHandTarget != null ? initialArmWeight : 0f;
            if (rightArm != null) rightArm.weight = rightHandTarget != null ? initialArmWeight : 0f;

            if (animator != null && animator.isInitialized)
            {
                animator.SetFloat(SpeedHash, 0f);
                animator.SetFloat(StepPhaseHash, 0f);
                stepPhase = 0f;
            }
        }

        public void Tick(float groundY, float dt, bool validPose)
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
                SnapToTargets(groundY, true);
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

            float targetArmWeight = HasValidHandTargets() ? 1f : 0f;
            float armStep = dt / trackingBlendSeconds;
            if (leftArm != null)
            {
                float desired = leftHandTarget != null ? targetArmWeight : 0f;
                leftArm.weight = Mathf.MoveTowards(leftArm.weight, desired, armStep);
            }
            if (rightArm != null)
            {
                float desired = rightHandTarget != null ? targetArmWeight : 0f;
                rightArm.weight = Mathf.MoveTowards(rightArm.weight, desired, armStep);
            }

            SampleMotion(targetBodyPos, dt);
        }

        bool HasValidHandTargets()
        {
            if (headTarget == null) return false;
            Vector3 hp = headTarget.position;
            if (leftHandTarget != null && (leftHandTarget.position - hp).sqrMagnitude > 4f && leftHandTarget.position.sqrMagnitude < 0.0001f)
                return false;
            if (rightHandTarget != null && (rightHandTarget.position - hp).sqrMagnitude > 4f && rightHandTarget.position.sqrMagnitude < 0.0001f)
                return false;
            return true;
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

            int pose = (animator.IsInTransition(0)
                ? animator.GetNextAnimatorStateInfo(0)
                : animator.GetCurrentAnimatorStateInfo(0)).fullPathHash;

            bool moving = speed > (pose == WalkingStateHash || pose == StartingStateHash ? 0.04f : 0.1f);
            animator.SetFloat(SpeedHash, speed);
            if (moving)
            {
                lastStartRate = Mathf.Clamp(speed / startEndSpeed, 1f, 2.8f);
                animator.SetFloat(WalkRateHash, Mathf.Clamp(speed / walkSpeed, 0.15f, 2f));
            }

            stepPhase = Mathf.MoveTowards(stepPhase, moving ? 1f : 0f, dt * lastStartRate / StartLength);
            animator.SetFloat(StepPhaseHash, stepPhase);

            if (moving && (pose == IdleStateHash || pose == StoppingStateHash))
                animator.CrossFadeInFixedTime(StartingStateHash, blendSeconds, 0);
            else if (!moving && (pose == WalkingStateHash || pose == StartingStateHash))
                animator.CrossFadeInFixedTime(StoppingStateHash, blendSeconds, 0);
            else if (pose == StartingStateHash && stepPhase >= 1f)
                animator.CrossFade(WalkingStateHash, blendSeconds / StartLength, 0, LoopEntryPhase);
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
