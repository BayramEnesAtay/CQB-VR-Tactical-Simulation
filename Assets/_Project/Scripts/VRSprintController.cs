using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;

/// <summary>
/// Project-wide VR sprint controller attached to the player XR Origin.
/// Uses Left Thumbstick Click (no conflict with XRI default bindings) to toggle
/// sprint while moving, plus Left Shift fallback in Editor/Standalone.
/// Respects CQB.Rescue.Health leg injury multipliers automatically.
/// </summary>
[DisallowMultipleComponent]
public sealed class VRSprintController : MonoBehaviour
{
    public ContinuousMoveProvider moveProvider;
    [Min(1.05f)] public float sprintMultiplier = 1.65f;
    [Min(1f)] public float speedBlendRate = 10f;
    [Range(0.05f, 0.5f)] public float moveStickThreshold = 0.15f;
    public bool enableKeyboardShift = true;

    public bool IsSprinting { get; private set; }
    public float BaseWalkSpeed => baseWalkSpeed;

    float baseWalkSpeed = 2.5f;
    CQB.Rescue.Health health;
    UnityEngine.XR.InputDevice leftHandDevice;
    bool vrSprintToggle;
    bool prevClickPressed;

    void Awake()
    {
        ResolveReferences();
    }

    void OnEnable()
    {
        ResolveReferences();
        vrSprintToggle = false;
        prevClickPressed = false;
        IsSprinting = false;
    }

    void OnDisable()
    {
        vrSprintToggle = false;
        prevClickPressed = false;
        IsSprinting = false;
        if (moveProvider != null)
        {
            float legFactor = health != null ? health.LegSpeedMultiplier : 1f;
            moveProvider.moveSpeed = baseWalkSpeed * legFactor;
        }
    }

    public void ResolveReferences()
    {
        if (moveProvider == null)
        {
            moveProvider = GetComponentInChildren<ContinuousMoveProvider>(true);
        }

        if (health == null)
        {
            health = GetComponent<CQB.Rescue.Health>();
        }

        if (moveProvider != null && moveProvider.moveSpeed > 0.01f && baseWalkSpeed <= 0.01f)
        {
            baseWalkSpeed = moveProvider.moveSpeed;
        }
        else if (moveProvider != null && moveProvider.moveSpeed > 0.01f && !IsSprinting)
        {
            baseWalkSpeed = moveProvider.moveSpeed;
        }
    }

    void Update()
    {
        if (moveProvider == null) return;

        bool canSprint = health == null || (health.IsAlive && !health.BothLegsInjured);
        bool wantsSprint = false;

        if (!leftHandDevice.isValid)
        {
            leftHandDevice = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        }

        bool stickMoving = false;
        bool clickPressed = false;
        if (leftHandDevice.isValid)
        {
            if (leftHandDevice.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out Vector2 axis))
            {
                stickMoving = axis.sqrMagnitude >= moveStickThreshold * moveStickThreshold;
            }
            leftHandDevice.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxisClick, out clickPressed);
        }

        if (clickPressed && !prevClickPressed)
        {
            vrSprintToggle = !vrSprintToggle;
        }
        prevClickPressed = clickPressed;

        if (!stickMoving)
        {
            vrSprintToggle = false;
        }

        wantsSprint = vrSprintToggle && stickMoving;

#if UNITY_EDITOR || UNITY_STANDALONE
        if (enableKeyboardShift && Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed)
        {
            wantsSprint = true;
        }
#endif

        IsSprinting = canSprint && wantsSprint;

        float legFactor = health != null ? health.LegSpeedMultiplier : 1f;
        float targetSpeed = baseWalkSpeed * (IsSprinting ? sprintMultiplier : 1f) * legFactor;
        moveProvider.moveSpeed = Mathf.MoveTowards(moveProvider.moveSpeed, targetSpeed, speedBlendRate * Time.deltaTime);
    }
}
