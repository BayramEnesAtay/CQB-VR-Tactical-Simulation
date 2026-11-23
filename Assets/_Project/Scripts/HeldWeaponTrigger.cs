using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
public sealed class HeldWeaponTrigger : System.IDisposable
{
    private readonly XRGrabInteractable grab;
    private bool activated;
    private XRNode? hand;
    public HeldWeaponTrigger(XRGrabInteractable grab)
    {
        this.grab = grab;
        if (grab == null) return;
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
        hand = null;
        if (grab == null || grab.interactorsSelecting.Count == 0) return;
        string name = grab.interactorsSelecting[0].handedness.ToString();
        if (name == "Left") hand = XRNode.LeftHand;
        else if (name == "Right") hand = XRNode.RightHand;
    }
    private void OnActivated(ActivateEventArgs args) => activated = true;
    private void OnDeactivated(DeactivateEventArgs args) => activated = false;
    private void OnSelected(SelectEnterEventArgs args) { activated = false; UpdateHand(); }
    private void OnReleased(SelectExitEventArgs args) { activated = false; UpdateHand(); }
    public void Dispose()
    {
        if (grab == null) return;
        grab.activated.RemoveListener(OnActivated); grab.deactivated.RemoveListener(OnDeactivated);
        grab.selectEntered.RemoveListener(OnSelected); grab.selectExited.RemoveListener(OnReleased);
    }
}
