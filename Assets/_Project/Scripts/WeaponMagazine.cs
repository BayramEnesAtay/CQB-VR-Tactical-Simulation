using UnityEngine;
using System.Collections.Generic;
using UnityEngine.XR.Interaction.Toolkit.Transformers;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using CQB.Rescue;

internal sealed class WeaponMagazine
{
    private static WeaponMagazine active;
    private static readonly HashSet<XRGrabInteractable> weapons = new();
    private XRGeneralGrabTransformer steering;
    private XRGeneralGrabTransformer.TwoHandedRotationMode previousMode;

    private bool OtherHandBusy()
    {
        foreach (var weapon in weapons)
        {
            if (!weapon || weapon == grab) continue;
            foreach (var hand in weapon.interactorsSelecting)
            {
                if (hand.handedness == InteractorHandedness.Left || hand.handedness == InteractorHandedness.Right)
                    return true;
            }
        }
        return false;
    }

    private void UpdateSteering()
    {
        if (steering || grab.interactorsSelecting.Count < 2) return;
        for (int i = 0; i < grab.multipleGrabTransformersCount; i++)
        {
            if (grab.GetMultipleGrabTransformerAt(i) is not XRGeneralGrabTransformer transformer) continue;
            steering = transformer;
            previousMode = steering.allowTwoHandedRotation;
            steering.allowTwoHandedRotation = XRGeneralGrabTransformer.TwoHandedRotationMode.FirstHandOnly;
            break;
        }
    }

    private readonly InputAction reload = new("Reload", InputActionType.Button, "<XRController>{RightHand}/secondaryButton");
    private ReloadPose pose;
    private XRGrabInteractable grab;
    private WeaponDamageSource source;
    private VRAvatarController avatar;
    private IXRSelectInteractor holder;
    private int shotsFired;
    private bool empty;
    private float started;
    private float duration;
    private bool left;

    public bool CanFire => !empty;

    public void Enable(Component weapon, ReloadPose animation)
    {
        pose = animation;
        grab = weapon.GetComponent<XRGrabInteractable>();
        source = weapon.GetComponent<WeaponDamageSource>();
        if (grab)
        {
            // Override the controller's far-ray preference only for firearms.
            grab.farAttachMode = UnityEngine.XR.Interaction.Toolkit.Attachment.InteractableFarAttachMode.Near;
            grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
            if (!grab.GetComponent<WeaponFloorRecovery>()) grab.gameObject.AddComponent<WeaponFloorRecovery>();
            if (grab.TryGetComponent(out Rigidbody body))
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            weapons.Add(grab);
            grab.selectExited.AddListener(OnRelease);
        }
        reload.Enable();
    }

    public void Disable()
    {
        if (grab) grab.selectExited.RemoveListener(OnRelease);
        weapons.Remove(grab);
        reload.Disable();
        Cancel();
    }

    private void OnRelease(SelectExitEventArgs args)
    {
        if (ReferenceEquals(args.interactorObject, holder)) Cancel();
    }

    public void RecordShot(int capacity, AudioSource audio)
    {
        if (++shotsFired < capacity) return;
        empty = true;
        if (audio) audio.PlayOneShot(EmptyClick(), 0.85f);
        else if (grab) AudioSource.PlayClipAtPoint(EmptyClick(), grab.transform.position, 0.85f);
    }

    private static AudioClip click;
    private static AudioClip EmptyClick()
    {
        if (click) return click;
        const int rate = 24000;
        var samples = new float[3360];
        var noise = new System.Random(42);
        for (int i = 0; i < samples.Length; i++)
        {
            float t = (float)i / rate;
            float strike = t < 0.052f ? t : t - 0.052f;
            float tone = t < 0.052f ? 2500f : 1450f;
            samples[i] = Mathf.Exp(-strike * 95f) *
                (0.45f * Mathf.Sin(2f * Mathf.PI * tone * strike) + 0.45f * ((float)noise.NextDouble() * 2f - 1f));
        }
        click = AudioClip.Create("Empty magazine", samples.Length, 1, rate, false);
        click.SetData(samples, 0);
        return click;
    }

    public void Tick(float seconds)
    {
        if (TrainingMenu.Paused || CQB.Rescue.Coop.RescueCoopPlayer.LocalDowned || !empty || !grab) return;
        if (active != this)
        {
            if (active != null || !reload.WasPressedThisFrame() || OtherHandBusy()) return;
            foreach (var candidate in grab.interactorsSelecting)
            {
                if (candidate.handedness != InteractorHandedness.Left && candidate.handedness != InteractorHandedness.Right) continue;
                holder = candidate;
                break;
            }
            if (holder == null) return;
            avatar = Object.FindFirstObjectByType<VRAvatarController>();
            left = holder.handedness == InteractorHandedness.Left;
            started = Time.time;
            duration = Mathf.Max(0.1f, seconds);
            active = this;
        }

        if (OtherHandBusy() || !grab.interactorsSelecting.Contains(holder) || (source && !source.CanLaunch))
        {
            Cancel();
            return;
        }

        UpdateSteering();
        float progress = (Time.time - started) / duration;
        if (progress >= 1f)
        {
            Cancel();
            shotsFired = 0;
            empty = false;
            return;
        }
        if (avatar && avatar.headCamera)
            pose.Apply(grab.gameObject, avatar.ReloadHandTarget(left), avatar.headCamera, left, progress);
    }

    public void LateTick() => pose.RestoreHand();

    public static bool IsReloading => active != null;

    public static Vector2 NetworkTiming(float serverTime)
    {
        if (active == null) return Vector2.zero;
        return new Vector2(serverTime - (Time.time - active.started), active.left ? -active.duration : active.duration);
    }

    private void Cancel()
    {
        if (active == this) active = null;
        if (steering) steering.allowTwoHandedRotation = previousMode;
        steering = null;
        holder = null;
        pose?.Reset();
    }
}


// Animate the existing mesh and IK target without moving the XR controller or locomotion rig.
[System.Serializable]
internal sealed class ReloadProfile
{
    [Min(0.01f)] public float travel;
    public float gripHeight;
    public Vector3 wristEuler;

    public ReloadProfile(float distance, float height, float tilt)
    {
        travel = distance;
        gripHeight = height;
        wristEuler = new Vector3(tilt, 0f, 0f);
    }
}

[System.Serializable]
internal sealed class ReloadPose
{
    [SerializeField] private ReloadProfile ak = new(0.21f, 0f, 10f);
    [SerializeField] private ReloadProfile m4 = new(0.21f, 0f, 10f);
    [SerializeField] private ReloadProfile uzi = new(0.17f, -0.065f, 55f);
    [SerializeField] private ReloadProfile pistol = new(0.14f, 0f, 0f);
    private Quaternion trackedRotation;
    private ReloadProfile profile;
    private Transform part;
    private Vector3 seated;
    private Vector3 center;
    private Transform hand;
    private Vector3 trackedPosition;

    public void Apply(GameObject weapon, Transform support, Transform head, bool left, float progress)
    {
        if (!weapon || !head || progress < 0f || progress >= 1f)
        {
            Reset();
            return;
        }
        if (!part || !part.IsChildOf(weapon.transform))
        {
            Reset();
            foreach (var mesh in weapon.GetComponentsInChildren<MeshFilter>(true))
            {
                if ((mesh.name != "Mag" && mesh.name != "Magazin") || !mesh.sharedMesh) continue;
                profile = weapon.name.Contains("Uzi") ? uzi :
                    weapon.name.Contains("M4") ? m4 : mesh.name == "Mag" ? ak : pistol;
                part = mesh.transform;
                seated = part.localPosition;
                center = mesh.sharedMesh.bounds.center;
                break;
            }
        }
        if (!part) return;
        part.localPosition = seated;
        Vector3 socket = part.TransformPoint(center);
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        Vector3 side = Vector3.Cross(Vector3.up, forward) * (left ? 1f : -1f);
        Vector3 belt = head.position + forward * 0.23f + side * 0.19f - Vector3.up * 0.58f;
        Vector3 extracted = socket - weapon.transform.up * profile.travel;
        float phase = Mathf.Min(progress, 1f - progress);
        Vector3 grip = Vector3.Lerp(socket, extracted, Mathf.SmoothStep(0f, 1f, (phase - 0.16f) / 0.13f));
        grip = Vector3.Lerp(grip, belt, Mathf.SmoothStep(0f, 1f, (phase - 0.29f) / 0.18f));
        part.position += grip - socket;
        if (!support) return;
        hand = support;
        trackedPosition = hand.localPosition;
        trackedRotation = hand.localRotation;
        float weight = Mathf.SmoothStep(0f, 1f, phase / 0.16f);
        Vector3 destination = grip + weapon.transform.up * profile.gripHeight;
        if (profile == uzi)
        {
            // Approach the exposed base from below the firing hand.
            float clearance = Mathf.Sin(weight * Mathf.PI);
            destination += (side - weapon.transform.up) * (0.09f * clearance);
        }
        hand.position = Vector3.Lerp(hand.position, destination, weight);
        if (profile.wristEuler != Vector3.zero)
        {
            Vector3 angles = profile.wristEuler;
            if (left) angles = new Vector3(angles.x, -angles.y, -angles.z);
            hand.rotation = Quaternion.Slerp(hand.rotation, weapon.transform.rotation * Quaternion.Euler(angles), weight);
        }
    }

    public void RestoreHand()
    {
        if (hand)
        {
            hand.localPosition = trackedPosition;
            hand.localRotation = trackedRotation;
        }
        hand = null;
    }

    public void Reset()
    {
        RestoreHand();
        if (part) part.localPosition = seated;
        part = null;
    }
}
