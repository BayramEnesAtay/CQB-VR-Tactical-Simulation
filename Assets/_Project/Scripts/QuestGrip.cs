using UnityEngine;
using UnityEngine.XR;

internal static class QuestGrip
{
    public static bool TryPose(bool left, out Vector3 position, out Quaternion rotation)
    {
        position = default;
        rotation = Quaternion.identity;
        var device = InputDevices.GetDeviceAtXRNode(left ? XRNode.LeftHand : XRNode.RightHand);
        return device.isValid && device.TryGetFeatureValue(CommonUsages.isTracked, out bool valid) && valid &&
            device.TryGetFeatureValue(CommonUsages.devicePosition, out position) &&
            device.TryGetFeatureValue(CommonUsages.deviceRotation, out rotation) &&
            float.IsFinite(position.sqrMagnitude) && position.sqrMagnitude > 0.0001f;
    }
}
