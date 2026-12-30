using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;

// Grip keeps its own toggle state. World buttons get a separate momentary selector.
public sealed class ControllerUse : MonoBehaviour
{
    InputAction use;
    XRRayInteractor pointer;

    void Start()
    {
        var rig = FindFirstObjectByType<XROrigin>();
        if (!rig) return;
        var controllers = rig.GetComponentsInChildren<NearFarInteractor>(true);
        foreach (var hand in controllers)
        {
            hand.selectFilters.Add(new XRSelectFilterDelegate((_, target) => target is not XRSimpleInteractable));
            // The controller uses toggle, while hand-tracking uses state change.
            if (hand.selectActionTrigger != XRBaseInputInteractor.InputTriggerType.Toggle) continue;
            hand.uiPressInput.inputSourceMode = XRInputButtonReader.InputSourceMode.Unused;
            if (hand.handedness != InteractorHandedness.Right) continue;

            var child = new GameObject("Command pointer");
            child.SetActive(false);
            child.transform.SetParent(hand.transform, false);
            pointer = child.AddComponent<XRRayInteractor>();
            pointer.interactionManager = hand.interactionManager;
            pointer.maxRaycastDistance = 15f;
            pointer.handedness = hand.handedness;
            if (hand.farInteractionCaster is CurveInteractionCaster caster)
            {
                // Match the visible controller ray, including its held-weapon exclusion.
                pointer.rayOriginTransform = caster.castOrigin;
                pointer.raycastMask = caster.raycastMask;
                pointer.raycastTriggerInteraction = caster.raycastTriggerInteraction;
            }
            pointer.selectActionTrigger = XRBaseInputInteractor.InputTriggerType.StateChange;
            pointer.selectFilters.Add(new XRSelectFilterDelegate((_, target) => target is XRSimpleInteractable));
            pointer.hoverFilters.Add(new XRHoverFilterDelegate((_, target) => target is XRSimpleInteractable));
            use = new InputAction("Interact", InputActionType.Button, "<XRController>{LeftHand}/primaryButton");
            Bind(pointer.selectInput);
            Bind(pointer.uiPressInput);
            pointer.enableUIInteraction = true;
            child.SetActive(true);
            use.Enable();
        }
    }

    void Bind(XRInputButtonReader reader)
    {
        reader.inputSourceMode = XRInputButtonReader.InputSourceMode.InputAction;
        reader.inputActionPerformed = use;
        reader.inputActionValue = use;
    }

    void OnDestroy()
    {
        if (pointer) Destroy(pointer.gameObject);
        use?.Dispose();
    }
}
