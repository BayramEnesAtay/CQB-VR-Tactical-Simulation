using UnityEngine;

namespace CQB.Rescue
{
    [RequireComponent(typeof(Health), typeof(WeaponDamageSource))]
    public sealed class EnemyCombat : MonoBehaviour
    {
        [SerializeField] private Transform muzzle;
        [SerializeField] private WeaponAudio shotAudio;
        [SerializeField, Min(0.1f)] private float reactionDelay = 0.75f;
        [SerializeField, Min(0.1f)] private float shotInterval = 0.9f;
        [SerializeField, Min(1f)] private float range = 15f;
        [SerializeField, Min(1f)] private float projectileSpeed = 60f;
        [SerializeField, Range(0f, 30f)] private float facingTolerance = 12f;
        private WeaponDamageSource damageSource;
        private float nextShotAt = float.PositiveInfinity;

        public bool Available => isActiveAndEnabled && muzzle && damageSource && damageSource.CanLaunch;

        private void Awake() => damageSource = GetComponent<WeaponDamageSource>();

        public void Configure(Transform barrel, WeaponAudio audio)
        {
            muzzle = barrel;
            shotAudio = audio;
        }

        public void Begin(float now) => nextShotAt = now + reactionDelay;
        public void Cancel() => nextShotAt = float.PositiveInfinity;
        private void OnDisable() => Cancel();

        public bool Tick(in TargetMemory memory, float now)
        {
            if (!Available || now < nextShotAt || !memory.Visible || now >= memory.ExpiresAt ||
                !memory.Target || memory.Target.gameObject.scene != gameObject.scene ||
                !memory.Target.TryGetComponent<Health>(out var target) || !target.isActiveAndEnabled || !target.IsAlive)
                return false;

            Vector3 toTarget = memory.LastPosition - muzzle.position;
            if (toTarget.sqrMagnitude > range * range || toTarget.sqrMagnitude < 0.01f) return false;
            Vector3 planar = Vector3.ProjectOnPlane(memory.LastPosition - transform.position, Vector3.up);
            if (planar.sqrMagnitude > 0.01f && Vector3.Angle(transform.forward, planar) > facingTolerance) return false;

            muzzle.rotation = Quaternion.LookRotation(toTarget);
            nextShotAt = now + shotInterval;
            if (!WeaponProjectileFlight.Launch(this, muzzle, range, projectileSpeed, null)) return false;
            if (shotAudio) shotAudio.PlayShot();
            return true;
        }
    }
}
