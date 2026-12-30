using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CQB.Rescue
{
    public sealed class EnemyPerception : MonoBehaviour
    {
        static readonly ProfilerMarker VisionMarker = new("CQB.Rescue.Enemy.Vision");
        static readonly ProfilerMarker HearingMarker = new("CQB.Rescue.Enemy.Hearing");
        [SerializeField, Min(0)] float hearingRadius = 8f;
        [SerializeField] bool reactToAlliedShots;
        [SerializeField] SceneTargetProvider targetProvider;
        [SerializeField, Min(0)] float visionRange = 12f;
        [SerializeField, Range(0, 360)] float fieldOfView = 100f;
        [SerializeField, Min(0)] float eyeHeight = 1.6f;
        [SerializeField, Min(0.05f)] float visionInterval = 0.3f;
        [SerializeField, Min(0)] float memorySeconds = 4f;
        [SerializeField] LayerMask visibilityMask = Physics.DefaultRaycastLayers;
        readonly RaycastHit[] sightHits = new RaycastHit[16];
        readonly List<TargetCandidate> targetBuffer = new(4);
        const float TargetStickinessMeters = 0.75f;
        float nextVisionAt;

        public event Action Heard;
        public event Action<Vector3> SoundHeard;
        public SceneTargetProvider TargetProvider => targetProvider;
        public void SetTargetProvider(SceneTargetProvider provider) => targetProvider = provider;

        void OnEnable()
        {
            WeaponProjectileFlight.ShotSourceLaunched += OnSourceSound;
            // Offset the first sight poll so NPCs do not all query on the same tick.
            nextVisionAt = Time.time + Mathf.Abs(GetInstanceID() % 4) * visionInterval / 4f;
        }

        void OnDisable() => WeaponProjectileFlight.ShotSourceLaunched -= OnSourceSound;

        void OnSourceSound(Scene scene, Vector3 position, Transform source)
        {
            if (source && source.IsChildOf(transform)) return;
            if (!reactToAlliedShots && source && source.TryGetComponent<WeaponDamageSource>(out var weapon) &&
                weapon.SourceKind == ShotSourceKind.Enemy) return;
            OnSound(scene, position);
        }

        void OnSound(Scene scene, Vector3 position)
        {
            using var profiler = HearingMarker.Auto();
#if UNITY_EDITOR
            using var measurement = NpcEditorTiming.Sample(NpcEditorTiming.Scope.Perception);
#endif
            if (scene == gameObject.scene && (transform.position - position).sqrMagnitude <= hearingRadius * hearingRadius)
            {
                SoundHeard?.Invoke(position);
                Heard?.Invoke();
            }
        }

        public void PollVision(EnemyBlackboard state, float now)
        {
            if (now < nextVisionAt) return;
            nextVisionAt = now + visionInterval;
            SampleVision(state, now);
        }

        public void SampleVision(EnemyBlackboard state, float now)
        {
            using var profiler = VisionMarker.Auto();
#if UNITY_EDITOR
            using var measurement = NpcEditorTiming.Sample(NpcEditorTiming.Scope.Vision);
#endif
            if (state.Inactive || !isActiveAndEnabled || !targetProvider)
            {
                state.ForgetTarget();
                return;
            }

            int count = targetProvider.GetActiveTargets(gameObject.scene, targetBuffer);
            if (count == 0)
            {
                state.ForgetTarget();
                return;
            }

            Transform currentTarget = state.Target.Target;
            Transform bestTarget = null;
            Vector3 bestPosition = default;
            float bestScore = float.PositiveInfinity;
            Vector3 origin = transform.position + Vector3.up * eyeHeight;

            for (int i = 0; i < count; i++)
            {
                TargetCandidate candidate = targetBuffer[i];
                // A tracked headset can sit outside the locomotion capsule.
                // Use visible upper torso, retaining the sight point above cover.
                Vector3 position = candidate.Position;
                Collider body = null;
                if (candidate.Root.TryGetComponent<CharacterController>(out var controller))
                    body = controller;
                else if (candidate.Root.TryGetComponent<Coop.RemotePlayerProxy>(out var proxy))
                    body = proxy.BodyCollider;
                if (body && body.enabled)
                {
                    var bounds = body.bounds;
                    var chest = bounds.center + Vector3.up * (bounds.extents.y * 0.42f);
                    if (IsVisible(candidate.Root, chest)) position = chest;
                    else if (!IsVisible(candidate.Root, position)) continue;
                }
                else if (!IsVisible(candidate.Root, position)) continue;

                float dist = Vector3.Distance(origin, position);
                if (candidate.Root == currentTarget) dist -= TargetStickinessMeters;
                if (dist < bestScore)
                {
                    bestScore = dist;
                    bestTarget = candidate.Root;
                    bestPosition = position;
                }
            }

            if (bestTarget != null)
            {
                if (currentTarget != bestTarget) state.ForgetTarget();
                bool damageable = bestTarget.TryGetComponent<Health>(out var health) && health.isActiveAndEnabled && health.IsAlive;
                state.Observe(bestTarget, bestPosition, now, Mathf.Max(memorySeconds, visionInterval), damageable);
            }
            else
            {
                bool currentStillValid = false;
                if (currentTarget != null)
                {
                    for (int i = 0; i < count; i++)
                    {
                        if (targetBuffer[i].Root == currentTarget)
                        {
                            currentStillValid = true;
                            break;
                        }
                    }
                }

                if (currentTarget != null && !currentStillValid) state.ForgetTarget();
                else state.LoseSight(now);
            }
        }

        bool IsVisible(Transform target, Vector3 position)
        {
            Vector3 origin = transform.position + Vector3.up * eyeHeight;
            Vector3 offset = position - origin;
            float distanceSquared = offset.sqrMagnitude;
            if (!float.IsFinite(distanceSquared) || distanceSquared > visionRange * visionRange) return false;
            if (distanceSquared < 0.000001f) return true;

            float distance = Mathf.Sqrt(distanceSquared);
            Vector3 direction = offset / distance;
            if (fieldOfView < 360f && Vector3.Dot(transform.forward, direction) < Mathf.Cos(fieldOfView * 0.5f * Mathf.Deg2Rad))
                return false;

            Scene scene = gameObject.scene;
            PhysicsScene physics = scene.GetPhysicsScene();
            if (!physics.IsValid()) return false;
            int count = physics.Raycast(origin, direction, sightHits, distance, visibilityMask, QueryTriggerInteraction.Ignore);
            if (count >= sightHits.Length) return false;

            // Non-alloc raycast results are unordered. Only the closest scene hit matters.
            float nearestDistance = float.PositiveInfinity;
            bool nearestIsTarget = true;
            for (int i = 0; i < count; i++)
            {
                Collider collider = sightHits[i].collider;
                if (!collider || collider.gameObject.scene != scene || collider.transform.IsChildOf(transform)) continue;
                float hitDistance = sightHits[i].distance;
                bool isTarget = collider.transform.IsChildOf(target);
                if (hitDistance < nearestDistance || (hitDistance == nearestDistance && !isTarget))
                {
                    nearestDistance = hitDistance;
                    nearestIsTarget = isTarget;
                }
            }
            return nearestIsTarget;
        }
    }
}
