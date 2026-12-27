using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
public sealed class HeldWeaponTrigger : System.IDisposable
{
    // Ground casts include Default. A held gun can otherwise act as a moving floor under the headset.
    private static readonly int HeldLayer = LayerMask.NameToLayer("HeldWeapon");
    private readonly List<GameObject> heldColliders = new();
    private readonly XRGrabInteractable grab;
    private readonly CQB.Rescue.WeaponDamageSource source;
    private bool modified, positionSmooth, rotationSmooth;
    private float positionRate, rotationRate, positionTightness, rotationTightness;
    private bool activated;
    private XRNode? hand;
    public HeldWeaponTrigger(XRGrabInteractable grab)
    {
        this.grab = grab;
        if (grab == null) return;
        source = grab.GetComponent<CQB.Rescue.WeaponDamageSource>();
        if (source && source.Owner) source.Owner.Damaged += OnInjured;
        grab.activated.AddListener(OnActivated); grab.deactivated.AddListener(OnDeactivated);
        grab.selectEntered.AddListener(OnSelected); grab.selectExited.AddListener(OnReleased);
        UpdateHand();
    }
    public bool Pressed
    {
        get
        {
            if (grab == null || !grab.isSelected) return false;
            if (hand.HasValue)
            {
                var device = InputDevices.GetDeviceAtXRNode(hand.Value);
                if (device.isValid && device.TryGetFeatureValue(CommonUsages.triggerButton, out bool pressed)) return pressed;
            }
            return activated;
        }
    }
    private void UpdateHand()
    {
        RestoreGrip();
        hand = null;
        RestoreLayers();
        if (grab == null || grab.interactorsSelecting.Count == 0) return;
        string name = grab.interactorsSelecting[0].handedness.ToString();
        if (name == "Left") hand = XRNode.LeftHand;
        else if (name == "Right") hand = XRNode.RightHand;
        if (grab.interactorsSelecting[0] is not XRSocketInteractor && HeldLayer >= 0)
        {
            foreach (var collider in grab.colliders)
            {
                if (!collider || collider.gameObject.layer != 0) continue;
                heldColliders.Add(collider.gameObject);
                collider.gameObject.layer = HeldLayer;
            }
        }
        ApplyGrip();
    }

    private void RestoreLayers()
    {
        foreach (var item in heldColliders)
            if (item && item.layer == HeldLayer) item.layer = 0;
        heldColliders.Clear();
    }

    private void OnInjured(CQB.Rescue.DamageInfo info) => ApplyGrip();

    private void ApplyGrip()
    {
        if (!grab || !hand.HasValue || !source || !source.Owner || modified ||
            source.Owner.ArmControl(hand == XRNode.LeftHand) >= 1f) return;
        positionSmooth = grab.smoothPosition;
        rotationSmooth = grab.smoothRotation;
        positionRate = grab.smoothPositionAmount;
        rotationRate = grab.smoothRotationAmount;
        positionTightness = grab.tightenPosition;
        rotationTightness = grab.tightenRotation;
        modified = true;
        grab.smoothPosition = grab.smoothRotation = true;
        grab.smoothPositionAmount = grab.smoothRotationAmount = source.InjuredGripResponse;
        grab.tightenPosition = grab.tightenRotation = 0f;
    }

    private void RestoreGrip()
    {
        if (!modified || !grab) return;
        grab.smoothPosition = positionSmooth;
        grab.smoothRotation = rotationSmooth;
        grab.smoothPositionAmount = positionRate;
        grab.smoothRotationAmount = rotationRate;
        grab.tightenPosition = positionTightness;
        grab.tightenRotation = rotationTightness;
        modified = false;
    }

    private void OnActivated(ActivateEventArgs args) => activated = true;
    private void OnDeactivated(DeactivateEventArgs args) => activated = false;
    private void OnSelected(SelectEnterEventArgs args) { activated = false; UpdateHand(); }
    private void OnReleased(SelectExitEventArgs args) { activated = false; UpdateHand(); }
    public void Dispose()
    {
        RestoreLayers();
        if (grab == null) return;
        grab.activated.RemoveListener(OnActivated); grab.deactivated.RemoveListener(OnDeactivated);
        RestoreGrip();
        if (source && source.Owner) source.Owner.Damaged -= OnInjured;
        grab.selectEntered.RemoveListener(OnSelected); grab.selectExited.RemoveListener(OnReleased);
    }
}
