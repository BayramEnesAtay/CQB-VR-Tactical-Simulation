using UnityEngine;
public static class WeaponShotResolver
{
    private static readonly RaycastHit[] Hits = new RaycastHit[32];
    public static Collider Fire(Component weapon, Transform muzzle, float range, CQB.Training.TrainingShotReporter reporter)
    {
        return Fire(weapon, muzzle, range, reporter, out _);
    }
    public static Collider Fire(Component weapon, Transform muzzle, float range, CQB.Training.TrainingShotReporter reporter, out RaycastHit impact)
    {
        impact = default;
        if (weapon == null || muzzle == null || range <= 0 || float.IsNaN(range) || float.IsInfinity(range)) return null;
        int count = Physics.RaycastNonAlloc(muzzle.position, muzzle.forward, Hits, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        var hits = count == Hits.Length ? Physics.RaycastAll(muzzle.position, muzzle.forward, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) : Hits;
        if (hits != Hits) count = hits.Length;
        float nearest = float.PositiveInfinity;
        Collider collider = null;
        RaycastHit nearestHit = default;
        for (int i = 0; i < count; i++)
        {
            var candidate = hits[i].collider;
            if (candidate.transform.IsChildOf(weapon.transform) || candidate.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>() != null) continue;
            if (hits[i].distance < nearest) { nearest = hits[i].distance; collider = candidate; nearestHit = hits[i]; }
        }
        var target = collider == null ? null : collider.GetComponentInParent<CQB.Training.TrainingTarget>();
        impact = nearestHit;
        if (reporter != null) reporter.Report(muzzle.position, target);
        if (collider != null && target == null)
        {
            var legacy = collider.GetComponentInParent<HedefScript>();
            if (legacy != null) legacy.Vuruldu(nearestHit, muzzle.forward);
        }
        return collider;
    }
}
