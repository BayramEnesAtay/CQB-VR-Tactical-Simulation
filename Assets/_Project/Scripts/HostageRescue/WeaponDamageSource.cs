using UnityEngine;

namespace CQB.Rescue
{
    public enum ShotSourceKind { Player, Enemy }

    [DisallowMultipleComponent]
    public sealed class WeaponDamageSource : MonoBehaviour
    {
        [SerializeField] private Health owner;
        [SerializeField, Min(0.01f)] private float damage = 25f;
        [SerializeField] private ShotSourceKind sourceKind;

        public Health Owner => owner;
        public float Damage => damage;
        public ShotSourceKind SourceKind => sourceKind;
        public bool CanLaunch => isActiveAndEnabled && owner && owner.isActiveAndEnabled && owner.IsAlive &&
            owner.gameObject.scene == gameObject.scene && float.IsFinite(damage) && damage > 0f;

        public void Configure(Health health, float amount, ShotSourceKind kind = ShotSourceKind.Player)
        {
            owner = health;
            damage = amount;
            sourceKind = kind;
        }
    }
}
