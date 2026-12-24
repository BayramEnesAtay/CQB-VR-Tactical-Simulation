using System;
using System.Collections.Generic;
using System.Linq;
using FloorPlan3D;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace CQB.Editor
{
    [InitializeOnLoad]
    internal static class RescueHouseLighting
    {
        const string ScenePath = "Assets/_Project/Scenes/RescueEquipment.unity";
        const string GroupName = "House Lighting";
        const int MaxProbes = 96;
        const string SettingsPath = "Assets/_Project/HostageRescue/RescueLighting.lighting";
        static int pendingRoot;

        static RescueHouseLighting() => EditorSceneManager.sceneSaved += OnSaved;

        [MenuItem("Tools/CQB VR/İç aydınlatmayı hazırla")]
        static void PrepareCurrent()
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath || EditorApplication.isPlayingOrWillChangePlaymode || Lightmapping.isRunning)
                throw new InvalidOperationException("RescueEquipment sahnesini Edit Mode'da aç ve mevcut hesaplamanın bitmesini bekle.");
            var root = scene.GetRootGameObjects().Single(o => o.name == "FloorPlan_Root").GetComponent<FloorPlanGenerator>();
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            try
            {
                Configure(root);
                Queue(root);
                Undo.CollapseUndoOperations(group);
                EditorSceneManager.MarkSceneDirty(scene);
                Debug.Log("İç aydınlatma hazır. Sahneyi kaydettiğinde ışık hesaplaması başlayacak.");
            }
            catch
            {
                Undo.RevertAllDownToGroup(group);
                throw;
            }
        }

        internal static void Queue(FloorPlanGenerator root)
        {
            if (Application.isBatchMode) return;
            SetLightingSettings();
            pendingRoot = root.GetInstanceID();
        }

        internal static void SetLightingSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<LightingSettings>(SettingsPath);
            if (!settings)
            {
                settings = new LightingSettings
                {
                    bakedGI = true,
                    realtimeGI = false,
                    lightmapResolution = 8f,
                    lightmapMaxSize = 1024,
                    lightmapper = LightingSettings.Lightmapper.ProgressiveCPU,
                    directSampleCount = 16,
                    indirectSampleCount = 32,
                    environmentSampleCount = 32,
                    maxBounces = 2,
                    directionalityMode = LightmapsMode.NonDirectional
                };
                AssetDatabase.CreateAsset(settings, SettingsPath);
            }
            Lightmapping.lightingSettings = settings;
        }

        static void OnSaved(Scene scene)
        {
            if (scene.path != ScenePath || pendingRoot == 0) return;
            var root = EditorUtility.InstanceIDToObject(pendingRoot) as FloorPlanGenerator;
            pendingRoot = 0;
            if (!root || !root.transform.Find(GroupName) || root.gameObject.scene != scene) return;
            EditorApplication.delayCall += () =>
            {
                if (!root || scene != SceneManager.GetActiveScene() || EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (Lightmapping.isRunning || !Lightmapping.BakeAsync())
                    Debug.LogError("Aydınlatma başlatılamadı. Lighting penceresinden Generate Lighting çalıştır.");
            };
        }

        internal static void Configure(FloorPlanGenerator generator)
        {
            var plan = generator.lastLoadedScene;
            var rooms = RescuePlanRepair.Rooms(plan).Where(room => room.area >= 0.36f).ToArray();
            var root = generator.transform;
            var previous = root.Find(GroupName);
            if (previous) Undo.DestroyObjectImmediate(previous.gameObject);
            var group = new GameObject(GroupName);
            Undo.RegisterCreatedObjectUndo(group, "İç aydınlatma");
            group.transform.SetParent(root, false);
            var probes = new List<Vector3>();
            var ceiling = plan.settings?.wallHeight ?? 2.8f;
            Physics.SyncTransforms();
            foreach (var room in rooms)
            {
                if (room.polygon == null || room.polygon.Length < 3 || room.center == null)
                    throw new InvalidOperationException(room.id + " oda sınırı eksik.");
                var bounds = new Bounds(room.polygon[0].ToVector3(), Vector3.zero);
                foreach (var point in room.polygon) bounds.Encapsulate(point.ToVector3());
                float height = Mathf.Min(ceiling - 0.3f, 2.45f);
                bool Valid(Vector3 point) => RescuePlanRepair.Contains(room, point) &&
                    !Physics.CheckSphere(root.TransformPoint(point), 0.18f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                var center = FindCenter(room.center.ToVector3(height), bounds, Valid);
                var light = new GameObject("Baked " + room.id).AddComponent<Light>();
                light.transform.SetParent(group.transform, false);
                light.transform.localPosition = center;
                light.type = LightType.Point;
                light.lightmapBakeType = LightmapBakeType.Baked;
                light.shadows = LightShadows.None;
                light.color = new Color(1f, 0.88f, 0.74f);
                light.range = Mathf.Clamp(Mathf.Sqrt(room.area) * 1.35f, 3f, 8f);
                light.intensity = Mathf.Clamp(1.3f + room.area * 0.045f, 1.4f, 3.5f);
                AddProbe(probes, root, new Vector3(center.x, 0.65f, center.z));
                AddProbe(probes, root, new Vector3(center.x, 1.55f, center.z));
                foreach (var direction in new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left })
                {
                    var point = new Vector3(center.x, 1.35f, center.z) + direction * Mathf.Min(1.6f, Mathf.Sqrt(room.area) * 0.32f);
                    if (RescuePlanRepair.Contains(room, point)) AddProbe(probes, root, point);
                }
            }
            foreach (var door in plan.openings.Where(o => o.kind == "door"))
            {
                var normal = Vector3.Cross(Vector3.up, RescuePlanRepair.Axis(door.rotationY));
                foreach (float side in new[] { -1f, 1f })
                    AddProbe(probes, root, door.center.ToVector3(1.4f) + normal * side * 0.65f);
            }
            group.AddComponent<LightProbeGroup>().probePositions = probes.ToArray();
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
            {
                var filter = renderer.GetComponent<MeshFilter>();
                if (!filter || !filter.sharedMesh) continue;
                var mesh = filter.sharedMesh;
                if (!mesh.HasVertexAttribute(VertexAttribute.TexCoord1))
                {
                    var copy = Object.Instantiate(mesh);
                    copy.name = mesh.name + " GI";
                    Undo.RegisterCreatedObjectUndo(copy, "Lightmap UV");
                    if (!Unwrapping.GenerateSecondaryUVSet(copy))
                        throw new InvalidOperationException(renderer.name + " ışık UV üretimi başarısız.");
                    Undo.RecordObject(filter, "Lightmap UV");
                    filter.sharedMesh = copy;
                }
                Undo.RecordObject(renderer.gameObject, "Contribute GI");
                Undo.RecordObject(renderer, "Lightmaps");
                GameObjectUtility.SetStaticEditorFlags(renderer.gameObject,
                    GameObjectUtility.GetStaticEditorFlags(renderer.gameObject) | StaticEditorFlags.ContributeGI);
                renderer.receiveGI = ReceiveGI.Lightmaps;
            }
            Debug.Log($"LIGHTING prepared rooms={rooms.Length} probes={probes.Count}");
        }

        static void AddProbe(List<Vector3> probes, Transform root, Vector3 point)
        {
            if (probes.Count >= MaxProbes || probes.Any(p => (p - point).sqrMagnitude < 0.09f)) return;
            if (!Physics.CheckSphere(root.TransformPoint(point), 0.15f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                probes.Add(point);
        }

        static Vector3 FindCenter(Vector3 center, Bounds bounds, Func<Vector3, bool> valid)
        {
            if (valid(center)) return center;
            const int steps = 16;
            Vector3? best = null;
            float bestDistance = float.PositiveInfinity;
            for (int x = 0; x < steps; x++)
            for (int z = 0; z < steps; z++)
            {
                var point = new Vector3(Mathf.Lerp(bounds.min.x, bounds.max.x, (x + 0.5f) / steps),
                    center.y, Mathf.Lerp(bounds.min.z, bounds.max.z, (z + 0.5f) / steps));
                float distance = (point - center).sqrMagnitude;
                if (distance >= bestDistance || !valid(point)) continue;
                best = point;
                bestDistance = distance;
            }
            return best ?? throw new InvalidOperationException("Oda içinde güvenli ışık konumu bulunamadı.");
        }
    }
}
