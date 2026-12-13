using System;
using System.Reflection;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations.Rigging;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR;

public static class ValidateAvatarWalk
{
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/_Project/Scenes/TirShootingRange_Scene.unity");
        var body = UnityEngine.Object.FindFirstObjectByType<VRAvatarController>(FindObjectsInactive.Include);
        var animator = body.animator;
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var tick = (Action<bool, float>)Delegate.CreateDelegate(typeof(Action<bool, float>), body,
            typeof(VRAvatarController).GetMethod("SampleMotion", flags));
        bool simulated = true;
        typeof(VRAvatarController).GetMethod("OnEnable", flags).Invoke(body, null);
        var arms = body.GetComponentsInChildren<TwoBoneIKConstraint>(true);
        if (arms.Length != 2 || animator.applyRootMotion || !animator.isHuman) throw new Exception("Invalid avatar setup");
        foreach (var arm in arms)
        {
            var driver = arm.data.target.GetComponentInParent<TrackedPoseDriver>(true);
            if (arm.weight != 0 || !driver || driver.trackingStateInput.action == null) throw new Exception(arm.name);
        }
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.Rebind();
        animator.Update(0);
        void Step(float speed, int frames, string expected)
        {
            for (int i = 0; i < frames; i++)
            {
                Transform mover = simulated ? body.headCamera : body.characterController.transform;
                mover.position += Vector3.forward * (speed / 60f);
                bool wasTransitioningToWalk = animator.IsInTransition(0) &&
                    animator.GetNextAnimatorStateInfo(0).IsName("Base Layer.Walking");
                tick(simulated, 1f / 60);
                animator.Update(1f / 60);
                if (!wasTransitioningToWalk && animator.IsInTransition(0))
                {
                    var next = animator.GetNextAnimatorStateInfo(0);
                    if (next.IsName("Base Layer.Walking"))
                    {
                        float entryPhase = Mathf.Repeat(next.normalizedTime, 1f);
                        Debug.Log($"WALK CHECK entry phase {entryPhase:F3} at {speed:F2} m/s");
                        if (Mathf.Abs(Mathf.DeltaAngle(entryPhase * 360f, 29f / 31f * 360f)) > 18f)
                            throw new Exception("Walk must begin with the right foot planted.");
                    }
                }
            }
            var state = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
            Debug.Log($"WALK CHECK {expected} {state.fullPathHash} t={state.normalizedTime}");
            if (!state.IsName("Base Layer." + expected)) throw new Exception("Expected " + expected);
        }
        void HandsDown()
        {
            float hips = animator.GetBoneTransform(HumanBodyBones.Hips).position.y;
            foreach (var bone in new[]{HumanBodyBones.LeftHand, HumanBodyBones.RightHand})
            {
                float height = animator.GetBoneTransform(bone).position.y - hips;
                Debug.Log($"WALK CHECK {bone} above hips {height}");
                if (height > 0.12f) throw new Exception("Raised hand " + bone);
            }
        }
        Step(0, 12, "Standing Base Pose");
        HandsDown();
        Step(1f, 14, "Walk Start");
        Step(1f, 100, "Walking");
        Step(0, 12, "Walk Stop");
        Step(0, 60, "Standing Base Pose");
        HandsDown();
        simulated = false;
        Step(0, 2, "Standing Base Pose");
        body.headCamera.position += Vector3.right * 0.2f;
        Step(0, 2, "Standing Base Pose");
        Step(1, 6, "Walk Start");
        Step(0, 3, "Walk Stop");
        Step(2.5f, 6, "Walk Start");
        Step(2.5f, 40, "Walking");
        Step(0, 60, "Standing Base Pose");
        HandsDown();
        var updateArm = (Action<TwoBoneIKConstraint, TrackedPoseDriver, float>)Delegate.CreateDelegate(
            typeof(Action<TwoBoneIKConstraint, TrackedPoseDriver, float>), body,
            typeof(VRAvatarController).GetMethod("UpdateArm", flags));
        var left = InputSystem.AddDevice<XRController>();
        var right = InputSystem.AddDevice<XRController>();
        try
        {
            InputSystem.SetDeviceUsage(left, CommonUsages.LeftHand);
            InputSystem.SetDeviceUsage(right, CommonUsages.RightHand);
            foreach (var arm in arms)
                arm.data.target.GetComponentInParent<TrackedPoseDriver>(true).trackingStateInput.action.Enable();
            void Track(int l, int r)
            {
                InputState.Change(left.trackingState, l);
                InputState.Change(right.trackingState, r);
                foreach (var arm in arms)
                {
                    var driver = arm.data.target.GetComponentInParent<TrackedPoseDriver>(true);
                    updateArm(arm, driver, 0.2f);
                    int tracking = arm.name == "LeftArm_IK" ? l : r;
                    if (arm.weight != (tracking > 0 ? 1f : 0f))
                        throw new Exception($"Tracking mismatch {arm.name} {arm.weight}, expected {tracking}, " +
                            $"driver={driver.isActiveAndEnabled}, active={driver.gameObject.activeInHierarchy}, " +
                            $"action={driver.trackingStateInput.action.ReadValue<int>()}, controls={driver.trackingStateInput.action.controls.Count}, device={left.trackingState.ReadValue()}");
                }
            }
            Track(3, 3);
            Step(1.55f, 60, "Walking");
            Track(0, 3);
            Track(3, 0);
            Track(0, 0);
        }
        finally
        {
            InputSystem.RemoveDevice(left);
            InputSystem.RemoveDevice(right);
        }
        Debug.Log("WALK CHECK PASS");
    }
}
