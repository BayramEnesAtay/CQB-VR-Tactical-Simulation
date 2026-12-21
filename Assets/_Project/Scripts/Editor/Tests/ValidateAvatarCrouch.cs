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

        void Pose(float height)
        {
            body.headCamera.position = origin.TransformPoint(new Vector3(0f, height, 0f));
            for (int i = 0; i < 4; i++) animator.Update(1f / 60f);
        }

        Pose(1.6f);
        float leftY = left.position.y;
        float rightY = right.position.y;
        float headY = head.position.y;
        float rootY = body.transform.position.y;
        foreach (float height in new[] { 1.35f, 1.1f, 0.9f, 1.6f })
        {
            Pose(height);
            float drop = headY - head.position.y;
            float expected = 1.6f - height;
            Debug.Log($"CROUCH CHECK height {height:F2} head drop {drop:F3} feet {left.position.y-leftY:F3}/{right.position.y-rightY:F3}");
            if (Mathf.Abs(drop - expected) > 0.12f || Mathf.Abs(left.position.y-leftY) > 0.05f ||
                Mathf.Abs(right.position.y-rightY) > 0.05f || Mathf.Abs(body.transform.position.y-rootY) > 0.001f)
                throw new Exception("Tracked crouch pose or foot grounding failed");
        }
        Debug.Log("CROUCH CHECK PASS");
    }
}
