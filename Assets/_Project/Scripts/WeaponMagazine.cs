using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using CQB.Rescue;

internal sealed class WeaponMagazine
{
    private static WeaponMagazine active;
    private readonly InputAction reload = new("Reload", InputActionType.Button, "<XRController>{RightHand}/secondaryButton");
    private readonly ReloadPose pose = new();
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

    public void Enable(Component weapon)
    {
        grab = weapon.GetComponent<XRGrabInteractable>();
        source = weapon.GetComponent<WeaponDamageSource>();
        if (grab) grab.selectExited.AddListener(OnRelease);
        reload.Enable();
    }

    public void Disable()
    {
        if (grab) grab.selectExited.RemoveListener(OnRelease);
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
        if (!empty || !grab) return;
        if (active != this)
        {
            if (active != null || !reload.WasPressedThisFrame()) return;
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

        if (!grab.interactorsSelecting.Contains(holder) || (source && !source.CanLaunch))
        {
            Cancel();
            return;
        }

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
        holder = null;
        pose.Reset();
    }
}


// Animate the existing mesh and IK target without moving the XR controller or locomotion rig.
internal sealed class ReloadPose
{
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
        Vector3 extracted = socket - weapon.transform.up * (part.name == "Mag" ? 0.21f : 0.14f);
        float phase = Mathf.Min(progress, 1f - progress);
        Vector3 grip = Vector3.Lerp(socket, extracted, Mathf.SmoothStep(0f, 1f, (phase - 0.16f) / 0.13f));
        grip = Vector3.Lerp(grip, belt, Mathf.SmoothStep(0f, 1f, (phase - 0.29f) / 0.18f));
        part.position += grip - socket;
        if (!support) return;
        hand = support;
        trackedPosition = hand.localPosition;
        hand.position = Vector3.Lerp(hand.position, grip, Mathf.SmoothStep(0f, 1f, phase / 0.16f));
    }

    public void RestoreHand()
    {
        if (hand) hand.localPosition = trackedPosition;
        hand = null;
    }

    public void Reset()
    {
        RestoreHand();
        if (part) part.localPosition = seated;
        part = null;
    }
}
