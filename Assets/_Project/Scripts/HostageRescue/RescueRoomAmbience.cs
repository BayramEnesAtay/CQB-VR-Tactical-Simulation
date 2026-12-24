using System;
using FloorPlan3D;
using UnityEngine;

namespace CQB.Rescue
{
    [DisallowMultipleComponent]
    public sealed class RescueRoomAmbience : MonoBehaviour
    {
        private const string OutdoorSourceName = "OutdoorAmbience";
        private const string IndoorSourceName = "IndoorAmbience";
        private const float DefaultWallHeight = 2.8f;
        private const float VerticalMargin = 0.5f;
        private const float MinVolumeThreshold = 0.0005f;

        public FloorPlanGenerator floorPlan;
        public SceneTargetProvider targetProvider;
        public AudioSource outdoorSource;
        public AudioSource indoorSource;
        public RescueAmbienceProfile profile;

        public bool IsIndoors { get; private set; }
        public string CurrentRoomId { get; private set; }
        public float IndoorBlend { get; private set; }
        public int CachedIndoorRoomCount => _rooms != null ? _rooms.Length : 0;
        public int ActiveAmbientSourceCount =>
            (outdoorSource && outdoorSource.isPlaying ? 1 : 0) +
            (indoorSource && indoorSource.isPlaying ? 1 : 0);

        private struct RoomBounds
        {
            public Room room;
            public float minX;
            public float maxX;
            public float minZ;
            public float maxZ;
        }

        private RoomBounds[] _rooms;
        private float _wallHeight = DefaultWallHeight;
        private float _targetBlend;
        private float _nextPollAt;

        private void Awake()
        {
            if (!floorPlan) floorPlan = FindFirstObjectByType<FloorPlanGenerator>();
            if (!targetProvider) targetProvider = FindFirstObjectByType<SceneTargetProvider>(FindObjectsInactive.Include);

            if (!outdoorSource)
            {
                Transform t = transform.Find(OutdoorSourceName);
                if (t) outdoorSource = t.GetComponent<AudioSource>();
            }

            if (!indoorSource)
            {
                Transform t = transform.Find(IndoorSourceName);
                if (t) indoorSource = t.GetComponent<AudioSource>();
            }

            ApplySourceSettings();
            RefreshRoomCache();
        }

        private void OnEnable()
        {
            ApplySourceSettings();
            if (_rooms == null || _rooms.Length == 0)
                RefreshRoomCache();

            if (TryGetListenerPosition(out Vector3 pos))
            {
                bool indoors = TryFindRoomAtWorldPosition(pos, out string roomId);
                IsIndoors = indoors;
                CurrentRoomId = roomId;
            }
            else
            {
                IsIndoors = false;
                CurrentRoomId = null;
            }

            _targetBlend = IsIndoors ? 1f : 0f;
            IndoorBlend = _targetBlend;
            ApplyBlendVolumes();

            float interval = profile ? Mathf.Max(0.05f, profile.pollInterval) : 0.12f;
            _nextPollAt = Time.time + interval;
        }

        private void OnDisable()
        {
            if (outdoorSource) outdoorSource.Stop();
            if (indoorSource) indoorSource.Stop();
        }

        private void Update()
        {
            if (!profile) return;

            if (Time.time >= _nextPollAt)
            {
                _nextPollAt = Time.time + Mathf.Max(0.05f, profile.pollInterval);
                if (TryGetListenerPosition(out Vector3 pos))
                {
                    bool indoors = TryFindRoomAtWorldPosition(pos, out string roomId);
                    IsIndoors = indoors;
                    CurrentRoomId = roomId;
                    _targetBlend = indoors ? 1f : 0f;
                }
            }

            if (!Mathf.Approximately(IndoorBlend, _targetBlend))
            {
                float step = Time.deltaTime / Mathf.Max(0.05f, profile.crossfadeSeconds);
                IndoorBlend = Mathf.MoveTowards(IndoorBlend, _targetBlend, step);
                ApplyBlendVolumes();
            }
        }

        public void RefreshRoomCache()
        {
            if (!floorPlan) floorPlan = FindFirstObjectByType<FloorPlanGenerator>();

            FloorPlanScene sceneData = floorPlan ? floorPlan.lastLoadedScene : null;
            if ((sceneData == null || sceneData.rooms == null || sceneData.rooms.Length == 0) &&
                floorPlan && floorPlan.sceneJson && !string.IsNullOrEmpty(floorPlan.sceneJson.text))
            {
                sceneData = JsonUtility.FromJson<FloorPlanScene>(floorPlan.sceneJson.text);
            }

            _wallHeight = sceneData?.settings != null && sceneData.settings.wallHeight > 0f
                ? sceneData.settings.wallHeight
                : DefaultWallHeight;

            if (sceneData == null || sceneData.rooms == null || sceneData.rooms.Length == 0)
            {
                _rooms = Array.Empty<RoomBounds>();
                return;
            }

            Room[] sourceRooms = sceneData.rooms;
            int validCount = 0;
            for (int i = 0; i < sourceRooms.Length; i++)
            {
                if (IsIndoorRoom(sourceRooms[i]))
                    validCount++;
            }

            if (validCount == 0)
            {
                _rooms = Array.Empty<RoomBounds>();
                return;
            }

            var cached = new RoomBounds[validCount];
            int writeIndex = 0;
            for (int i = 0; i < sourceRooms.Length; i++)
            {
                Room r = sourceRooms[i];
                if (!IsIndoorRoom(r)) continue;

                float minX = float.PositiveInfinity;
                float maxX = float.NegativeInfinity;
                float minZ = float.PositiveInfinity;
                float maxZ = float.NegativeInfinity;

                Vec2[] poly = r.polygon;
                for (int p = 0; p < poly.Length; p++)
                {
                    Vec2 pt = poly[p];
                    if (pt == null) continue;
                    if (pt.x < minX) minX = pt.x;
                    if (pt.x > maxX) maxX = pt.x;
                    if (pt.z < minZ) minZ = pt.z;
                    if (pt.z > maxZ) maxZ = pt.z;
                }

                cached[writeIndex++] = new RoomBounds
                {
                    room = r,
                    minX = minX,
                    maxX = maxX,
                    minZ = minZ,
                    maxZ = maxZ
                };
            }

            _rooms = cached;
        }

        public void ApplySourceSettings()
        {
            int sourcePriority = profile ? profile.priority : 220;
            ConfigureSource(outdoorSource, profile ? profile.outdoorClip : null, sourcePriority);
            ConfigureSource(indoorSource, profile ? profile.indoorClip : null, sourcePriority);
        }

        public bool TryFindRoomAtWorldPosition(Vector3 worldPos, out string roomId)
        {
            roomId = null;
            if (!floorPlan || _rooms == null || _rooms.Length == 0)
                return false;

            Vector3 local = floorPlan.transform.InverseTransformPoint(worldPos);
            if (local.y < -VerticalMargin || local.y > _wallHeight + VerticalMargin)
                return false;

            float x = local.x;
            float z = local.z;

            for (int i = 0; i < _rooms.Length; i++)
            {
                ref readonly RoomBounds bounds = ref _rooms[i];
                if (x < bounds.minX || x > bounds.maxX || z < bounds.minZ || z > bounds.maxZ)
                    continue;

                Room room = bounds.room;
                if (!Inside(room.polygon, x, z))
                    continue;

                bool inHole = false;
                Ring[] holes = room.holes;
                if (holes != null)
                {
                    for (int h = 0; h < holes.Length; h++)
                    {
                        Ring hole = holes[h];
                        if (hole != null && Inside(hole.points, x, z))
                        {
                            inHole = true;
                            break;
                        }
                    }
                }

                if (!inHole)
                {
                    roomId = room.id;
                    return true;
                }
            }

            return false;
        }

        private void ApplyBlendVolumes()
        {
            if (!profile) return;

            float inVol = profile.indoorVolume * IndoorBlend;
            float outVol = profile.outdoorVolume * Mathf.Lerp(1f, profile.outdoorBleedWhenIndoors, IndoorBlend);

            ApplySourceVolume(indoorSource, profile.indoorClip, inVol);
            ApplySourceVolume(outdoorSource, profile.outdoorClip, outVol);
        }

        private static void ApplySourceVolume(AudioSource src, AudioClip clip, float vol)
        {
            if (!src || !clip) return;

            if (vol <= MinVolumeThreshold)
            {
                src.volume = 0f;
                if (src.isPlaying) src.Pause();
            }
            else
            {
                if (src.clip != clip) src.clip = clip;
                src.volume = vol;
                if (!src.isPlaying) src.Play();
            }
        }

        private bool TryGetListenerPosition(out Vector3 pos)
        {
            pos = default;
            return targetProvider != null && targetProvider.TryGetTarget(gameObject.scene, out _, out pos);
        }

        private static void ConfigureSource(AudioSource src, AudioClip clip, int sourcePriority)
        {
            if (!src) return;
            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = 0f;
            src.dopplerLevel = 0f;
            src.spread = 0f;
            src.priority = sourcePriority;
            src.clip = clip;
        }

        private static bool IsIndoorRoom(Room r)
        {
            return r != null &&
                   r.polygon != null &&
                   r.polygon.Length >= 3 &&
                   r.classId != 1 &&
                   !string.Equals(r.className, "Outdoor", StringComparison.OrdinalIgnoreCase);
        }

        private static bool Inside(Vec2[] polygon, float x, float z)
        {
            if (polygon == null || polygon.Length < 3) return false;
            bool inside = false;
            for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
            {
                Vec2 a = polygon[i];
                Vec2 b = polygon[j];
                if (a == null || b == null) continue;
                if ((a.z > z) != (b.z > z) && x < (b.x - a.x) * (z - a.z) / (b.z - a.z) + a.x)
                    inside = !inside;
            }
            return inside;
        }
    }
}
