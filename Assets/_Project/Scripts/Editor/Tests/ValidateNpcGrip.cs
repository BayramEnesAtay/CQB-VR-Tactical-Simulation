using System;
using CQB.Rescue;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CQB.Editor
{
    public static class ValidateNpcGrip
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/RescueEquipment.unity");
            SessionState.SetBool("CQB.GripTest", true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Register()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool("CQB.GripTest", false)) return;
                SessionState.EraseBool("CQB.GripTest");
                EditorApplication.delayCall += () =>
                {
                    try { Check(); EditorApplication.Exit(0); }
                    catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
                };
            };
        }

        static void Check()
        {
            var actor = Object.FindFirstObjectByType<EnemyScenarioActor>();
            actor.enabled = false;
            var animator = actor.GetComponentInChildren<Animator>();
            if (!animator.GetComponent<NpcSupportHand>()) throw new Exception("Missing support hand");
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.Rebind();
            var rifle = animator.GetBoneTransform(HumanBodyBones.RightHand).Find("NPC Rifle");
            var mesh = rifle.GetComponent<MeshFilter>().sharedMesh;
            foreach (var state in new[] { "Aim", "Walk", "Idle" })
            {
                animator.Play(state, 0, 0.2f);
                for (int i = 0; i < 8; i++) animator.Update(1f / 60f);
                var right = Palm(animator, HumanBodyBones.RightHand, HumanBodyBones.RightMiddleProximal);
                var left = Palm(animator, HumanBodyBones.LeftHand, HumanBodyBones.LeftMiddleProximal);
                var rightLocal = rifle.InverseTransformPoint(right);
                var leftLocal = rifle.InverseTransformPoint(left);
                float rightDistance = Distance(mesh, rightLocal);
                float leftDistance = Distance(mesh, leftLocal);
                Debug.Log($"GRIP {state} right={rightLocal:F3} left={leftLocal:F3} meshDistance={rightDistance:F3}/{leftDistance:F3}");
                if (state != "Idle" && leftDistance > 0.05f) throw new Exception("Hand contact failed in " + state);
            }
        }

        static Vector3 Palm(Animator animator, HumanBodyBones wrist, HumanBodyBones finger)
        {
            var hand = animator.GetBoneTransform(wrist);
            var baseJoint = animator.GetBoneTransform(finger);
            if (!baseJoint) throw new InvalidOperationException("Missing finger bone");
            return Vector3.Lerp(hand.position, baseJoint.position, 0.6f);
        }

        static float Distance(Mesh mesh, Vector3 point)
        {
            float best = float.PositiveInfinity;
            foreach (var vertex in mesh.vertices) best = Mathf.Min(best, (point - vertex).sqrMagnitude);
            return Mathf.Sqrt(best);
        }
    }
}
