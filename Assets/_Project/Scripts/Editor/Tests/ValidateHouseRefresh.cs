using System;
using System.Linq;
using FloorPlan3D;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CQB.Editor
{
    public static class ValidateHouseRefresh
    {
        public static void Run()
        {
            var wall = new Wall { id = "w", kind = "wall", length = 4f, thickness = 0.2f, height = 2.8f, center = new Vec2() };
            var plan = new FloorPlanScene { walls = new[] { wall }, openings = Array.Empty<Opening>() };
            CheckRejected(() => RescuePlanRepair.AddDoor(plan, wall, false));
            RescuePlanRepair.AddDoor(plan, wall, true);
            var door = plan.openings.Single();
            RescuePlanRepair.Widen(plan, door, 1f, false);
            CheckRejected(() => RescuePlanRepair.Widen(plan, door, 1.11f, false));
            if (door.width != 1f || Mathf.Abs(plan.walls.Sum(w => w.length) - 3f) > 0.001f)
                throw new Exception("Wrong wall split");
            RescuePlanRepair.Widen(plan, door, 1.11f, true);
            Debug.Log("HOUSE PASS permissions and wall geometry");
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/RescueEquipment.unity");
            var original = Object.FindFirstObjectByType<FloorPlanGenerator>();
            int originalLights = original.GetComponentsInChildren<Light>().Length;
            var source = original.sceneJson;
            var surface = Object.FindFirstObjectByType<Unity.AI.Navigation.NavMeshSurface>();
            var originalNav = surface.navMeshData;
            var originalDoorProfile = Object.FindObjectsByType<Rescue.RescueDoorAudio>(FindObjectsSortMode.None).First().profile;
            if (originalDoorProfile == null) throw new Exception("Original RescueDoorAudioProfile missing");
            var draft = JsonUtility.FromJson<FloorPlanScene>(source.text);
            var invalid = JsonUtility.FromJson<FloorPlanScene>(source.text);
            invalid.openings.First(o => o.kind == "door").width = 0.5f;
            CheckRejected(() => RescueHouseBuilder.Apply(source, invalid, "entrance"));
            if (surface.navMeshData != originalNav || Object.FindFirstObjectByType<FloorPlanGenerator>() != original)
                throw new Exception("Invalid input changed the active scene");
            Debug.Log("HOUSE PASS rejected narrow door preserves scene");
            foreach (var opening in draft.openings.Where(o => o.kind == "door" && o.width < 0.8f))
                RescuePlanRepair.Widen(draft, opening, 0.8f, false);
            Debug.Log("HOUSE PASS automatic repair");
            RescueHouseBuilder.Apply(source, draft, "entrance");
            var layout = Object.FindFirstObjectByType<Rescue.ScenarioLayout>();
            if (layout.hostageStarts.Length < 3 || Object.FindObjectsByType<RescueDoor>(FindObjectsSortMode.None).Length != 11)
                throw new Exception("Invalid scene");
            Debug.Log("HOUSE PASS generated " + layout.hostageStarts.Length + " points");
            var generated = Object.FindFirstObjectByType<FloorPlanGenerator>();
            var firstLighting = CheckLighting(generated);
            if (generated == original || generated.rescueSourceHash != Hash128.Compute(source.text).ToString() ||
                generated.lastLoadedScene.openings.Any(o => o.kind == "door" && o.width < 0.8f))
                throw new Exception("Generated plan was not retained");
            if (layout.routes.Length > 7 || layout.hostageStarts.Length > 5) throw new Exception("Unbounded runtime layout");
            foreach (var d in Object.FindObjectsByType<RescueDoor>(FindObjectsSortMode.None))
                if (!d.handle || !d.leaf || !d.leaf.GetComponent<UnityEngine.AI.NavMeshObstacle>())
                    throw new Exception("Door bindings missing " + d.name);
            CheckDoorAudio(11, originalDoorProfile);
            CheckRoomAmbience(generated, 5);
            Debug.Log("HOUSE PASS door bindings, saved corrections and bounded layout");
            var asset = AssetDatabase.GetAssetPath(surface.navMeshData);
            Undo.PerformUndo();
            if (Object.FindFirstObjectByType<FloorPlanGenerator>().sceneJson != source || surface.navMeshData != originalNav)
                throw new Exception("Undo failed");
            var restoredAmbience = Object.FindFirstObjectByType<Rescue.RescueRoomAmbience>(FindObjectsInactive.Include);
            if (!restoredAmbience || restoredAmbience.floorPlan != original)
                throw new Exception("Undo failed to restore RescueRoomAmbience.floorPlan");
            if (asset.StartsWith("Assets/_Project/HostageRescue/GeneratedHouseNav")) AssetDatabase.DeleteAsset(asset);
            Debug.Log("HOUSE PASS undo");
            RescueHouseBuilder.Apply(source, draft, "entrance");
            var repeated = Object.FindFirstObjectByType<FloorPlanGenerator>();
            if (!firstLighting.SequenceEqual(CheckLighting(repeated))) throw new Exception("Non-deterministic lighting");
            asset = AssetDatabase.GetAssetPath(surface.navMeshData);
            Undo.PerformUndo();
            if (Object.FindFirstObjectByType<FloorPlanGenerator>().GetComponentsInChildren<Light>().Length != originalLights)
                throw new Exception("Undo retained generated lights");
            if (asset.StartsWith("Assets/_Project/HostageRescue/GeneratedHouseNav")) AssetDatabase.DeleteAsset(asset);
            Debug.Log("LIGHTING PASS repeat and undo");
            RunAlternatePlanAndRollback(originalDoorProfile);
        }

        static void CheckDoorAudio(int expectedDoors, Rescue.RescueDoorAudioProfile expectedProfile)
        {
            var doors = Object.FindObjectsByType<RescueDoor>(FindObjectsSortMode.None);
            if (doors.Length != expectedDoors)
                throw new Exception($"Expected {expectedDoors} RescueDoor instances for audio check, found {doors.Length}");

            Rescue.RescueDoorAudioProfile sharedProfile = expectedProfile;
            foreach (var door in doors)
            {
                var audio = door.GetComponent<Rescue.RescueDoorAudio>();
                if (!audio)
                    throw new Exception("Missing RescueDoorAudio on " + door.name);
                if (audio.door != door)
                    throw new Exception("RescueDoorAudio.door mismatch on " + door.name);
                if (!door.leaf || !audio.source || audio.source.transform != door.leaf.transform)
                    throw new Exception("RescueDoorAudio.source must be on door.leaf.transform for " + door.name);
                if (!Mathf.Approximately(audio.source.spatialBlend, 1f) ||
                    audio.source.playOnAwake ||
                    audio.source.loop ||
                    !Mathf.Approximately(audio.source.dopplerLevel, 0f))
                    throw new Exception("Invalid door AudioSource configuration on " + door.name);
                if (!audio.profile)
                    throw new Exception("Missing RescueDoorAudioProfile on " + door.name);
                if (sharedProfile == null)
                    sharedProfile = audio.profile;
                else if (!ReferenceEquals(audio.profile, sharedProfile))
                    throw new Exception("RescueDoorAudioProfile reference mismatch on " + door.name);

                var profile = audio.profile;
                if (!profile.latchClip || profile.latchClip.channels != 1 ||
                    !profile.hingeClip || profile.hingeClip.channels != 1 ||
                    !profile.closeClip || profile.closeClip.channels != 1)
                    throw new Exception("Door audio clips must be non-null and mono on " + door.name);
            }

            string profileName = sharedProfile != null ? sharedProfile.name : "null";
            Debug.Log($"DOOR AUDIO REFRESH PASS {expectedDoors}/{expectedDoors} doors, shared profile={profileName}");
        }

        static void CheckRoomAmbience(FloorPlanGenerator expectedGenerator, int minRooms)
        {
            var ambiences = Object.FindObjectsByType<Rescue.RescueRoomAmbience>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            if (ambiences.Length != 1)
                throw new Exception($"Expected 1 RescueRoomAmbience instance, found {ambiences.Length}");

            var ambience = ambiences[0];
            if (ambience.floorPlan != expectedGenerator)
                throw new Exception("RescueRoomAmbience.floorPlan does not match expected FloorPlanGenerator");
            if (!ambience.outdoorSource || !ambience.indoorSource)
                throw new Exception("RescueRoomAmbience outdoorSource or indoorSource is null");
            if (!ambience.profile || !ambience.profile.outdoorClip || !ambience.profile.indoorClip)
                throw new Exception("RescueRoomAmbience profile or ambient clips are null");
            if (ambience.profile.outdoorClip.channels != 1 || ambience.profile.indoorClip.channels != 1)
                throw new Exception("RescueRoomAmbience outdoorClip and indoorClip must both be mono (channels == 1)");

            ambience.RefreshRoomCache();
            if (ambience.CachedIndoorRoomCount < minRooms)
                throw new Exception($"Expected at least {minRooms} cached indoor rooms, found {ambience.CachedIndoorRoomCount}");

            Debug.Log($"AMBIENCE REFRESH PASS rooms={ambience.CachedIndoorRoomCount}");
        }

        static Vector3[] CheckLighting(FloorPlanGenerator generator)
        {
            var lights = generator.GetComponentsInChildren<Light>(true);
            var groups = generator.GetComponentsInChildren<LightProbeGroup>(true);
            if (lights.Length == 0 || groups.Length != 1 || lights.Any(l => l.lightmapBakeType != LightmapBakeType.Baked ||
                l.shadows != LightShadows.None) || lights.Select(l => l.transform.localPosition).Distinct().Count() != lights.Length)
                throw new Exception("Invalid room lights");
            var probes = groups[0].probePositions;
            if (probes.Length < 4 || probes.Length > 96 || probes.Distinct().Count() != probes.Length)
                throw new Exception("Invalid light probes");
            foreach (var filter in generator.GetComponentsInChildren<MeshFilter>())
                if (!filter.sharedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord1))
                    throw new Exception("Missing lightmap UV " + filter.name);
            Debug.Log($"LIGHTING PASS {lights.Length} lights, {probes.Length} probes");
            return lights.Select(l => l.transform.localPosition).Concat(probes).ToArray();
        }

        static void RunAlternatePlanAndRollback(Rescue.RescueDoorAudioProfile originalDoorProfile)
        {
            var original = Object.FindFirstObjectByType<FloorPlanGenerator>();
            var surface = Object.FindFirstObjectByType<Unity.AI.Navigation.NavMeshSurface>();
            var oldNav = surface.navMeshData;
            var oldDoors = Object.FindObjectsByType<RescueDoor>(FindObjectsSortMode.None).Length;
            Vec2 Point(float x, float z) => new Vec2 { x = x, z = z };
            Wall Segment(string id, float x, float z, float length, float rotation) =>
                new Wall { id = id, kind = "wall", center = Point(x, z), length = length, rotationY = rotation,
                    thickness = 0.2f, height = 2.8f };
            var plan = new FloorPlanScene
            {
                settings = new SceneSettings { wallHeight = 2.8f },
                bounds = new Bounds2 { min = Point(-7, -5), max = Point(7, 5), size = Point(14, 10) },
                walls = new[] { Segment("front", 0, -5, 14, 0), Segment("back", 0, 5, 14, 0),
                    Segment("left", -7, 0, 10, 90), Segment("right", 7, 0, 10, 90) },
                openings = Array.Empty<Opening>(),
                rooms = new[] { new Room { id = "room", area = 132, center = Point(0, 0),
                    polygon = new[] { Point(-6.9f, -4.9f), Point(6.9f, -4.9f), Point(6.9f, 4.9f), Point(-6.9f, 4.9f) } } }
            };
            RescuePlanRepair.AddDoor(plan, plan.walls[0], true);
            var source = new TextAsset(JsonUtility.ToJson(plan));
            try
            {
                var invalid = JsonUtility.FromJson<FloorPlanScene>(source.text);
                invalid.rooms[0].center = Point(30, 30);
                CheckRejected(() => RescueHouseBuilder.Apply(source, invalid, "door-front"));
                if (!original || surface.navMeshData != oldNav || Object.FindObjectsByType<FloorPlanGenerator>(FindObjectsSortMode.None).Length != 1)
                    throw new Exception("Staged rollback failed");
                Debug.Log("HOUSE PASS staged rollback");
                RescueHouseBuilder.Apply(source, plan, "door-front");
                CheckLighting(Object.FindFirstObjectByType<FloorPlanGenerator>());
                CheckDoorAudio(1, originalDoorProfile);
                CheckRoomAmbience(Object.FindFirstObjectByType<FloorPlanGenerator>(), 1);
                var asset = AssetDatabase.GetAssetPath(surface.navMeshData);
                if (Object.FindObjectsByType<RescueDoor>(FindObjectsSortMode.None).Length != 1 ||
                    Object.FindFirstObjectByType<FloorPlanGenerator>().sceneJson != source)
                    throw new Exception("Alternate plan failed");
                Undo.PerformUndo();
                if (surface.navMeshData != oldNav || Object.FindObjectsByType<RescueDoor>(FindObjectsSortMode.None).Length != oldDoors)
                    throw new Exception("Alternate undo failed");
                if (asset.StartsWith("Assets/_Project/HostageRescue/GeneratedHouseNav")) AssetDatabase.DeleteAsset(asset);
                Debug.Log("HOUSE PASS alternate room and undo");
            }
            finally { Object.DestroyImmediate(source); }
        }

        static void CheckRejected(Action action)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new Exception("Missing approval");
        }
    }
}
