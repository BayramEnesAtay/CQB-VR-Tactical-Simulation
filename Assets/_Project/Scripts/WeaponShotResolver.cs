using System;
using CQB.Training;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class WeaponShotResolver
{
    private static RaycastHit[] hits = new RaycastHit[32];

    public static Collider Fire(Component weapon, Transform muzzle, float range, TrainingShotReporter reporter)
        => Fire(weapon, muzzle, range, reporter, out _);

    public static Collider Fire(Component weapon, Transform muzzle, float range, TrainingShotReporter reporter,
        out RaycastHit impact)
    {
        impact = default;
        if (weapon == null || muzzle == null || !IsPositiveFinite(range))
            return null;

        FindImpact(weapon.gameObject.scene.GetPhysicsScene(), weapon.transform, muzzle.position, muzzle.forward,
            range, out impact);
        var target = ResolveTargetImpact(impact, muzzle.forward);
        if (reporter != null)
            reporter.Report(muzzle.position, target);
        return impact.collider;
    }

    internal static bool IsPositiveFinite(float value)
        => value > 0f && !float.IsInfinity(value);

    internal static bool FindImpact(PhysicsScene physics, Transform weapon, Vector3 origin, Vector3 direction,
        float distance, out RaycastHit impact)
    {
        int count;
        while ((count = physics.Raycast(origin, direction, hits, distance, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore)) == hits.Length)
            Array.Resize(ref hits, hits.Length * 2);

        impact = default;
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            var hit = hits[i];
            var collider = hit.collider;
            if (hit.distance >= nearest || collider == null ||
                (weapon != null && collider.transform.IsChildOf(weapon)) ||
                collider.GetComponentInParent<XROrigin>() != null)
                continue;

            nearest = hit.distance;
            impact = hit;
        }
        return nearest < float.PositiveInfinity;
    }

    internal static TrainingTarget ResolveTargetImpact(RaycastHit impact, Vector3 direction)
    {
        var collider = impact.collider;
        if (collider == null)
            return null;

        var target = collider.GetComponentInParent<TrainingTarget>();
        if (target == null)
        {
            var legacy = collider.GetComponentInParent<HedefScript>();
            if (legacy != null)
                legacy.Vuruldu(impact, direction);
        }
        return target;
    }
}
