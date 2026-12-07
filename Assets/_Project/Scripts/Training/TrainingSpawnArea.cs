using UnityEngine;

namespace CQB.Training
{
    [DisallowMultipleComponent]
    public sealed class TrainingSpawnArea : MonoBehaviour
    {
        [SerializeField] private BoxCollider area;
        [SerializeField] private TrainingTarget target;
        [SerializeField] private Transform playerView;
        [SerializeField, Min(0)] private float coverClearance = 0.5f;
        [SerializeField, Min(0.01f)] private float bodyRadius = 0.55f;
        [SerializeField, Min(0.01f)] private float bodyHeight = 1.6f;
        [SerializeField, Tooltip("Horizontal visual direction relative to the target root.")]
        private float visualForwardYaw;
        [SerializeField, Min(1)] private int attempts = 32;

        public TrainingTarget Target => target;

        public bool TryPlaceTarget()
        {
            if (area == null || target == null)
                return false;

            // Read the authored volume directly. Its collider is disabled in the scene.
            var scale = area.transform.lossyScale;
            var localExtents = area.size * 0.5f;
            float insetX = bodyRadius / Mathf.Abs(scale.x);
            float insetZ = bodyRadius / Mathf.Abs(scale.z);
            if (localExtents.x <= insetX || localExtents.z <= insetZ)
                return false;

            float clearanceRadius = bodyRadius + coverClearance;
            const float floorTolerance = 0.01f;
            float halfHeight = Mathf.Max(bodyHeight - floorTolerance, floorTolerance) * 0.5f;
            var clearanceExtents = new Vector3(clearanceRadius, halfHeight, clearanceRadius);
            Physics.SyncTransforms();

            for (int i = 0; i < attempts; i++)
            {
                var point = area.center + new Vector3(
                    Random.Range(-localExtents.x + insetX, localExtents.x - insetX),
                    -localExtents.y,
                    Random.Range(-localExtents.z + insetZ, localExtents.z - insetZ));
                var position = area.transform.TransformPoint(point);
                var clearanceCenter = position + Vector3.up * (floorTolerance + halfHeight);
                if (Physics.CheckBox(clearanceCenter, clearanceExtents, area.transform.rotation,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    continue;

                var rotation = area.transform.rotation;
                if (playerView != null)
                {
                    var direction = Vector3.ProjectOnPlane(playerView.position - position, Vector3.up);
                    if (direction.sqrMagnitude > 0.001f)
                        rotation = Quaternion.LookRotation(direction) * Quaternion.Euler(0f, -visualForwardYaw, 0f);
                }

                target.transform.SetPositionAndRotation(position, rotation);
                return true;
            }

            return false;
        }
    }
}
