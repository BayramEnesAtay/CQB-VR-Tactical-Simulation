using System;
using UnityEngine;
namespace CQB.Rescue
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed class RescueZone : MonoBehaviour
    {
        [SerializeField] public HostageDecision hostage;
        internal MissionController mission;
        public bool SuppressLocalRescue { get; set; }
        public event Action HostageRescued;

        private BoxCollider area;

        private void OnEnable()
        {
            area = GetComponent<BoxCollider>();
            if (hostage && hostage.TryGetComponent(out HostageNavigation navigation))
                navigation.EvacuationZone = this;
        }

        private void OnDisable()
        {
            if (hostage && hostage.TryGetComponent(out HostageNavigation navigation) && navigation.EvacuationZone == this)
                navigation.EvacuationZone = null;
        }

        internal bool ContainsPlayer(Vector3 position)
        {
            if (!area || !area.enabled) return false;
            // The XR origin is at the feet. Check its horizontal position at trigger height.
            Bounds bounds = area.bounds;
            if (position.y > bounds.max.y || position.y < bounds.min.y - Physics.defaultContactOffset) return false;
            position.y = bounds.center.y;
            return area.ClosestPoint(position) == position;
        }

        internal Vector3 Destination
        {
            get
            {
                Bounds bounds = area.bounds;
                return new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            }
        }

        private void OnTriggerEnter(Collider other) => TryComplete(other);
        private void OnTriggerStay(Collider other) => TryComplete(other);

        private void TryComplete(Collider other)
        {
            if (SuppressLocalRescue || (mission && mission.State == MissionState.Ready)) return;
            if (!hostage || other.GetComponentInParent<HostageDecision>() != hostage) return;
            if (hostage.TryRescue()) HostageRescued?.Invoke();
        }
    }
}
