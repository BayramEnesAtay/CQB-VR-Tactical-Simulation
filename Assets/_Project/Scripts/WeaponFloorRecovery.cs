using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// Protect the existing grab pose and collider instead of moving a tracked controller.
[RequireComponent(typeof(Rigidbody), typeof(XRGrabInteractable))]
public sealed class WeaponFloorRecovery : MonoBehaviour
{
    [SerializeField, Min(0f)] float clearance = 0.01f;
    [SerializeField, Min(0.1f)] float lostDistance = 1.5f;
    [SerializeField, Min(0.1f)] float floorProbeHeight = 0.55f;
    int surfaceMask;
    Rigidbody body;
    XRGrabInteractable grab;
    Pose spawn;
    float lowestSafeY;

    void Awake()
    {
        surfaceMask = Physics.DefaultRaycastLayers & ~LayerMask.GetMask("HeldWeapon");
        body = GetComponent<Rigidbody>();
        grab = GetComponent<XRGrabInteractable>();
        spawn = new Pose(transform.position, transform.rotation);
        lowestSafeY = spawn.position.y - lostDistance;
    }

    void FixedUpdate()
    {
        if (!grab || !body || body.isKinematic || !grab.enabled) return;
        if (body.position.y < lowestSafeY)
        {
            body.position = spawn.position;
            body.rotation = spawn.rotation;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            return;
        }
        if (!grab.isSelected || body.linearVelocity.y >= 0f) return;
        Bounds bounds = new Bounds(body.position, Vector3.zero);
        foreach (var part in grab.colliders)
            if (part && !part.isTrigger && part.enabled) bounds.Encapsulate(part.bounds);

        // A fast controller movement can cross the ground in a single physics step.
        Vector3 origin = bounds.center;
        origin.y = bounds.min.y + floorProbeHeight;
        float distance = floorProbeHeight + clearance - body.linearVelocity.y * Time.fixedDeltaTime;
        if (!Physics.Raycast(origin, Vector3.down, out var hit, distance, surfaceMask, QueryTriggerInteraction.Ignore)
            || hit.rigidbody || hit.normal.y < 0.7f) return;

        float gap = bounds.min.y - hit.point.y - clearance;
        if (gap < 0f) body.position -= Vector3.up * gap;
        Vector3 velocity = body.linearVelocity;
        velocity.y = Mathf.Max(velocity.y, -Mathf.Max(0f, gap) / Time.fixedDeltaTime);
        body.linearVelocity = velocity;
    }
}
