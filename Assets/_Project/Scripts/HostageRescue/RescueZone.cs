using System;
using UnityEngine;
namespace CQB.Rescue
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed class RescueZone : MonoBehaviour
    {
        [SerializeField] public HostageDecision hostage;
        public event Action HostageRescued;

        private void OnTriggerEnter(Collider other) => TryComplete(other);
        private void OnTriggerStay(Collider other) => TryComplete(other);

        private void TryComplete(Collider other)
        {
            if (!hostage || other.GetComponentInParent<HostageDecision>() != hostage) return;
            if (hostage.TryRescue()) HostageRescued?.Invoke();
        }
    }
}
