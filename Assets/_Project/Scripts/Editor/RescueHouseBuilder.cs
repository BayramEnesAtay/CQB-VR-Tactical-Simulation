using System;
using System.Collections.Generic;
using System.Linq;
using CQB.Rescue;
using FloorPlan3D;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace CQB.Editor
{
    internal static class RescueHouseBuilder
    {
        static readonly Vector3 Offset = Vector3.right * 300f;
        const string ScenePath = "Assets/_Project/Scenes/RescueEquipment.unity";

        internal static void Apply(TextAsset source, FloorPlanScene plan, string entranceId)
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (scene.path != ScenePath || EditorApplication.isPlayingOrWillChangePlaymode || Lightmapping.isRunning)
                throw new InvalidOperationException("Edit Mode'da RescueEquipment sahnesini aç.");
            RescuePlanRepair.Validate(plan);
            var roots = scene.GetRootGameObjects();
            GameObject Root(string name) => roots.Single(o => o.name == name);
            var old = Root("FloorPlan_Root").GetComponent<FloorPlanGenerator>();
            var oldDoors = Root("Doors_Root");
            var oldPoints = Root("Scenario Points");
            var environment = Root("Environment_Root");
            var furniture = Root("Furniture_Root");
            var layout = roots.SelectMany(o => o.GetComponentsInChildren<ScenarioLayout>(true)).Single();
            var mission = layout.GetComponent<MissionController>();
            var surface = Root("RescueNavigation").GetComponent<NavMeshSurface>();
            var template = oldDoors.GetComponentsInChildren<RescueDoor>().First();
            var doors = plan.openings.Where(d => d.kind == "door").ToArray();
            var entry = doors.Single(d => d.id == entranceId);
            var rooms = RescuePlanRepair.Rooms(plan);
            var narrow = doors.FirstOrDefault(d => d.width < RescuePlanRepair.MinimumWidth - 0.00001f);
            if (narrow != null) throw new InvalidOperationException(narrow.id + " dar. Önce düzeltmeyi uygula.");
            var inside = RescuePlanRepair.Side(rooms, entry, 1);
            if ((inside == null) == (RescuePlanRepair.Side(rooms, entry, -1) == null))
                throw new InvalidOperationException("Ana girişin bir tarafı evin dışında olmalı.");

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Evi Yenile");
            NavMeshData data = null;
            NavMeshDataInstance instance = default;
            string asset = null;
            var transient = new TextAsset(JsonUtility.ToJson(plan));
            try
            {
                var stage = NewRoot("Yeni ev");
                var generator = stage.AddComponent<FloorPlanGenerator>();
                generator.wallMaterial = old.wallMaterial;
                generator.floorMaterial = old.floorMaterial;
                generator.railingMaterial = old.railingMaterial;
                generator.wallTileSizeMeters = old.wallTileSizeMeters;
                generator.floorTileSizeMeters = old.floorTileSizeMeters;
                generator.sceneJson = transient;
                var inward = Vector3.Cross(Vector3.up, RescuePlanRepair.Axis(entry.rotationY)) * (inside == null ? -1 : 1);
                stage.transform.rotation = Quaternion.Euler(0, -Mathf.Atan2(inward.x, inward.z) * Mathf.Rad2Deg, 0);
                stage.transform.position = Offset + new Vector3(0, 0, -6.7f) - stage.transform.rotation * entry.center.ToVector3();
                generator.BuildScene();
                if (generator.lastLoadedScene == null) throw new InvalidOperationException("Geometri üretilemedi.");
                generator.sceneJson = source;
                generator.rescueSourceHash = Hash128.Compute(source.text).ToString();
                BridgeEntrance(stage, environment, entry);
                var doorRoot = NewRoot("Yeni kapılar");
                doorRoot.transform.position = Offset;
                Physics.SyncTransforms();
                foreach (var door in doors) CreateDoor(template, doorRoot.transform, stage.transform, door);
                // Validate the open route. Moving leaves carve the baked mesh only during gameplay.
                doorRoot.SetActive(false);
                Physics.SyncTransforms();
                var zone = mission.zone.transform.position + Offset;
                zone.y = 0;
                data = Bake(stage, environment, null);
                instance = NavMesh.AddNavMeshData(data, Offset, Quaternion.identity);
                if (!instance.valid) throw new InvalidOperationException("NavMesh oluşturulamadı.");
                var routesToExit = ExitPaths(stage.transform, rooms, zone);
                instance.Remove();
                Object.DestroyImmediate(data);
                var furnishings = StageFurniture(furniture, stage.transform, rooms, doors, routesToExit);
                data = Bake(stage, environment, furnishings);
                instance = NavMesh.AddNavMeshData(data, Offset, Quaternion.identity);
                if (!instance.valid) throw new InvalidOperationException("Mobilyalı NavMesh oluşturulamadı.");
                var start = mission.player.transform.position + Offset;
                if (!PathExists(start, zone) || !PathExists(zone, Offset + new Vector3(0, 0, -6.7f)))
                    throw new InvalidOperationException("Oyuncu, giriş ve tahliye bölgesi arasında yol bulunamadı.");
                var points = FindPoints(stage.transform, rooms, doors, zone);
                var pointRoot = NewRoot("Yeni senaryo noktaları");
                pointRoot.transform.position = Offset;
                var locations = points.Select((p, i) => Point(pointRoot.transform, "P" + (i + 1), p)).ToArray();
                var routes = new List<ScenarioLayout.Route>();
                foreach (var p in locations)
                {
                    var next = locations.Where(q => q != p && Vector3.Distance(p.position, q.position) >= 1.2f &&
                        !NavMesh.Raycast(p.position, q.position, out _, NavMesh.AllAreas))
                        .OrderBy(q => (q.position - p.position).sqrMagnitude).FirstOrDefault();
                    if (next) routes.Add(new ScenarioLayout.Route { start = p, patrol = next });
                }
                var route = routes.FirstOrDefault(r => locations.Any(p => Separate(p, r)));
                if (route == null) throw new InvalidOperationException("Rehine ve NPC için ayrı, geçerli noktalar bulunamadı.");
                var hostage = locations.First(p => Separate(p, route));
                RescueHouseLighting.Configure(generator);
                instance.Remove();
                doorRoot.SetActive(true);
                asset = AssetDatabase.GenerateUniqueAssetPath("Assets/_Project/HostageRescue/GeneratedHouseNav.asset");
                AssetDatabase.CreateAsset(data, asset);
                Undo.RecordObject(surface, "NavMesh");
                surface.RemoveData();
                surface.navMeshData = data;
                surface.AddData();
                Replace(old.gameObject, stage);
                var ambience = roots.Where(o => o != null).SelectMany(o => o.GetComponentsInChildren<RescueRoomAmbience>(true)).FirstOrDefault();
                if (ambience != null)
                {
                    Undo.RecordObject(ambience, "Ortam");
                    ambience.floorPlan = generator;
                    EditorUtility.SetDirty(ambience);
                }
                Replace(furniture, furnishings);
                Replace(oldDoors, doorRoot);
                Replace(oldPoints, pointRoot);
                Undo.RecordObject(layout, "Senaryo");
                // Bound the runtime combination count for Quest.
                layout.hostageStarts = locations.OrderByDescending(p => p == hostage).Take(5).ToArray();
                layout.routes = routes.OrderByDescending(r => r == route).Take(7).ToArray();
                Move(mission.zone.hostage.transform, hostage.position);
                Move(layout.primary.transform, route.start.position);
                Move(layout.primary.marker, route.patrol.position);
                Move(layout.optional.transform, route.start.position);
                Move(layout.optional.marker, route.patrol.position);
                RescueHouseLighting.Queue(generator);
                EditorSceneManager.MarkSceneDirty(scene);
                Undo.CollapseUndoOperations(group);
            }
            catch
            {
                if (instance.valid) instance.Remove();
                Undo.RevertAllDownToGroup(group);
                surface.RemoveData();
                surface.AddData();
                if (asset != null && AssetDatabase.LoadAssetAtPath<NavMeshData>(asset) == data) AssetDatabase.DeleteAsset(asset);
                else if (data && !AssetDatabase.Contains(data)) Object.DestroyImmediate(data);
                throw;
            }
            finally { Object.DestroyImmediate(transient); }
        }

        static GameObject NewRoot(string name)
        {
            var root = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(root, name);
            return root;
        }

        static void Replace(GameObject old, GameObject replacement)
        {
            replacement.name = old.name;
            replacement.transform.position -= Offset;
            Undo.DestroyObjectImmediate(old);
        }

        static void Move(Transform target, Vector3 position)
        {
            Undo.RecordObject(target, "Yerleşim");
            target.position = position;
            PrefabUtility.RecordPrefabInstancePropertyModifications(target);
        }

        static Transform Point(Transform root, string name, Vector3 position)
        {
            var point = new GameObject(name).transform;
            point.SetParent(root);
            point.position = position;
            return point;
        }

        static bool Separate(Transform point, ScenarioLayout.Route route) =>
            Vector3.Distance(point.position, route.start.position) >= 1.2f &&
            Vector3.Distance(point.position, route.patrol.position) >= 1.2f;

        static void CreateDoor(RescueDoor template, Transform parent, Transform stage, Opening opening)
        {
            var door = Object.Instantiate(template, parent);
            door.name = opening.id;
            var axis = stage.TransformDirection(RescuePlanRepair.Axis(opening.rotationY));
            float width = opening.width - 0.035f;
            var leaf = door.leaf.transform;
            float originalWidth = leaf.localScale.x * door.leaf.size.x;
            door.transform.localScale = new Vector3(width / originalWidth, opening.height / 2.296f, 1f);
            door.gameObject.SetActive(false);
            var center = stage.TransformPoint(opening.center.ToVector3());
            var rotation = stage.rotation * Quaternion.Euler(0, opening.rotationY, 0);
            foreach (float hinge in new[] { 1f, -1f })
            foreach (float swing in new[] { -90f, 90f })
            {
                var pivot = center - axis * (width * hinge / 2f);
                var closed = rotation * Quaternion.Euler(0, hinge < 0 ? 180f : 0f, 0);
                bool clear = true;
                for (int step = 0; step <= 12; step++)
                {
                    var pose = closed * Quaternion.Euler(0, swing * step / 12f, 0);
                    var mid = pivot + pose * Vector3.right * (width / 2f) + Vector3.up * (opening.height / 2f);
                    // The jamb can overlap the hinge end while the leaf rotates.
                    mid += pose * Vector3.right * 0.055f;
                    var half = new Vector3(width / 2f - 0.07f, opening.height / 2f - 0.05f, 0.018f);
                    if (!Physics.CheckBox(mid, half, pose, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    clear = false;
                    break;
                }
                if (!clear) continue;
                door.transform.SetPositionAndRotation(pivot, closed);
                door.openAngle = swing;
                door.gameObject.SetActive(true);
                Physics.SyncTransforms();
                return;
            }
            throw new InvalidOperationException(opening.id + " için çarpışmasız kapı açılış yönü bulunamadı.");
        }

        static NavMeshData Bake(GameObject stage, GameObject environment, GameObject furniture)
        {
            var sources = new List<NavMeshBuildSource>();
            foreach (var root in new[] { stage, environment, furniture })
            {
                if (!root) continue;
                var batch = new List<NavMeshBuildSource>();
                NavMeshBuilder.CollectSources(root.transform, ~0, NavMeshCollectGeometry.PhysicsColliders, 0,
                    new List<NavMeshBuildMarkup>(), batch);
                foreach (var item in batch)
                {
                    var source = item;
                    if (root == environment && source.component && source.component.transform.IsChildOf(environment.transform.Find("House trim Collision"))) continue;
                    if (root != environment) source.transform = Matrix4x4.Translate(-Offset) * source.transform;
                    sources.Add(source);
                }
            }
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = 0.28f;
            settings.agentHeight = 1.75f;
            settings.agentClimb = 0.2f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = 0.07f;
            return NavMeshBuilder.BuildNavMeshData(settings, sources, new Bounds(Vector3.zero, new Vector3(80, 10, 80)),
                Vector3.zero, Quaternion.identity);
        }

        static void BridgeEntrance(GameObject stage, GameObject environment, Opening entry)
        {
            var ground = environment.transform.Find("Garden Collision").GetComponents<BoxCollider>()
                .Where(c => c.bounds.size.y < 0.3f && c.bounds.max.z < 0 && c.bounds.min.x < 0 && c.bounds.max.x > 0)
                .OrderByDescending(c => c.bounds.max.z).First().bounds;
            var floor = stage.GetComponentsInChildren<BoxCollider>().Single(c => c.name == "Building_Floor_Slab").bounds;
            float gap = floor.min.z - ground.max.z;
            if (gap <= 0.001f) return;
            var path = GameObject.CreatePrimitive(PrimitiveType.Cube);
            path.name = "Entrance walkway";
            path.transform.SetParent(stage.transform);
            path.transform.SetPositionAndRotation(Offset + new Vector3(0, -0.05f, ground.max.z + gap / 2f), Quaternion.identity);
            path.transform.localScale = new Vector3(Mathf.Max(1.6f, entry.width + 0.6f), 0.1f, gap + 0.08f);
            path.GetComponent<Renderer>().sharedMaterial = stage.GetComponent<FloorPlanGenerator>().floorMaterial;
            Undo.RegisterCreatedObjectUndo(path, "Giriş bağlantısı");
        }

        static bool PathExists(Vector3 from, Vector3 to)
        {
            var path = new NavMeshPath();
            return NavMesh.SamplePosition(from, out var a, 0.45f, NavMesh.AllAreas) &&
                NavMesh.SamplePosition(to, out var b, 0.45f, NavMesh.AllAreas) &&
                NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path) &&
                path.status == NavMeshPathStatus.PathComplete;
        }

        static List<Vector3> FindPoints(Transform stage, Room[] rooms, Opening[] doors, Vector3 zone)
        {
            var points = new List<Vector3>();
            foreach (var room in rooms.Where(r => r.area >= 0.36f))
            {
                int before = points.Count;
                bool connected = false;
                var center = room.center.ToVector3();
                for (int i = 0; i < 65 && points.Count - before < 3; i++)
                {
                    var local = center + (i == 0 ? Vector3.zero : Quaternion.Euler(0, i * 45, 0) * Vector3.forward * (0.65f * (1 + (i - 1) / 8)));
                    if (!RescuePlanRepair.Contains(room, local) || !NavMesh.SamplePosition(stage.TransformPoint(local), out var hit, 0.35f, NavMesh.AllAreas)) continue;
                    var p = hit.position;
                    if (!RescuePlanRepair.Contains(room, stage.InverseTransformPoint(p)) || !PathExists(p, zone)) continue;
                    connected = true;
                    if (
                        doors.Any(d => Vector3.Distance(stage.TransformPoint(d.center.ToVector3()), p) < 1.5f) ||
                        points.Any(q => Vector3.Distance(q, p) < 1.2f) ||
                        Physics.CheckCapsule(p + Vector3.up * 0.35f, p + Vector3.up * 1.47f, 0.28f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    points.Add(p);
                }
                if (!connected) throw new InvalidOperationException(room.id + " tahliye bölgesine bağlı değil.");
            }
            return points;
        }

        static List<Vector3[]> ExitPaths(Transform stage, Room[] rooms, Vector3 zone)
        {
            var paths = new List<Vector3[]>();
            foreach (var room in rooms.Where(r => r.area >= 0.36f))
            {
                var path = new NavMeshPath();
                if (!NavMesh.SamplePosition(stage.TransformPoint(room.center.ToVector3()), out var start, 0.45f, NavMesh.AllAreas))
                    throw new InvalidOperationException(room.id + " merkezinde yürünebilir zemin yok.");
                if (!NavMesh.SamplePosition(zone, out var exit, 0.45f, NavMesh.AllAreas) ||
                    !NavMesh.CalculatePath(start.position, exit.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
                    throw new InvalidOperationException($"{room.id} için açık tahliye yolu yok. Son nokta {path.corners.LastOrDefault() - Offset}");
                paths.Add(path.corners);
            }
            return paths;
        }

        static bool BlocksPath(Vector3 center, Vector3 half, List<Vector3[]> paths)
        {
            var bounds = new Bounds(center, new Vector3(half.x * 2f + 0.8f, 10f, half.z * 2f + 0.8f));
            foreach (var path in paths)
            {
                for (int i = 1; i < path.Length; i++)
                {
                    var delta = path[i] - path[i - 1];
                    if (bounds.IntersectRay(new Ray(path[i - 1], delta), out float distance) && distance <= delta.magnitude)
                        return true;
                }
            }
            return false;
        }

        static GameObject StageFurniture(GameObject old, Transform stage, Room[] rooms, Opening[] doors, List<Vector3[]> paths)
        {
            var root = NewRoot("Yeni mobilyalar");
            root.transform.position = Offset;
            foreach (var item in old.transform.Cast<Transform>().Where(t => t.name != GeneratedFurniture)
                .OrderByDescending(t => t.GetComponentsInChildren<Renderer>().Sum(r => r.bounds.size.x * r.bounds.size.z)))
            {
                var colliders = item.GetComponentsInChildren<Collider>();
                var renderers = item.GetComponentsInChildren<Renderer>();
                if (colliders.Length == 0 && renderers.Length == 0) throw new InvalidOperationException(item.name + " için ölçü eksik.");
                var bounds = colliders.Length > 0 ? colliders[0].bounds : renderers[0].bounds;
                foreach (var collider in colliders) bounds.Encapsulate(collider.bounds);
                foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                bool rug = item.name == "Rug";
                var half = bounds.extents;
                half.y = rug ? 0.005f : Mathf.Max(0.05f, half.y - 0.05f);
                var initial = bounds.center + Offset;
                if (rug) initial.y = 0.025f;
                else initial.y = Mathf.Max(initial.y, half.y + 0.03f);
                bool Fits(Vector3 center)
                {
                    var local = stage.InverseTransformPoint(center);
                    var room = rooms.FirstOrDefault(r => RescuePlanRepair.Contains(r, local));
                    if (room == null || !rug && doors.Any(d => Vector3.Distance(stage.TransformPoint(d.center.ToVector3()), center)
                        < 1.15f + Mathf.Max(half.x, half.z))) return false;
                    if (!rug && BlocksPath(center, half, paths)) return false;
                    return !Physics.CheckBox(center, half, Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                }
                var position = initial;
                if (!Fits(position))
                {
                    bool placed = false;
                    foreach (var room in rooms.OrderByDescending(r => r.area))
                    {
                        var center = stage.TransformPoint(room.center.ToVector3());
                        center.y = initial.y;
                        for (int i = 0; i < 320; i++)
                        {
                            position = center + Quaternion.Euler(0, i * 22.5f, 0) * Vector3.forward * (0.35f * (i / 16));
                            if (!Fits(position)) continue;
                            placed = true;
                            break;
                        }
                        if (placed) break;
                    }
                    if (!placed) throw new InvalidOperationException(item.name + " için güvenli yer bulunamadı. Ölçü " + bounds.size);
                }
                var copy = Object.Instantiate(item.gameObject, root.transform);
                copy.name = item.name;
                copy.transform.position = item.position + (position - bounds.center);
                if (colliders.Length == 0 && !rug)
                {
                    foreach (var mesh in copy.GetComponentsInChildren<MeshFilter>())
                    {
                        var box = mesh.gameObject.AddComponent<BoxCollider>();
                        box.center = mesh.sharedMesh.bounds.center;
                        box.size = mesh.sharedMesh.bounds.size;
                    }
                }
                Physics.SyncTransforms();
            }
            AddRoomFurniture(root.transform, stage, rooms, doors, paths);
            return root;
        }

        const string GeneratedFurniture = "Plan Furniture";
        const int ExtraItemLimit = 6;

        static void AddRoomFurniture(Transform root, Transform stage, Room[] rooms, Opening[] doors, List<Vector3[]> paths)
        {
            var group = new GameObject(GeneratedFurniture).transform;
            group.SetParent(root, false);
            int count = 0;
            var used = new HashSet<string>();
            var ordered = rooms.OrderByDescending(r => r.area).ThenBy(r => r.id, StringComparer.Ordinal).ToArray();
            for (int i = 0; i < ordered.Length && count < ExtraItemLimit; i++)
            {
                var room = ordered[i];
                foreach (var name in RoomFurniture.Select(room.className, room.displayName, room.area, i))
                {
                    if (count >= ExtraItemLimit || used.Contains(name)) continue;
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/InteriorKit/" + name + ".prefab");
                    if (!prefab) continue;
                    var item = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group);
                    item.SetActive(false);
                    if (!PlaceRoomItem(item, room, stage, doors, paths))
                    {
                        Object.DestroyImmediate(item);
                        continue;
                    }
                    item.SetActive(true);
                    Physics.SyncTransforms();
                    used.Add(name);
                    count++;
                }
            }
            Debug.Log($"ROOM FURNITURE {count}: {string.Join(", ", used)}");
        }

        static bool PlaceRoomItem(GameObject item, Room room, Transform stage, Opening[] doors, List<Vector3[]> paths)
        {
            var renderer = item.GetComponentInChildren<MeshRenderer>(true);
            if (!renderer || !renderer.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) return false;
            float size;
            switch (item.name)
            {
                case "Bedroom": size = 2.55f; break;
                case "Fridge": size = 1.75f; break;
                case "Basin": size = 1.05f; break;
                case "Stove": size = 1.15f; break;
                case "Toilet": size = 0.85f; break;
                case "TV": size = 1.1f; break;
                case "Rug": size = 1.35f; break;
                case "Bookshelf": size = 0.85f; break;
                default: return false;
            }
            var mesh = filter.sharedMesh;
            var dimensions = mesh.bounds.size;
            var scale = size / Mathf.Max(dimensions.x, dimensions.y, dimensions.z);
            item.transform.localScale = Vector3.one * scale;
            item.transform.rotation = stage.rotation;
            var half = dimensions * (scale * 0.5f);
            bool rug = item.name == "Rug";
            bool wallItem = item.name == "TV" || item.name == "Bookshelf";
            var center = stage.TransformPoint(room.center.ToVector3());
            var offset = renderer.transform.TransformPoint(mesh.bounds.center) - item.transform.position;
            var worldHalf = new Vector3(Mathf.Abs(stage.right.x) * half.x + Mathf.Abs(stage.forward.x) * half.z,
                half.y, Mathf.Abs(stage.right.z) * half.x + Mathf.Abs(stage.forward.z) * half.z);
            for (int i = 0; i < 192; i++)
            {
                var point = center + Quaternion.Euler(0, i * 22.5f, 0) * Vector3.forward * (0.4f * (i / 16));
                point.y = wallItem ? 1.35f : half.y + 0.015f;
                if (wallItem)
                {
                    var direction = stage.TransformDirection(Quaternion.Euler(0, i * 90f, 0) * Vector3.forward);
                    if (!Physics.Raycast(point, direction, out var hit, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                        !hit.collider.transform.IsChildOf(stage)) continue;
                    item.transform.rotation = Quaternion.LookRotation(-direction);
                    point = hit.point - direction * (half.z + 0.035f);
                    offset = renderer.transform.TransformPoint(mesh.bounds.center) - item.transform.position;
                }
                var local = stage.InverseTransformPoint(point);
                if (!RescuePlanRepair.Contains(room, local) ||
                    !RescuePlanRepair.Contains(room, local + new Vector3(half.x, 0, half.z)) ||
                    !RescuePlanRepair.Contains(room, local + new Vector3(-half.x, 0, half.z)) ||
                    !RescuePlanRepair.Contains(room, local + new Vector3(half.x, 0, -half.z)) ||
                    !RescuePlanRepair.Contains(room, local - new Vector3(half.x, 0, half.z))) continue;
                if (!rug && (BlocksPath(point, worldHalf, paths) || doors.Any(d =>
                    Vector3.Distance(stage.TransformPoint(d.center.ToVector3()), point) < 1.45f + Mathf.Max(half.x, half.z)))) continue;
                if (Physics.CheckBox(point, half, item.transform.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                item.transform.position = point - offset;
                if (!rug && !item.GetComponentInChildren<Collider>(true))
                {
                    var collider = renderer.gameObject.AddComponent<BoxCollider>();
                    collider.center = mesh.bounds.center;
                    collider.size = mesh.bounds.size;
                }
                return true;
            }
            return false;
        }
    }
}
