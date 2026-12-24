using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CQB.Rescue
{
    public enum FootstepSurface
    {
        Indoor,
        Outdoor
    }

    [DisallowMultipleComponent]
    public sealed class RescueFootstepAudio : MonoBehaviour
    {
        private static readonly RaycastHit[] GroundHits = new RaycastHit[4];
        private static readonly Dictionary<int, FootstepSurface> SurfaceCache = new Dictionary<int, FootstepSurface>(64);

        private static readonly string[] OutdoorNameKeywords =
        {
            "Street",
            "Garden",
            "Entrance walkway",
            "Road",
            "Sidewalk",
            "Asphalt",
            "Pavement",
            "Grass",
            "Mud",
            "Dirt"
        };

        private static readonly string[] OutdoorMaterialKeywords =
        {
            "asphalt",
            "pavement",
            "grass",
            "mud",
            "gravel",
            "dirt"
        };

        public AudioSource source;
        public RescueFootstepAudioProfile profile;
        public bool isPlayer;
        public VRAvatarController playerAvatar;
        public HostageNavigation hostageNavigation;
        public EnemyAnimation enemyAnimation;

        public int StepCount { get; private set; }
        public int IndoorStepCount { get; private set; }
        public int OutdoorStepCount { get; private set; }
        public FootstepSurface LastSurface { get; private set; }

        private float _accumulatedDistance;
        private uint _rng;
        private int _lastIndoorIndex = -1;
        private int _lastOutdoorIndex = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            SurfaceCache.Clear();
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            SurfaceCache.Clear();
        }

        private void Awake()
        {
            ResolveReferences();
            EnsureRngInitialized();
            ApplySourceSettings();
        }

        public void ApplySourceSettings()
        {
            if (!source) return;
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.spread = 0f;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.volume = 1f;
            if (profile != null)
            {
                source.minDistance = profile.minDistance;
                source.maxDistance = profile.maxDistance;
                source.priority = profile.priority;
            }
        }

        private void OnEnable()
        {
            ResolveReferences();
            _accumulatedDistance = 0f;

            if (playerAvatar)
            {
                playerAvatar.PlanarMoved -= HandlePlanarMoved;
                playerAvatar.MotionStopped -= HandleMotionStopped;
                playerAvatar.PlanarMoved += HandlePlanarMoved;
                playerAvatar.MotionStopped += HandleMotionStopped;
            }

            if (hostageNavigation)
            {
                hostageNavigation.PlanarMoved -= HandlePlanarMoved;
                hostageNavigation.MotionStopped -= HandleMotionStopped;
                hostageNavigation.PlanarMoved += HandlePlanarMoved;
                hostageNavigation.MotionStopped += HandleMotionStopped;
            }

            if (enemyAnimation)
            {
                enemyAnimation.PlanarMoved -= HandlePlanarMoved;
                enemyAnimation.MotionStopped -= HandleMotionStopped;
                enemyAnimation.PlanarMoved += HandlePlanarMoved;
                enemyAnimation.MotionStopped += HandleMotionStopped;
            }
        }

        private void OnDisable()
        {
            if (playerAvatar)
            {
                playerAvatar.PlanarMoved -= HandlePlanarMoved;
                playerAvatar.MotionStopped -= HandleMotionStopped;
            }

            if (hostageNavigation)
            {
                hostageNavigation.PlanarMoved -= HandlePlanarMoved;
                hostageNavigation.MotionStopped -= HandleMotionStopped;
            }

            if (enemyAnimation)
            {
                enemyAnimation.PlanarMoved -= HandlePlanarMoved;
                enemyAnimation.MotionStopped -= HandleMotionStopped;
            }

            if (source) source.Stop();
            _accumulatedDistance = 0f;
        }

        private void ResolveReferences()
        {
            if (!playerAvatar) playerAvatar = GetComponent<VRAvatarController>();
            if (!hostageNavigation) hostageNavigation = GetComponent<HostageNavigation>();
            if (!enemyAnimation) enemyAnimation = GetComponent<EnemyAnimation>();
            if (!source)
            {
                Transform child = transform.Find("FootstepAudio");
                if (child) source = child.GetComponent<AudioSource>();
            }
        }

        private void EnsureRngInitialized()
        {
            if (_rng != 0u) return;
            _rng = (uint)GetInstanceID() ^ 0x9E3779B9u;
            if (_rng == 0u) _rng = 0x6D2B79F5u;
        }

        private uint NextUInt()
        {
            EnsureRngInitialized();
            uint x = _rng;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _rng = x;
            return x;
        }

        private float NextFloat01()
        {
            return (NextUInt() & 0x00FFFFFFu) * (1f / 16777216f);
        }

        private void HandlePlanarMoved(float meters)
        {
            if (!isActiveAndEnabled || !source || !profile) return;
            if (!float.IsFinite(meters) || meters <= 0f || meters > 1.5f) return;

            _accumulatedDistance += meters;
            float stride = Mathf.Max(0.2f, profile.strideMeters);
            if (_accumulatedDistance < stride) return;

            _accumulatedDistance %= stride;

            FootstepSurface surface = DetectSurface();
            AudioClip clip = SelectClip(surface);
            if (!clip) return;

            float pitchLow = Mathf.Min(profile.pitchMin, profile.pitchMax);
            float pitchHigh = Mathf.Max(profile.pitchMin, profile.pitchMax);
            source.pitch = Mathf.Lerp(pitchLow, pitchHigh, NextFloat01());
            source.volume = 1f;
            source.PlayOneShot(clip, isPlayer ? profile.playerVolume : profile.npcVolume);

            LastSurface = surface;
            StepCount++;
            if (surface == FootstepSurface.Outdoor)
                OutdoorStepCount++;
            else
                IndoorStepCount++;
        }

        private void HandleMotionStopped()
        {
            _accumulatedDistance = 0f;
        }

        private FootstepSurface DetectSurface()
        {
            Vector3 sourcePos = source.transform.position;
            Vector3 origin = new Vector3(sourcePos.x, transform.position.y + 0.35f, sourcePos.z);

            Transform selfFilter = isPlayer && playerAvatar && playerAvatar.characterController
                ? playerAvatar.characterController.transform
                : transform;

            int hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, GroundHits, 0.9f, ~0, QueryTriggerInteraction.Ignore);
            Collider closest = null;
            float closestDistance = float.MaxValue;

            for (int i = 0; i < hitCount; i++)
            {
                Collider candidate = GroundHits[i].collider;
                if (!candidate) continue;
                Transform hitTransform = candidate.transform;
                if (hitTransform == selfFilter || hitTransform.IsChildOf(selfFilter)) continue;

                float hitDist = GroundHits[i].distance;
                if (hitDist < closestDistance)
                {
                    closestDistance = hitDist;
                    closest = candidate;
                }
            }

            if (!closest) return FootstepSurface.Indoor;
            return ClassifyCollider(closest);
        }

        private static FootstepSurface ClassifyCollider(Collider collider)
        {
            int id = collider.GetInstanceID();
            if (SurfaceCache.TryGetValue(id, out FootstepSurface cached))
                return cached;

            FootstepSurface surface = FootstepSurface.Indoor;

            Transform current = collider.transform;
            while (current != null)
            {
                if (string.Equals(current.name, "Environment_Root", StringComparison.OrdinalIgnoreCase))
                {
                    surface = FootstepSurface.Outdoor;
                    break;
                }
                current = current.parent;
            }

            if (surface == FootstepSurface.Indoor && ContainsAnyKeyword(collider.name, OutdoorNameKeywords))
            {
                surface = FootstepSurface.Outdoor;
            }

            if (surface == FootstepSurface.Indoor)
            {
                Renderer renderer = collider.GetComponent<Renderer>();
                if (renderer != null && renderer.sharedMaterial != null &&
                    ContainsAnyKeyword(renderer.sharedMaterial.name, OutdoorMaterialKeywords))
                {
                    surface = FootstepSurface.Outdoor;
                }
            }

            SurfaceCache[id] = surface;
            return surface;
        }

        private static bool ContainsAnyKeyword(string value, string[] keywords)
        {
            if (string.IsNullOrEmpty(value)) return false;
            for (int i = 0; i < keywords.Length; i++)
            {
                if (value.IndexOf(keywords[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private AudioClip SelectClip(FootstepSurface surface)
        {
            AudioClip[] clips = surface == FootstepSurface.Outdoor ? profile.outdoorClips : profile.indoorClips;
            if (clips == null || clips.Length == 0) return null;
            if (clips.Length == 1) return clips[0];

            int lastIndex = surface == FootstepSurface.Outdoor ? _lastOutdoorIndex : _lastIndoorIndex;
            int pick;
            if (lastIndex >= 0 && lastIndex < clips.Length)
            {
                pick = (int)(NextUInt() % (uint)(clips.Length - 1));
                if (pick >= lastIndex) pick++;
            }
            else
            {
                pick = (int)(NextUInt() % (uint)clips.Length);
            }

            if (surface == FootstepSurface.Outdoor)
                _lastOutdoorIndex = pick;
            else
                _lastIndoorIndex = pick;

            if (clips[pick] != null) return clips[pick];

            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null) return clips[i];
            }

            return null;
        }
    }
}
