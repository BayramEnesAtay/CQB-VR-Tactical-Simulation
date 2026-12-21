using System;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace CQB.Rescue
{
    public sealed class HostagePerception : MonoBehaviour
    {
        public XRSimpleInteractable interactable;
        public Transform player;

        [SerializeField] private float maxHorizontalDistance = 1.8f;

        public event Action Command;
        public event Action Threat;
        [SerializeField, Min(0f)] private float gunshotHearingRadius = 8f;

        private void Awake()
        {
            if (interactable == null)
                interactable = GetComponent<XRSimpleInteractable>();
        }

        private void OnEnable()
        {
            WeaponProjectileFlight.ShotLaunched += OnShot;
            if (interactable != null)
                interactable.selectEntered.AddListener(OnSelectEntered);
        }

        private void OnDisable()
        {
            WeaponProjectileFlight.ShotLaunched -= OnShot;
            if (interactable != null)
                interactable.selectEntered.RemoveListener(OnSelectEntered);
        }

        private void OnShot(UnityEngine.SceneManagement.Scene scene, Vector3 origin)
        {
            if (scene == gameObject.scene && (origin - transform.position).sqrMagnitude <= gunshotHearingRadius * gunshotHearingRadius)
                Threat?.Invoke();
        }

        private void OnSelectEntered(SelectEnterEventArgs args)
        {
            if (player == null || args == null || args.interactorObject == null)
                return;

            Vector3 hostagePos = transform.position;
            Vector3 playerPos = player.position;
            float dx = playerPos.x - hostagePos.x;
            float dz = playerPos.z - hostagePos.z;
            float maxDist = maxHorizontalDistance;

            if (dx * dx + dz * dz > maxDist * maxDist)
                return;

            if (!args.interactorObject.transform.IsChildOf(player.root) || HasHeldGrabInteractable(args.interactorObject))
                return;

            Command?.Invoke();
        }

        private bool HasHeldGrabInteractable(IXRSelectInteractor interactor)
        {
            if (interactor == null)
                return false;

            var selected = interactor.interactablesSelected;
            if (selected == null)
                return false;

            Transform hostageTransform = transform;
            Transform interactableTransform = interactable != null ? interactable.transform : null;

            for (int i = 0; i < selected.Count; i++)
            {
                IXRSelectInteractable current = selected[i];
                if (current == null || ReferenceEquals(current, interactable))
                    continue;

                if (current is XRGrabInteractable grab)
                {
                    Transform grabTransform = grab.transform;
                    if (grabTransform == hostageTransform || grabTransform.IsChildOf(hostageTransform))
                        continue;

                    if (interactableTransform != null && grabTransform == interactableTransform)
                        continue;

                    return true;
                }
            }

            return false;
        }
    }
}
