using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public sealed class WeaponRackSocketFilter : MonoBehaviour, IXRHoverFilter, IXRSelectFilter
{
    [SerializeField] private XRGrabInteractable[] allowedWeapons;

    public bool canProcess => isActiveAndEnabled;

    public bool Process(IXRHoverInteractor interactor, IXRHoverInteractable interactable)
        => Accepts(interactable);

    public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable)
        => Accepts(interactable);

    private bool Accepts(IXRInteractable interactable)
        => interactable is XRGrabInteractable weapon &&
           System.Array.IndexOf(allowedWeapons, weapon) >= 0;
}
