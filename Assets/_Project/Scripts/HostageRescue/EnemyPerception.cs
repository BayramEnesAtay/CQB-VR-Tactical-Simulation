using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CQB.Rescue
{
    public sealed class EnemyPerception : MonoBehaviour
    {
        [SerializeField, Min(0)] float hearingRadius = 8f;
        public event Action Heard;
        void OnEnable() => WeaponProjectileFlight.ShotLaunched += OnSound;
        void OnDisable() => WeaponProjectileFlight.ShotLaunched -= OnSound;
        void OnSound(Scene scene, Vector3 position)
        {
#if UNITY_EDITOR
            using var measurement = NpcEditorTiming.Sample(NpcEditorTiming.Scope.Perception);
#endif
            if (scene == gameObject.scene && (transform.position - position).sqrMagnitude <= hearingRadius * hearingRadius)
                Heard?.Invoke();
        }
    }
}
