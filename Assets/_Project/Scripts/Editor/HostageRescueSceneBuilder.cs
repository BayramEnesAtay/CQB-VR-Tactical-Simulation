#if UNITY_EDITOR
using System;
using System.IO;
using FloorPlan3D;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class HostageRescueSceneBuilder
{
    public const string ScenePath = "Assets/_Project/Scenes/HostageRescue_Scene.unity";
    private const string FloorPlanJsonPath = "Assets/_Project/FloorPlans/kroki_unity.json";
    private const string PrimaryXrPrefabPath = "Assets/VRTemplateAssets/Prefabs/Setup/Complete XR Origin Set Up Variant.prefab";
    private const string FallbackXrPrefabPath = "Assets/Samples/XR Interaction Toolkit/3.3.1/Starter Assets/Prefabs/XR Origin (XR Rig).prefab";

    [MenuItem("CQB/Build Hostage Rescue Scene")]
    public static void BuildSceneMenu()
    {
        BuildScene();
    }

    public static object BuildScene()
    {
        TextAsset jsonAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(FloorPlanJsonPath);
        if (jsonAsset == null)
            throw new Exception("Missing floor plan JSON asset: " + FloorPlanJsonPath);

        if (File.Exists(Path.GetFullPath(ScenePath)))
        {
            bool overwrite = EditorUtility.DisplayDialog(
                "Mevcut Sahnenin Üzerine Yazılsın mı?",
                $"'{ScenePath}' zaten mevcut. Yeniden oluşturmak mevcut sahnenin üzerine yazacaktır. Devam etmek istiyor musunuz?",
                "Üzerine Yaz",
                "İptal"
            );
            if (!overwrite)
                return null;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return null;

        // 0. Ensure clean tactical PBR materials & normal map imports exist
        FloorPlanMaterialSetup.EnsureTacticalMaterials();
        Material wallMat = AssetDatabase.LoadAssetAtPath<Material>(FloorPlanMaterialSetup.WallConcreteMatPath);
        Material railingMat = AssetDatabase.LoadAssetAtPath<Material>(FloorPlanMaterialSetup.RailingSteelMatPath);
        Material floorMat = AssetDatabase.LoadAssetAtPath<Material>(FloorPlanMaterialSetup.FloorConcreteMatPath);

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        // Tactical neutral daylight + soft shadow lighting
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.58f, 0.62f, 0.68f);
        RenderSettings.ambientEquatorColor = new Color(0.42f, 0.43f, 0.45f);
        RenderSettings.ambientGroundColor = new Color(0.24f, 0.23f, 0.22f);
        Light sun = RenderSettings.sun;
        if (sun == null)
        {
            GameObject lightGo = GameObject.Find("Directional Light");
            if (lightGo != null) sun = lightGo.GetComponent<Light>();
        }
        if (sun != null)
        {
            sun.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
            sun.intensity = 1.15f;
            sun.color = new Color(1.0f, 0.97f, 0.92f);
            sun.shadows = LightShadows.Soft;
        }

        // 1. Build procedural FloorPlan root with world-space metric box UVs & PBR materials
        GameObject root = new GameObject("FloorPlan_Root");
        root.transform.position = Vector3.zero;
        root.transform.rotation = Quaternion.identity;

        FloorPlanGenerator generator = root.AddComponent<FloorPlanGenerator>();
        generator.sceneJson = jsonAsset;
        generator.wallMaterial = wallMat;
        generator.railingMaterial = railingMat;
        generator.floorMaterial = floorMat;
        generator.wallTileSizeMeters = 2.4f;
        generator.floorTileSizeMeters = 2.0f;
        generator.combineWallMeshes = true;
        generator.setStaticFlags = true;
        generator.generateColliders = true;
        generator.BuildScene();
        Physics.SyncTransforms();

        // 3. Pick spawn inside largest interior room (excluding Outdoor / classId == 1)
        Vector3 spawnPos = new Vector3(0f, 0.05f, 0f);
        string spawnRoom = "origin";
        if (generator.lastLoadedScene != null && generator.lastLoadedScene.rooms != null)
        {
            Room bestRoom = null;
            foreach (Room r in generator.lastLoadedScene.rooms)
            {
                if (r == null || r.center == null) continue;
                if (r.classId == 1 || string.Equals(r.className, "Outdoor", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (bestRoom == null || r.area > bestRoom.area)
                    bestRoom = r;
            }
            if (bestRoom != null)
            {
                spawnPos = new Vector3(bestRoom.center.x, 0.05f, bestRoom.center.z);
                spawnRoom = $"{bestRoom.id} ({bestRoom.className}, {bestRoom.area:F1}m2)";
            }
        }

        // Verify spawn capsule is clear of walls (ignore floor slab below y=0.05)
        bool capsuleBlocked = Physics.CheckCapsule(
            spawnPos + Vector3.up * 0.35f,
            spawnPos + Vector3.up * 1.6f,
            0.25f,
            ~0,
            QueryTriggerInteraction.Ignore
        );
        if (capsuleBlocked)
            throw new Exception($"Spawn capsule is blocked by geometry at {spawnPos} in room {spawnRoom}.");

        // 4. Instantiate XR Origin prefab and remove duplicate default Main Camera if present
        GameObject xrPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrimaryXrPrefabPath);
        string usedPrefabPath = PrimaryXrPrefabPath;
        if (xrPrefab == null)
        {
            xrPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FallbackXrPrefabPath);
            usedPrefabPath = FallbackXrPrefabPath;
        }
        if (xrPrefab == null)
            throw new Exception("Could not locate an XR Origin prefab in project.");

        GameObject defaultMainCam = GameObject.Find("Main Camera");
        GameObject xrInstance = (GameObject)PrefabUtility.InstantiatePrefab(xrPrefab, scene);
        xrInstance.transform.position = spawnPos;
        xrInstance.transform.rotation = Quaternion.identity;

        Camera[] xrCameras = xrInstance.GetComponentsInChildren<Camera>(true);
        if (xrCameras.Length > 0 && defaultMainCam != null)
        {
            UnityEngine.Object.DestroyImmediate(defaultMainCam);
        }

        // 5. Save scene cleanly without touching TirShootingRange_Scene.unity
        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene, ScenePath);
        if (!saved)
            throw new Exception("Failed to save scene to " + ScenePath);

        return new
        {
            scenePath = ScenePath,
            xrPrefab = usedPrefabPath,
            spawnRoom,
            spawnPosition = new { x = spawnPos.x, y = spawnPos.y, z = spawnPos.z },
            capsuleClear = true,
            walls = generator.lastLoadedScene.stats?.wallCount ?? 0,
            doors = generator.lastLoadedScene.stats?.doorCount ?? 0,
            windows = generator.lastLoadedScene.stats?.windowCount ?? 0,
            appliedWallMat = wallMat != null,
            appliedFloorMat = floorMat != null,
        };
    }
}
#endif
