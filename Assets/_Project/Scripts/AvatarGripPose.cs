using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
[RequireComponent(typeof(Animator))]
public sealed class AvatarGripPose : MonoBehaviour
{
    [Serializable]
    private sealed class Hand
    {
        public Transform wristTarget;
        public XRBaseInteractor[] interactors;
        [NonSerialized] public bool leftSide;
        [NonSerialized] public Vector3 restWrist;
        [NonSerialized] public Vector3 palmInWrist;
        [NonSerialized] public Vector3 attachmentCorrection;
        [NonSerialized] public float blend;
        [NonSerialized] public List<Joint> joints;
    }

    private sealed class Joint
    {
        public Transform bone;
        public Quaternion curl;
        public Quaternion basePose;
        public Quaternion applied;
        public bool posed;
    }

    [SerializeField] private Hand left = new Hand();
    [SerializeField] private Hand right = new Hand();
    [SerializeField] private XRGrabInteractable[] supportedGrabs;
    [SerializeField, Min(0.01f)] private float blendSeconds = 0.15f;
    [SerializeField, Min(0f)] private float maximumWristOffset = 0.065f;
    [SerializeField, Range(0f, 90f)] private float proximalCurl = 48f;
    [SerializeField, Range(0f, 90f)] private float intermediateCurl = 53f;
    [SerializeField, Range(0f, 90f)] private float distalCurl = 30f;
    [SerializeField, Range(0f, 90f)] private float thumbCurl = 24f;
    [SerializeField, Min(0f)] float palmClearance = 0.016f;
    [SerializeField, Min(0f)] float supportClearance = 0.024f;
    private Animator animator;

    private void OnEnable()
    {
        animator = GetComponent<Animator>();
        if (!animator.isHuman)
            return;

        Bind(left, HumanBodyBones.LeftHand, HumanBodyBones.LeftThumbProximal);
        Bind(right, HumanBodyBones.RightHand, HumanBodyBones.RightThumbProximal);
    }

    private void Bind(Hand hand, HumanBodyBones wristBone, HumanBodyBones firstFinger)
    {
        Transform wrist = animator.GetBoneTransform(wristBone);
        Transform index = animator.GetBoneTransform(firstFinger + 3);
        Transform little = animator.GetBoneTransform(firstFinger + 12);
        if (!wrist || !index || !little || !hand.wristTarget)
            return;

        hand.leftSide = wristBone == HumanBodyBones.LeftHand;
        hand.restWrist = hand.wristTarget.localPosition;
        hand.joints = new List<Joint>(15);
        Vector3 knuckles = (index.position + little.position) * 0.5f;
        Vector3 palm = Vector3.Lerp(wrist.position, knuckles, 0.55f);
        hand.palmInWrist = wrist.InverseTransformVector(palm - wrist.position);
        Vector3 acrossPalm = (index.position - little.position).normalized;

        for (int finger = 0; finger < 5; finger++)
        {
            for (int segment = 0; segment < 3; segment++)
            {
                Transform bone = animator.GetBoneTransform(firstFinger + finger * 3 + segment);
                if (!bone)
                    continue;

                Transform next = segment < 2
                    ? animator.GetBoneTransform(firstFinger + finger * 3 + segment + 1) : null;
                Vector3 alongFinger = next ? next.position - bone.position : bone.position - bone.parent.position;
                // Mirror the sign with the thumb side, then express the axis in the joint frame.
                Vector3 axis = wristBone == HumanBodyBones.LeftHand ? acrossPalm : -acrossPalm;
                if (finger == 0)
                    axis = Vector3.Cross(alongFinger, palm - bone.position).normalized;
                if (axis.sqrMagnitude < 0.01f)
                    continue;

                float angle = finger == 0 ? thumbCurl : GetCurl(segment);
                hand.joints.Add(new Joint
                {
                    bone = bone,
                    curl = Quaternion.AngleAxis(angle, bone.InverseTransformDirection(axis)),
                });
            }
        }
    }

    private float GetCurl(int segment)
    {
        if (segment == 0) return proximalCurl;
        return segment == 1 ? intermediateCurl : distalCurl;
    }

    private void Update()
    {
        UpdateHand(left, Time.deltaTime);
        UpdateHand(right, Time.deltaTime);
    }

    private void UpdateHand(Hand hand, float deltaTime)
    {
        if (hand.joints == null || !hand.wristTarget)
            return;

        bool holding = TryGetAttachment(hand, out Vector3 attachmentCorrection);
        if (holding)
            hand.attachmentCorrection = attachmentCorrection;
        hand.blend = Mathf.MoveTowards(hand.blend, holding ? 1f : 0f, deltaTime / blendSeconds);

        Transform target = hand.wristTarget;
        Vector3 wristCorrection = hand.attachmentCorrection - target.TransformVector(hand.palmInWrist);
        Vector3 offset = Vector3.ClampMagnitude(wristCorrection, maximumWristOffset) * hand.blend;
        target.localPosition = hand.restWrist + target.parent.InverseTransformVector(offset);

    }

    private void LateUpdate()
    {
        PoseFingers(left);
        PoseFingers(right);
    }

    private void PoseFingers(Hand hand)
    {
        if (hand.joints == null) return;
        foreach (Joint joint in hand.joints)
        {
            ReadBasePose(joint);
            if (hand.blend <= 0f)
            {
                if (joint.posed) joint.bone.localRotation = joint.basePose;
                joint.posed = false;
                continue;
            }

            joint.applied = joint.basePose * Quaternion.Slerp(Quaternion.identity, joint.curl, hand.blend);
            joint.bone.localRotation = joint.applied;
            joint.posed = true;
        }
    }

    private static void ReadBasePose(Joint joint)
    {
        // Keep the last animation pose if the Animator skipped evaluating this joint.
        Quaternion current = joint.bone.localRotation;
        if (!joint.posed || Quaternion.Angle(current, joint.applied) > 0.01f)
            joint.basePose = current;
    }

    private bool TryGetAttachment(Hand hand, out Vector3 correction)
    {
        correction = Vector3.zero;
        if (hand.interactors == null)
            return false;

        foreach (XRBaseInteractor interactor in hand.interactors)
        {
            if (!interactor || !interactor.isActiveAndEnabled)
                continue;

            foreach (IXRSelectInteractable selection in interactor.interactablesSelected)
            {
                if (selection is not XRGrabInteractable grab ||
                    (!grab.GetComponent<AutomaticFire>() &&
                     !grab.GetComponent<SilahScript>() && (supportedGrabs == null || Array.IndexOf(supportedGrabs, grab) < 0)))
                    continue;

                Transform handAttach = interactor.GetAttachTransform(grab);
                Transform objectAttach = grab.GetAttachTransform(interactor);
                if (handAttach && objectAttach)
                {
                    // The XRI attach point is inside the grip. The visible palm rests against its side.
                    bool support = grab.interactorsSelecting.Count > 1 && !ReferenceEquals(grab.interactorsSelecting[0], interactor);
                    float distance = support ? supportClearance : palmClearance;
                    Vector3 lateral = grab.attachTransform ? grab.attachTransform.right : handAttach.right;
                    Vector3 contact = objectAttach.position + lateral * (hand.leftSide ? -distance : distance);
                    correction = contact - hand.wristTarget.parent.TransformPoint(hand.restWrist);
                }
                return true;
            }
        }
        return false;
    }

    private void OnDisable()
    {
        ResetHand(left);
        ResetHand(right);
    }

    private static void ResetHand(Hand hand)
    {
        if (hand.joints == null)
            return;

        if (hand.wristTarget)
            hand.wristTarget.localPosition = hand.restWrist;
        foreach (Joint joint in hand.joints)
        {
            ReadBasePose(joint);
            if (joint.posed) joint.bone.localRotation = joint.basePose;
        }
        hand.joints = null;
        hand.blend = 0f;
        hand.attachmentCorrection = Vector3.zero;
    }
}
