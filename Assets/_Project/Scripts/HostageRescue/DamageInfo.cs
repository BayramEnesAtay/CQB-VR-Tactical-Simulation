using UnityEngine;
using UnityEngine.SceneManagement;

namespace CQB.Rescue
{
    public readonly struct ShotEvent
    {
        public readonly ulong Id;
        public readonly Scene Scene;
        public readonly Transform Source;
        public readonly Vector3 Origin;

        public ShotEvent(ulong id, Scene scene, Transform source, Vector3 origin)
        {
            Id = id;
            Scene = scene;
            Source = source;
            Origin = origin;
        }
    }

    public readonly struct DamageInfo
    {
        public readonly ShotEvent Shot;
        public readonly Transform Target;
        public readonly Vector3 Position;
        public readonly float Amount;

        public DamageInfo(ShotEvent shot, Transform target, Vector3 position, float amount)
        {
            Shot = shot;
            Target = target;
            Position = position;
            Amount = amount;
        }
    }

    public interface IDamageable
    {
        bool IsAlive { get; }
        bool ApplyDamage(in DamageInfo damage);
    }
}
