using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

/// <summary>
/// Fits the locomotion capsule immediately before movement. Keeps its last valid
/// height while the XR runtime initializes or reports an invalid head pose.
/// </summary>
[CreateAssetMenu(menuName = "CQB/Tracked Body Manipulator")]
public sealed class TrackedBodyManipulator : CharacterControllerBodyManipulator
{
    public override CollisionFlags MoveBody(Vector3 motion)
    {
        if (linkedBody == null || characterController == null || !characterController.enabled)
            return CollisionFlags.None;

        Vector3 ground = linkedBody.GetBodyGroundLocalPosition();
        float trackedHeight = linkedBody.xrOrigin.CameraInOriginSpaceHeight - ground.y;
        if (!IsFinite(ground.x) || !IsFinite(ground.y) || !IsFinite(ground.z) ||
            !IsFinite(motion.x) || !IsFinite(motion.y) || !IsFinite(motion.z))
            return CollisionFlags.None;

        float height = IsFinite(trackedHeight) && trackedHeight >= 0.2f
            ? Mathf.Clamp(trackedHeight, 0.6f, 2.3f)
            : Mathf.Clamp(characterController.height, 0.6f, 2.3f);

        characterController.height = height;
        characterController.center = new Vector3(ground.x,
            ground.y + height * 0.5f + characterController.skinWidth, ground.z);
        return characterController.Move(motion);
    }

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}
