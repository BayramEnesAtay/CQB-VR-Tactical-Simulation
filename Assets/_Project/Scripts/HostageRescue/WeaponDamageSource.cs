using UnityEngine;

namespace CQB.Rescue
{
    public enum ShotSourceKind { Player, Enemy }

    [DisallowMultipleComponent]
    public sealed class WeaponDamageSource : MonoBehaviour
    {
        [SerializeField] private Health owner;
        [SerializeField] private ShotSourceKind sourceKind;

        [SerializeField, Min(0.1f)] float injuredGripResponse = 7f;
        public float InjuredGripResponse => injuredGripResponse;
        public Health Owner => owner;
        public ShotSourceKind SourceKind => sourceKind;
        public bool CanLaunch => isActiveAndEnabled && owner && owner.isActiveAndEnabled && owner.IsAlive &&
            owner.gameObject.scene == gameObject.scene;

        public void Configure(Health health, ShotSourceKind kind = ShotSourceKind.Player)
        {
            owner = health;
            sourceKind = kind;
        }
    }
}
