using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem.XR;

public static class ValidateAvatarCrouch
{
    public static void Run()
    {
        ValidateAvatarWalk.Run();
        EditorSceneManager.OpenScene("Assets/_Project/Scenes/RescueEquipment.unity");
        SessionState.SetBool("CQB.CrouchTest", true);
        EditorApplication.EnterPlaymode();
    }

    public static void RunRange()
    {
        EditorSceneManager.OpenScene("Assets/_Project/Scenes/TirShootingRange_Scene.unity");
        SessionState.SetBool("CQB.CrouchTest", true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    private static void Register()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool("CQB.CrouchTest", false)) return;
            SessionState.EraseBool("CQB.CrouchTest");
            EditorApplication.delayCall += () =>
            {
                try { CheckPoses(); EditorApplication.Exit(0); }
                catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
            };
        };
    }

    private static void CheckPoses()
    {
        var body = UnityEngine.Object.FindFirstObjectByType<VRAvatarController>();
        var animator = body.animator;
        var tracker = body.headCamera.GetComponent<TrackedPoseDriver>();
        if (tracker) tracker.enabled = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.Rebind();
        var left = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
        var right = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        var head = animator.GetBoneTransform(HumanBodyBones.Head);
        var origin = body.transform.parent;
        bool range = body.gameObject.scene.name == "TirShootingRange_Scene";

        void Pose(float height)
        {
            body.headCamera.position = origin.TransformPoint(new Vector3(0f, height, 0f));
            for (int i = 0; i < 4; i++)
            {
                animator.Update(1f / 60f);
                if (range) body.SendMessage("LateUpdate");
            }
        }

        Pose(1.6f);
        if (range)
            Debug.Log($"RANGE POSE camera={body.headCamera.position} eye={body.AvatarEyePosition} feet={left.position}/{right.position} sole offsets={animator.leftFeetBottomHeight}/{animator.rightFeetBottomHeight}");
        float leftY = left.position.y;
        float rightY = right.position.y;
        float headY = head.position.y;
        float rootY = body.transform.position.y;
        foreach (float height in new[] { 1.6f, 1.35f, 1.1f, 0.9f, 1.6f })
        {
            Pose(height);
            float drop = headY - head.position.y;
            float expected = 1.6f - height;
            if (range)
            {
                var delta = body.AvatarEyePosition - body.headCamera.position;
                float leftSole = left.position.y - animator.leftFeetBottomHeight * body.transform.lossyScale.y - origin.position.y;
                float rightSole = right.position.y - animator.rightFeetBottomHeight * body.transform.lossyScale.y - origin.position.y;
                Debug.Log($"RANGE CHECK height={height:F2} eye error={delta.ToString("F3")} soles={leftSole:F3}/{rightSole:F3}");
                if (delta.magnitude > 0.05f || Mathf.Abs(leftSole) > 0.015f || Mathf.Abs(rightSole) > 0.015f)
                    throw new Exception("Range eye alignment or foot grounding failed");
            }
            Debug.Log($"CROUCH CHECK height {height:F2} head drop {drop:F3} feet {left.position.y-leftY:F3}/{right.position.y-rightY:F3}");
            if (Mathf.Abs(drop - expected) > 0.12f || Mathf.Abs(left.position.y-leftY) > 0.05f ||
                Mathf.Abs(right.position.y-rightY) > 0.05f || Mathf.Abs(body.transform.position.y-rootY) > 0.001f)
                throw new Exception("Tracked crouch pose or foot grounding failed");
        }
        Debug.Log("CROUCH CHECK PASS");
        if (!range) return;

        var calibrate = typeof(VRAvatarController).GetMethod("CalibrateStandingHeight",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        calibrate.Invoke(body, new object[] { 1.8f });
        foreach (float height in new[] { 1.8f, 1.5f, 1.1f, 1.8f })
        {
            Pose(height);
            float error = Vector3.Distance(body.AvatarEyePosition, body.headCamera.position);
            float leftSole = left.position.y - animator.leftFeetBottomHeight * body.transform.lossyScale.y - origin.position.y;
            float rightSole = right.position.y - animator.rightFeetBottomHeight * body.transform.lossyScale.y - origin.position.y;
            Debug.Log($"CALIBRATED CHECK height={height:F2} eye error={error:F3} soles={leftSole:F3}/{rightSole:F3}");
            if (error > 0.05f || Mathf.Abs(leftSole) > 0.015f || Mathf.Abs(rightSole) > 0.015f)
                throw new Exception("Calibrated range pose failed");
        }
        Debug.Log("CALIBRATED CHECK PASS");
    }
}
