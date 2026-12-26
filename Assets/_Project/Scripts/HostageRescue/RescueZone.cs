using System;
using UnityEngine;
namespace CQB.Rescue
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed class RescueZone : MonoBehaviour
    {
        [SerializeField] public HostageDecision hostage;
        public bool SuppressLocalRescue { get; set; }
        public event Action HostageRescued;

        private void OnTriggerEnter(Collider other) => TryComplete(other);
        private void OnTriggerStay(Collider other) => TryComplete(other);

        private void TryComplete(Collider other)
        {
            if (SuppressLocalRescue) return;
            if (!hostage || other.GetComponentInParent<HostageDecision>() != hostage) return;
            if (hostage.TryRescue()) HostageRescued?.Invoke();
        }
    }
}
