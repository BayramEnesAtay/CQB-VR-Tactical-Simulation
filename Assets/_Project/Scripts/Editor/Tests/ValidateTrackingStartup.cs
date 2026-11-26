using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

public static class ValidateTrackingStartup
{
    public static async Task<object> Run()
    {
        if (!UnityEditor.EditorApplication.isPlaying) throw new Exception("Run in Play Mode");
        var origin = UnityEngine.Object.FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>();
        var body = origin.GetComponent<CharacterController>();
        var transformer = origin.GetComponentInChildren<LocomotionMediator>().bodyTransformer;
        var camera = origin.Camera.transform;
        var driver = camera.GetComponent<TrackedPoseDriver>();
        var offset = origin.CameraFloorOffsetObject.transform;
        Vector3 savedOrigin = origin.transform.position, savedOffset = offset.localPosition;
        Vector3 savedCamera = camera.localPosition;
        Quaternion savedRotation = camera.localRotation;
        bool driverEnabled = driver != null && driver.enabled;
        int checks = 0;
        try
        {
            if (origin.GetComponentsInChildren<XRBodyTransformer>().Length != 1 ||
                !(transformer.constrainedBodyManipulator is TrackedBodyManipulator))
                throw new Exception("Capsule ownership is ambiguous");
            checks++;
            if (driver != null) driver.enabled = false;
            offset.localPosition = Vector3.zero;
            // Reproduce the exact startup regression, then tracking recovery and crouch.
            foreach (float height in new[] { 0f, 1.6f, 0f, 0.6f, 1.9f })
            {
                camera.localPosition = Vector3.up * height;
                int frame = Time.frameCount;
                var deadline = DateTime.UtcNow.AddSeconds(1.5);
                while (DateTime.UtcNow < deadline)
                {
                    // Exercise the actual XRI movement path even when gravity reports grounded.
                    transformer.QueueTransformation(new XROriginMovement { motion = Vector3.down * 0.01f });
                    await Task.Delay(20);
                    if (Mathf.Abs(origin.transform.position.y - savedOrigin.y) > 0.12f)
                        throw new Exception("Floor lost at tracked height " + height);
                    if (body.height < 0.59f) throw new Exception("Collapsed capsule");
                }
                if (Time.frameCount <= frame + 5) throw new Exception("Player loop stalled");
                checks++;
            }
            float drift = origin.transform.position.y - savedOrigin.y;
            var doorway = GameObject.Find("Wall_South_OverDoor").transform;
            foreach (float height in new[] { 1.6f, 1.8f, 1.9f })
            {
                camera.localPosition = Vector3.up * height;
                body.enabled = false;
                origin.transform.position = new Vector3(doorway.position.x, savedOrigin.y, doorway.position.z - 0.8f);
                body.enabled = true;
                Physics.SyncTransforms();
                foreach (float direction in new[] { 1f, -1f })
                {
                    for (int i = 0; i < 20; i++)
                    {
                        transformer.QueueTransformation(new XROriginMovement { motion = Vector3.forward * (direction * 0.1f) });
                        await Task.Delay(25);
                    }
                    float z = origin.transform.position.z;
                    if ((direction > 0 && z < doorway.position.z + 0.9f) ||
                        (direction < 0 && z > doorway.position.z - 0.6f) ||
                        Mathf.Abs(origin.transform.position.y - savedOrigin.y) > 0.12f)
                        throw new Exception("Rig door traversal failed at height " + height);
                    checks++;
                }
            }
            return new { passed = checks, verticalDrift = drift };
        }
        finally
        {
            offset.localPosition = savedOffset;
            camera.SetLocalPositionAndRotation(savedCamera, savedRotation);
            body.enabled = false;
            origin.transform.position = savedOrigin;
            body.enabled = true;
            if (driver != null) driver.enabled = driverEnabled;
        }
    }
}
