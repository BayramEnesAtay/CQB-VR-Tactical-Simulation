using System;
using UnityEngine;

namespace CQB.Rescue
{
    [DisallowMultipleComponent]
    public sealed class Health : MonoBehaviour, IDamageable
    {
        [SerializeField, Min(1f)] private float maximum = 100f;
        private float current;
        private bool initialized;
        private bool protectedFromDamage;

        public float Maximum => maximum;
        public float Current => initialized ? current : Mathf.Max(1f, maximum);
        public bool IsAlive => Current > 0f;
        public event Action<DamageInfo> Damaged;
        public event Action Depleted;

        private void Awake()
        {
            current = Mathf.Max(1f, maximum);
            initialized = true;
        }

        public void Protect() => protectedFromDamage = true;

        public bool ApplyDamage(in DamageInfo damage)
        {
            if (!isActiveAndEnabled || !IsAlive || protectedFromDamage || damage.Target != transform ||
                damage.Shot.Scene != gameObject.scene || !float.IsFinite(damage.Amount) || damage.Amount <= 0f)
                return false;

            current = Mathf.Max(0f, current - damage.Amount);
            bool depleted = !IsAlive;
            Damaged?.Invoke(damage);
            if (depleted) Depleted?.Invoke();
            return true;
        }
    }
}
