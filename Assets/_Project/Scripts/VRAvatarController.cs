using System;
using UnityEngine;
using UnityEngine.Animations.Rigging;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;
#if UNITY_EDITOR
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
#endif

public class VRAvatarController : MonoBehaviour
{
    [Header("VR Referanslari")]
    public Transform headCamera;
    public CharacterController characterController;
    public Animator animator;

    [Header("Kafa ve Govde Ayarlari")]
    public Transform headBone;
    public Vector3 bodyOffset = new Vector3(0f, 0f, -0.15f);
    public float turnSmoothSpeed = 10f;
    [SerializeField] private bool alignBodyToTrackedHeight;
    [SerializeField] private bool alignToAvatarEyes;
    private Vector3 eyeOffset;
    private bool hasEyeOffset;
    private bool calibratedHeight;

    public Vector3 AvatarEyePosition => headBone.position + headBone.rotation * (eyeOffset * transform.lossyScale.y);

    private void CalibrateStandingHeight(float eyeHeight)
    {
        if (calibratedHeight || !hasEyeOffset || eyeHeight < 1.4f || eyeHeight > 2.1f)
            return;

        float avatarHeight = transform.parent.InverseTransformPoint(AvatarEyePosition).y - transform.localPosition.y;
        if (avatarHeight < 0.5f) return;
        transform.localScale *= (eyeHeight - bodyOffset.y) / avatarHeight;
        calibratedHeight = true;
    }
    [SerializeField, Min(0.5f)] private float referenceEyeHeight = 1.6f;
    [SerializeField, Min(0f)] private float maximumCrouchDepth = 0.7f;

    [Header("Kol takibi")]
    [SerializeField] private TwoBoneIKConstraint leftArm;
    [SerializeField] private TwoBoneIKConstraint rightArm;
    [SerializeField, Min(0.01f)] private float trackingBlendSeconds = 0.12f;
    private TrackedPoseDriver leftDriver, rightDriver;

    [Header("YÃ¼rÃ¼yÃ¼ÅŸ ve KoÅŸu")]
    [SerializeField, Min(0.01f)] private float walkSpeed = 1.55f;
    [SerializeField, Min(0.01f)] private float runSpeed = 4.1f;
    [SerializeField, Min(0.01f)] private float runEnterSpeed = 3.05f;
    [SerializeField, Min(0.01f)] private float runExitSpeed = 2.75f;
    [SerializeField, Min(0.01f)] private float startEndSpeed = 0.92f;
    [SerializeField, Min(0.01f)] private float blendSeconds = 0.14f;
    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int StepPhase = Animator.StringToHash("StepPhase");
    private static readonly int WalkRate = Animator.StringToHash("WalkRate");
    private static readonly int RunRate = Animator.StringToHash("RunRate");
    private static readonly int Idle = Animator.StringToHash("Base Layer.Standing Base Pose");
    private static readonly int Starting = Animator.StringToHash("Base Layer.Walk Start");
    private static readonly int Walking = Animator.StringToHash("Base Layer.Walking");
    private static readonly int Running = Animator.StringToHash("Base Layer.Running");
    private static readonly int Stopping = Animator.StringToHash("Base Layer.Walk Stop");
    private bool hasRunRateParam;
    private bool checkedRunRateParam;
    // Start frame 43 and loop frame 29 both have the right foot planted
    // and the left foot in swing. Use clip phase so cadence cannot change the entry pose.
    private const float StartLength = 29f / 30f;
    private const float LoopEntryPhase = 29f / 31f;
    private Transform motionSource;
    private Vector3 previousPosition;
    private float phase;
    private float lastStartRate = 1f;
    private bool wasMoving;

    public event Action<float> PlanarMoved;
    public event Action MotionStopped;

    private void OnEnable()
    {
        motionSource = null;
        wasMoving = false;
        injuryState = characterController ? characterController.GetComponent<CQB.Rescue.Health>() : GetComponentInParent<CQB.Rescue.Health>();
        leftDriver = BindArm(leftArm);
        rightDriver = BindArm(rightArm);
    }

    private void OnDisable()
    {
        motionSource = null;
        if (wasMoving)
        {
            wasMoving = false;
            MotionStopped?.Invoke();
        }
    }

    public Transform ReloadHandTarget(bool gunInLeftHand)
    {
        var arm = gunInLeftHand ? rightArm : leftArm;
        return arm ? arm.data.target : null;
    }

    private static TrackedPoseDriver BindArm(TwoBoneIKConstraint arm)
    {
        if (!arm) return null;
        arm.weight = 0f;
        return arm.data.target ? arm.data.target.GetComponentInParent<TrackedPoseDriver>(true) : null;
    }

    private void UpdateArm(TwoBoneIKConstraint arm, TrackedPoseDriver driver, float dt)
    {
        if (!arm) return;
        var action = driver && driver.isActiveAndEnabled ? driver.trackingStateInput.action : null;
        bool tracked = action != null && action.enabled &&
            (action.ReadValue<int>() & (int)InputTrackingState.Position) != 0;
        float control = injuryState ? injuryState.ArmControl(arm == leftArm) : 1f;
        arm.weight = Mathf.MoveTowards(arm.weight, tracked ? control : 0f, dt / trackingBlendSeconds);
    }

    private CQB.Rescue.Health injuryState;

    private void Start()
    {
        if (headBone != null)
        {
            if (alignToAvatarEyes && animator && animator.isHuman)
            {
                var left = animator.GetBoneTransform(HumanBodyBones.LeftEye);
                var right = animator.GetBoneTransform(HumanBodyBones.RightEye);
                if (left && right)
                {
                    eyeOffset = headBone.InverseTransformPoint((left.position + right.position) * 0.5f);
                    hasEyeOffset = true;
                }
            }
            headBone.localScale = Vector3.zero;
        }
    }

    private void LateUpdate()
    {
        bool simulated = false;
#if UNITY_EDITOR
        simulated = InputSystem.GetDevice<XRSimulatedHMD>() != null;
#endif
        // Simulated controllers stay in front of the camera even without real hand tracking.
        UpdateArm(leftArm, simulated ? null : leftDriver, Time.deltaTime);
        UpdateArm(rightArm, simulated ? null : rightDriver, Time.deltaTime);
        if (headCamera == null) return;

        // Govdeyi kameranin yatay (Y) acisina yumusakca dondur
        Vector3 flatForward = Vector3.ProjectOnPlane(headCamera.forward, Vector3.up).normalized;
        if (flatForward.sqrMagnitude > 0.001f)
        {
            Quaternion targetRot = Quaternion.LookRotation(flatForward, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * turnSmoothSpeed);
        }

        // Govdeyi kameranin hafif gerisine hizala (yerel Y = 0 zemin hizasini koruyarak)
        if (transform.parent != null)
        {
            Vector3 localCamPos = transform.parent.InverseTransformPoint(headCamera.position);
            if (hasEyeOffset && !simulated && XRSettings.isDeviceActive)
                CalibrateStandingHeight(localCamPos.y);
            Vector3 localFlatForward = Vector3.ProjectOnPlane(transform.parent.InverseTransformDirection(headCamera.forward), Vector3.up).normalized;
            Vector3 offsetDir = localFlatForward.sqrMagnitude > 0.001f ? Quaternion.LookRotation(localFlatForward, Vector3.up) * bodyOffset : bodyOffset;
            if (hasEyeOffset)
                offsetDir = transform.parent.InverseTransformVector(transform.position - AvatarEyePosition);

            transform.localPosition = new Vector3(
                localCamPos.x + offsetDir.x,
                bodyOffset.y,
                localCamPos.z + offsetDir.z
            );
        }

        // Simulator FPS movement changes the camera inside a stationary XR Origin.
        // In VR keep using the origin so leaning or turning the head cannot trigger steps.
        if (animator && characterController)
            SampleMotion(simulated, Time.deltaTime);
    }

    private void OnAnimatorIK(int layerIndex)
    {
        if (layerIndex != 0 || !alignBodyToTrackedHeight || !animator || !animator.isHuman ||
            !headCamera || !transform.parent)
            return;

        float eyeHeight = transform.parent.InverseTransformPoint(headCamera.position).y;
        if (!float.IsFinite(eyeHeight) || eyeHeight < 0.2f)
            return;

        float standingHeight = hasEyeOffset ? transform.parent.InverseTransformPoint(AvatarEyePosition).y : referenceEyeHeight;
        float crouchDepth = Mathf.Clamp(standingHeight - eyeHeight, 0f, maximumCrouchDepth);
        if (crouchDepth < 0.01f)
            return;

        // Capture the animated foot goals before lowering the humanoid hips.
        // The leg solver bends the knees while retaining the original foot pose.
        Vector3 leftPosition = animator.GetIKPosition(AvatarIKGoal.LeftFoot);
        Vector3 rightPosition = animator.GetIKPosition(AvatarIKGoal.RightFoot);
        Quaternion leftRotation = animator.GetIKRotation(AvatarIKGoal.LeftFoot);
        Quaternion rightRotation = animator.GetIKRotation(AvatarIKGoal.RightFoot);

        animator.bodyPosition -= transform.up * crouchDepth;
        PlantFoot(AvatarIKGoal.LeftFoot, leftPosition, leftRotation);
        PlantFoot(AvatarIKGoal.RightFoot, rightPosition, rightRotation);
    }

    private void PlantFoot(AvatarIKGoal foot, Vector3 position, Quaternion rotation)
    {
        animator.SetIKPositionWeight(foot, 1f);
        animator.SetIKRotationWeight(foot, 1f);
        animator.SetIKPosition(foot, position);
        animator.SetIKRotation(foot, rotation);
    }

    private void SampleMotion(bool simulated, float dt)
    {
        Transform source = simulated ? headCamera : characterController.transform;
        Vector3 position = source.position;
        if (motionSource != source)
        {
            motionSource = source;
            previousPosition = position;
        }
        Vector3 delta = position - previousPosition;
        previousPosition = position;
        delta.y = 0f;
        float planarDistance = delta.magnitude;
        if (dt > 0f)
        {
            if (planarDistance > 1.5f)
            {
                UpdateWalk(0f, dt);
                if (wasMoving)
                {
                    wasMoving = false;
                    MotionStopped?.Invoke();
                }
                return;
            }

            bool moving = UpdateWalk(planarDistance / dt, dt);
            if (moving && planarDistance > 0.0001f)
            {
                wasMoving = true;
                PlanarMoved?.Invoke(planarDistance);
            }
            else if (!moving && wasMoving)
            {
                wasMoving = false;
                MotionStopped?.Invoke();
            }
        }
    }

    private bool UpdateWalk(float speed, float dt)
    {
        if (!animator.isInitialized) return false;
        if (!checkedRunRateParam)
        {
            checkedRunRateParam = true;
            hasRunRateParam = false;
            var parameters = animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].nameHash == RunRate) { hasRunRateParam = true; break; }
            }
        }
        int pose = (animator.IsInTransition(0)
            ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0)).fullPathHash;
        bool moving = speed > (pose == Walking || pose == Starting || pose == Running ? 0.04f : 0.1f);
        animator.SetFloat(SpeedHash, speed);
        if (moving)
        {
            lastStartRate = Mathf.Clamp(speed / startEndSpeed, 1f, 2.8f);
            animator.SetFloat(WalkRate, Mathf.Clamp(speed / walkSpeed, 0.15f, 2f));
            if (hasRunRateParam) animator.SetFloat(RunRate, Mathf.Clamp(speed / runSpeed, 0.7f, 1.8f));
        }

        // Both states sample the same clip. Reversing mid-step preserves the current pose.
        phase = Mathf.MoveTowards(phase, moving ? 1f : 0f, dt * lastStartRate / StartLength);
        animator.SetFloat(StepPhase, phase);
        if (moving && (pose == Idle || pose == Stopping))
            animator.CrossFadeInFixedTime(Starting, blendSeconds, 0);
        else if (!moving && (pose == Walking || pose == Starting || pose == Running))
            animator.CrossFadeInFixedTime(Stopping, blendSeconds, 0);
        else if (pose == Starting && phase >= 1f)
        {
            if (hasRunRateParam && speed >= runEnterSpeed)
                animator.CrossFadeInFixedTime(Running, blendSeconds, 0);
            else
                animator.CrossFade(Walking, blendSeconds / StartLength, 0, LoopEntryPhase);
        }
        else if (pose == Walking && hasRunRateParam && speed >= runEnterSpeed)
            animator.CrossFadeInFixedTime(Running, blendSeconds, 0);
        else if (pose == Running && speed < runExitSpeed)
            animator.CrossFadeInFixedTime(Walking, blendSeconds, 0);
        else if (pose == Stopping && phase <= 0f)
            animator.CrossFadeInFixedTime(Idle, blendSeconds, 0);
        return moving;
    }
}
