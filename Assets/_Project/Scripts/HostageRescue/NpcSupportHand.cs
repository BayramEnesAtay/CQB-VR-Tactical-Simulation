using UnityEngine;

namespace CQB.Rescue
{
    [RequireComponent(typeof(Animator))]
    public sealed class NpcSupportHand : MonoBehaviour
    {
        static readonly int Aim = Animator.StringToHash("Aim");
        static readonly int Walk = Animator.StringToHash("Walk");
        [SerializeField] Transform visual;
        [SerializeField] Vector3 contact = new(-0.01f, -0.04f, -0.24f);
        Animator animator;
        Transform wrist;
        Transform finger;

        void Awake()
        {
            animator = GetComponent<Animator>();
            wrist = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            finger = animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
        }

        void OnAnimatorIK(int layer)
        {
            if (layer != 0 || !visual || !wrist || !finger) return;
            var current = animator.GetCurrentAnimatorStateInfo(layer);
            float weight = PoseWeight(current);
            float walk = current.shortNameHash == Walk ? 1f : 0f;
            if (animator.IsInTransition(layer))
            {
                var next = animator.GetNextAnimatorStateInfo(layer);
                float blend = animator.GetAnimatorTransitionInfo(layer).normalizedTime;
                weight = Mathf.Lerp(weight, PoseWeight(next), blend);
                walk = Mathf.Lerp(walk, next.shortNameHash == Walk ? 1f : 0f, blend);
            }
            animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, weight);
            if (weight <= 0f) return;

            // Offset the wrist by the palm depth, retaining the clip's hand rotation.
            var palmOffset = (finger.position - wrist.position) * 0.6f;
            var walkOffset = new Vector3(-0.02f, 0.055f, 0.07f);
            var propOffset = visual.TransformPoint(contact + walkOffset * walk) - visual.parent.position;
            var right = animator.GetIKPosition(AvatarIKGoal.RightHand);
            animator.SetIKPosition(AvatarIKGoal.LeftHand, right + propOffset - palmOffset);
        }

        static float PoseWeight(AnimatorStateInfo info) =>
            info.shortNameHash == Aim || info.shortNameHash == Walk ? 1f : 0f;
    }
}
