using Unity.XR.CoreUtils;
using UnityEngine;

// Rebase both controllers and the headset together, never the tracked camera itself.
[RequireComponent(typeof(XROrigin))]
public sealed class QuestHeightSetup : MonoBehaviour
{
    [SerializeField, Min(0.1f)] float stableSeconds = 0.65f;
    [SerializeField, Min(0.001f)] float movementTolerance = 0.03f;
    [SerializeField, Min(0f)] float maxCorrection = 0.85f;
    XROrigin rig;
    VRAvatarController avatar;
    float stableSince;
    float sample;
    float baseY;
    bool aligned;

#if DEVELOPMENT_BUILD
    float nextCheck;
    int lastTracking = -1;

    void ReportTracking()
    {
        if (Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + 1f;
        var headset = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.Head);
        bool valid = headset.TryGetFeatureValue(UnityEngine.XR.CommonUsages.trackingState, out var state) &&
            (state & UnityEngine.XR.InputTrackingState.Position) != 0;
        int flags = (valid ? 1 : 0) | (QuestGrip.TryPose(true, out _, out _) ? 2 : 0) |
                    (QuestGrip.TryPose(false, out _, out _) ? 4 : 0);
        if (flags == lastTracking) return;
        lastTracking = flags;
        Debug.Log($"[QuestRig] HMD={valid} left={(flags & 2)!=0} right={(flags & 4)!=0} eyeHeight={rig.CameraInOriginSpaceHeight:F2} aligned={aligned}");
    }
#endif

    void Start()
    {
        rig = GetComponent<XROrigin>();
        avatar = GetComponentInChildren<VRAvatarController>();
    }

    void LateUpdate()
    {
#if DEVELOPMENT_BUILD
        ReportTracking();
#endif
        if (aligned || !avatar || !rig.Camera || !rig.CameraFloorOffsetObject) return;
        var device = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.Head);
        if (!device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool tracked) || !tracked)
        {
            stableSince = 0f;
            return;
        }
        var offset = rig.CameraFloorOffsetObject.transform;
        float height = rig.CameraInOriginSpaceHeight;
        if (!float.IsFinite(height) || height < 0.45f || height > 2.3f) return;
        if (stableSince == 0f || Mathf.Abs(height - sample) > movementTolerance)
        {
            sample = height;
            stableSince = Time.unscaledTime;
            baseY = offset.localPosition.y;
            return;
        }
        if (Time.unscaledTime - stableSince < stableSeconds) return;
        // Each scene starts from the unmodified tracking origin. Keep later crouch motion intact.
        var position = offset.localPosition;
        position.y = baseY + Mathf.Clamp(avatar.StandingEyeHeight - height, -maxCorrection, maxCorrection);
        offset.localPosition = position;
        aligned = true;
#if DEVELOPMENT_BUILD
        lastTracking = -1;
#endif
    }
}
