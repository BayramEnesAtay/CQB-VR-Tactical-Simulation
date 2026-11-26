#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using Unity.XR.CoreUtils;

/// <summary>
/// Automated scene workflow script that builds and configures "TirShootingRange_Scene.unity".
/// Combines Tirgames Shooting Range, VR Setup from SampleScene, Rail Targets for booth tracks,
/// and a fully persistent Tactical CQB Room with partition, mannequins, and PBR materials.
/// </summary>
[InitializeOnLoad]
public static class TirShootingRangeSceneBuilder
{
    public const string NewScenePath = "Assets/_Project/Scenes/TirShootingRange_Scene.unity";
    public const string SampleScenePath = "Assets/_Project/Scenes/SampleScene.unity";
    public const string TirEnvironmentPrefabPath = "Assets/Tirgames/ShootingRangeInteriors/Models/Interiors/Prefabs/ShootingRange01.prefab";
    public const string DusmanPrefabPath = "Assets/_Project/Prefabs/Dusman_Hedef.prefab";

    static TirShootingRangeSceneBuilder()
    {
        EditorApplication.delayCall += CheckAndAutoRun;
    }

    private static void CheckAndAutoRun()
    {
        if (SessionState.GetBool("TirShootingRange_AutoRan", false))
            return;

        SessionState.SetBool("TirShootingRange_AutoRan", true);

        if (!File.Exists(NewScenePath))
        {
            Debug.Log("[TirShootingRangeSceneBuilder] Scene does not exist yet. Launching automated build...");
            BuildScene(forceOverwrite: false);
        }
    }

    [MenuItem("Tools/CQB VR/Build Tir Shooting Range Scene", priority = 100)]
    public static void BuildSceneFromMenu()
    {
        BuildScene(forceOverwrite: true);
    }

    [MenuItem("Tools/CQB VR/Add Rail Targets & Tactical Room to Active Scene", priority = 105)]
    public static void UpdateActiveScene()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        GameObject env = GameObject.Find("ShootingRange_Environment");

        GameObject existingRails = GameObject.Find("--- RAIL_TARGETS ---");
        if (existingRails != null) UnityEngine.Object.DestroyImmediate(existingRails);

        GameObject existingRoom = GameObject.Find("--- TACTICAL_CQB_ROOM ---");
        if (existingRoom != null) UnityEngine.Object.DestroyImmediate(existingRoom);

        SetupRailTargets(activeScene, env);
        BuildTacticalCQBRoom(activeScene, env);

        EditorSceneManager.MarkSceneDirty(activeScene);
        EditorSceneManager.SaveScene(activeScene);
        Debug.Log("[TirShootingRangeSceneBuilder] Active scene updated with Rail Targets and Tactical CQB Room!");
        EditorUtility.DisplayDialog("CQB VR", "Rail Targets and Tactical Room successfully added to the active scene!", "OK");
    }

    /// <summary>
    /// Executes the complete scene assembly and calibration workflow.
    /// </summary>
    public static void BuildScene(bool forceOverwrite)
    {
        try
        {
            EditorUtility.DisplayProgressBar("Tir Shooting Range", "Initializing scene creation...", 0.1f);

            // Ensure destination directory exists
            string sceneDir = Path.GetDirectoryName(NewScenePath);
            if (!string.IsNullOrEmpty(sceneDir) && !Directory.Exists(sceneDir))
            {
                Directory.CreateDirectory(sceneDir);
            }

            // 1. Create a brand new Unity Scene
            EditorUtility.DisplayProgressBar("Tir Shooting Range", "Creating brand new scene...", 0.2f);
            Scene newScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 2. Locate and instantiate Tirgames Shooting Range Prefab
            EditorUtility.DisplayProgressBar("Tir Shooting Range", "Instantiating Tirgames Shooting Range...", 0.3f);
            GameObject envPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TirEnvironmentPrefabPath);
            if (envPrefab == null)
            {
                string[] guids = AssetDatabase.FindAssets("ShootingRange01 t:Prefab", new[] { "Assets/Tirgames" });
                if (guids.Length > 0)
                {
                    string fallbackPath = AssetDatabase.GUIDToAssetPath(guids[0]);
                    envPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(fallbackPath);
                }
            }

            GameObject environmentInstance = null;
            if (envPrefab != null)
            {
                environmentInstance = (GameObject)PrefabUtility.InstantiatePrefab(envPrefab, newScene);
                environmentInstance.name = "ShootingRange_Environment";
                environmentInstance.transform.position = Vector3.zero;
                environmentInstance.transform.rotation = Quaternion.identity;
                environmentInstance.transform.localScale = Vector3.one;
            }
            else
            {
                Debug.LogWarning("[TirShootingRangeSceneBuilder] Tirgames ShootingRange01 prefab not found. Scene created without environment prefab.");
            }

            // 3. Setup Atmospheric Indoor & Tactical Lighting
            EditorUtility.DisplayProgressBar("Tir Shooting Range", "Setting up lighting and post-processing...", 0.4f);
            GameObject lightingRoot = new GameObject("Lighting");
            SceneManager.MoveGameObjectToScene(lightingRoot, newScene);

            // Directional Light
            GameObject lightGo = new GameObject("Directional Light");
            lightGo.transform.SetParent(lightingRoot.transform);
            Light dirLight = lightGo.AddComponent<Light>();
            dirLight.type = LightType.Directional;
            dirLight.color = new Color(1.0f, 0.96f, 0.90f);
            dirLight.intensity = 1.1f;
            dirLight.shadows = LightShadows.Soft;
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            // URP Post Processing Volume
            GameObject volumeGo = new GameObject("Post Process Volume");
            volumeGo.transform.SetParent(lightingRoot.transform);
            Volume volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/DefaultVolumeProfile.asset");
            if (profile != null) volume.profile = profile;

            // Reflection Probe
            GameObject probeGo = new GameObject("Reflection Probe");
            probeGo.transform.SetParent(lightingRoot.transform);
            probeGo.transform.position = new Vector3(0f, 2.5f, 0f);
            ReflectionProbe probe = probeGo.AddComponent<ReflectionProbe>();
            probe.size = new Vector3(35f, 10f, 45f);
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;

            // 4. Non-Destructive Copying from SampleScene.unity
            EditorUtility.DisplayProgressBar("Tir Shooting Range", "Transferring VR Setup from SampleScene...", 0.55f);

            if (!File.Exists(SampleScenePath))
            {
                Debug.LogError($"[TirShootingRangeSceneBuilder] SampleScene not found at {SampleScenePath}!");
                EditorUtility.ClearProgressBar();
                return;
            }

            Scene sampleScene = EditorSceneManager.OpenScene(SampleScenePath, OpenSceneMode.Additive);

            GameObject clonedXROrigin = null;
            GameObject clonedLocomotion = null;
            GameObject clonedHandsPermission = null;
            GameObject clonedEventSystem = null;
            GameObject clonedSilahMasasi = null;
            List<GameObject> clonedWeapons = new List<GameObject>();

            GameObject[] sampleRoots = sampleScene.GetRootGameObjects();
            foreach (GameObject origGo in sampleRoots)
            {
                string goNameLower = origGo.name.ToLower();
                bool shouldCopy = false;

                if (origGo.GetComponentInChildren<XROrigin>(true) != null || goNameLower.Contains("xr origin"))
                    shouldCopy = true;
                else if (goNameLower.Contains("permission") || goNameLower.Contains("hands permission"))
                    shouldCopy = true;
                else if (goNameLower.Contains("locomotion"))
                    shouldCopy = true;
                else if (goNameLower.Contains("eventsystem") || origGo.GetComponent<UnityEngine.EventSystems.EventSystem>() != null)
                    shouldCopy = true;
                else if (goNameLower.Contains("silah_masasi") || goNameLower.Contains("silahmasasi"))
                    shouldCopy = true;
                else if (goNameLower.Contains("m1911") || goNameLower.Contains("ak74"))
                    shouldCopy = true;

                if (shouldCopy)
                {
                    GameObject clone = UnityEngine.Object.Instantiate(origGo);
                    clone.name = origGo.name;
                    SceneManager.MoveGameObjectToScene(clone, newScene);

                    if (clone.GetComponentInChildren<XROrigin>(true) != null || clone.name.ToLower().Contains("xr origin"))
                        clonedXROrigin = clone;
                    else if (clone.name.ToLower().Contains("locomotion"))
                        clonedLocomotion = clone;
                    else if (clone.name.ToLower().Contains("permission"))
                        clonedHandsPermission = clone;
                    else if (clone.GetComponent<UnityEngine.EventSystems.EventSystem>() != null || clone.name.ToLower().Contains("eventsystem"))
                        clonedEventSystem = clone;
                    else if (clone.name.ToLower().Contains("silah_masasi"))
                        clonedSilahMasasi = clone;
                    else if (clone.name.ToLower().Contains("m1911") || clone.name.ToLower().Contains("ak74"))
                        clonedWeapons.Add(clone);
                }
            }

            EditorSceneManager.CloseScene(sampleScene, true);

            // 5. Scene Setup & VR Rig Calibration
            EditorUtility.DisplayProgressBar("Tir Shooting Range", "Calibrating VR player station & booth...", 0.65f);

            Transform boothTransform = null;
            Transform targetTransform = null;

            if (environmentInstance != null)
            {
                Transform[] allChildren = environmentInstance.GetComponentsInChildren<Transform>(true);
                boothTransform = allChildren.FirstOrDefault(t => t.name.Equals("stoyka_number1", StringComparison.OrdinalIgnoreCase))
                              ?? allChildren.FirstOrDefault(t => t.name.Equals("stoyka_numbers", StringComparison.OrdinalIgnoreCase))
                              ?? allChildren.FirstOrDefault(t => t.name.StartsWith("partition001", StringComparison.OrdinalIgnoreCase));

                targetTransform = allChildren.FirstOrDefault(t => t.name.Equals("targ1", StringComparison.OrdinalIgnoreCase))
                               ?? allChildren.FirstOrDefault(t => t.name.StartsWith("targ", StringComparison.OrdinalIgnoreCase));
            }

            Vector3 toTarget = Vector3.forward;
            Vector3 boothPos = (boothTransform != null) ? boothTransform.position : new Vector3(-10.92f, 0f, -0.96f);

            if (boothTransform != null && targetTransform != null)
            {
                toTarget = (targetTransform.position - boothTransform.position);
                toTarget.y = 0;
                if (toTarget.sqrMagnitude > 0.001f) toTarget.Normalize();
                else toTarget = Vector3.right; // Poligon yönü +X
            }

            // Player position ~0.85m behind booth desk
            Vector3 playerPos = boothPos - toTarget * 0.85f;
            playerPos.y = 0f;
            Quaternion playerRot = Quaternion.LookRotation(toTarget, Vector3.up);

            if (clonedXROrigin != null)
            {
                clonedXROrigin.transform.position = playerPos;
                clonedXROrigin.transform.rotation = playerRot;
            }

            // Calibrate Weapons Table & Weapons
            if (clonedSilahMasasi != null)
            {
                Vector3 rightOffset = playerRot * Vector3.right * 1.15f;
                clonedSilahMasasi.transform.position = new Vector3(boothPos.x + rightOffset.x, 0.58f, boothPos.z + rightOffset.z);
                clonedSilahMasasi.transform.rotation = playerRot;
            }

            for (int i = 0; i < clonedWeapons.Count; i++)
            {
                GameObject weapon = clonedWeapons[i];
                Vector3 weaponPos;
                if (clonedSilahMasasi != null)
                    weaponPos = clonedSilahMasasi.transform.position + playerRot * new Vector3((i == 0 ? -0.3f : 0.3f), 0.55f, 0f);
                else
                    weaponPos = playerPos + playerRot * Vector3.forward * 0.6f + Vector3.up * 0.9f;

                weapon.transform.position = weaponPos;
                weapon.transform.rotation = playerRot * Quaternion.Euler(0, 90f, 0);
            }

            // 6. Camera Conflict Resolution
            EditorUtility.DisplayProgressBar("Tir Shooting Range", "Validating Camera configuration...", 0.75f);
            Camera vrMainCamera = null;
            if (clonedXROrigin != null)
                vrMainCamera = clonedXROrigin.GetComponentInChildren<Camera>(true);

            Camera[] allCameras = newScene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<Camera>(true))
                .ToArray();

            foreach (Camera cam in allCameras)
            {
                if (vrMainCamera != null && cam == vrMainCamera)
                {
                    cam.enabled = true;
                    cam.gameObject.tag = "MainCamera";
                    cam.gameObject.SetActive(true);
                    if (cam.GetComponent<AudioListener>() == null)
                        cam.gameObject.AddComponent<AudioListener>();
                }
                else
                {
                    cam.enabled = false;
                    if (cam.gameObject.CompareTag("MainCamera"))
                        cam.gameObject.tag = "Untagged";
                    AudioListener al = cam.GetComponent<AudioListener>();
                    if (al != null) UnityEngine.Object.DestroyImmediate(al);
                }
            }

            // 7. Internal Reference Re-wiring
            if (clonedLocomotion != null && clonedXROrigin != null)
            {
                XROrigin originComp = clonedXROrigin.GetComponentInChildren<XROrigin>(true);
                var bodyTransformers = clonedLocomotion.GetComponentsInChildren<MonoBehaviour>(true)
                    .Where(m => m != null && m.GetType().Name == "XRBodyTransformer");
                foreach (var bt in bodyTransformers)
                {
                    SerializedObject so = new SerializedObject(bt);
                    SerializedProperty prop = so.FindProperty("m_XROrigin");
                    if (prop != null && originComp != null)
                    {
                        prop.objectReferenceValue = originComp;
                        so.ApplyModifiedProperties();
                    }
                }
            }

            if (clonedXROrigin != null && vrMainCamera != null)
            {
                VRCameraCollision colComp = clonedXROrigin.GetComponentInChildren<VRCameraCollision>(true);
                if (colComp != null)
                {
                    colComp.cameraTransform = vrMainCamera.transform;
                    EditorUtility.SetDirty(colComp);
                }
            }

            // =========================================================================
            // 7A. GÖREV 1: Poligon Kabinleri İçin Ray Hedef (Target Rail) Sistemi
            // =========================================================================
            EditorUtility.DisplayProgressBar("Tir Shooting Range", "Installing Booth Target Rails...", 0.82f);
            SetupRailTargets(newScene, environmentInstance);

            // =========================================================================
            // 7B. GÖREV 2: Yeni Taktiksel / Poligon Odasının Kalıcı Olarak İnşası
            // =========================================================================
            EditorUtility.DisplayProgressBar("Tir Shooting Range", "Constructing Tactical CQB Room...", 0.90f);
            BuildTacticalCQBRoom(newScene, environmentInstance);

            // 8. Save Scene and Add to Build Settings
            EditorUtility.DisplayProgressBar("Tir Shooting Range", "Saving scene and updating Build Settings...", 0.96f);
            EditorSceneManager.SaveScene(newScene, NewScenePath);

            List<EditorBuildSettingsScene> buildScenes = EditorBuildSettings.scenes.ToList();
            if (!buildScenes.Any(s => s.path == NewScenePath))
            {
                buildScenes.Add(new EditorBuildSettingsScene(NewScenePath, true));
                EditorBuildSettings.scenes = buildScenes.ToArray();
            }

            SceneManager.SetActiveScene(newScene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            EditorUtility.DisplayProgressBar("Tir Shooting Range", "Complete!", 1.0f);
            Debug.Log($"[TirShootingRangeSceneBuilder] SUCCESS: '{NewScenePath}' created with Target Rails & Tactical Room!");
            EditorUtility.DisplayDialog("Tir Shooting Range", "Sahne Başarıyla Güncellendi!\n\n1. Poligon kabinlerine demir ray hedefleri yerleştirildi.\n2. Kalıcı Taktiksel CQB Odası (bölmeli ve mankenli) poligona bitişik olarak inşa edildi.\n\nSahne VR testine hazırdır.", "Harika");
        }
        catch (Exception ex)
        {
            Debug.LogError($"[TirShootingRangeSceneBuilder] Error during scene creation: {ex}");
            EditorUtility.DisplayDialog("Error", $"Failed to build scene: {ex.Message}", "OK");
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    /// <summary>
    /// GÖREV 1: 5 adet atış kabini demir rayı üzerine gerçekçi hedef prefablarını yerleştirir,
    /// 3 m/s hızlı mesafe kontrolü (RailTargetMover, BoothTargetManager) ve kabin önü kontrol panelini kurar.
    /// </summary>
    public static void SetupRailTargets(Scene targetScene, GameObject envInstance)
    {
        // Hedef Prefabını hazırla veya yükle
        GameObject railTargetPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TargetRailPrefabBuilder.PrefabPath);
        if (railTargetPrefab == null)
        {
            railTargetPrefab = TargetRailPrefabBuilder.CreateOrUpdatePrefab();
        }

        GameObject railsRoot = new GameObject("--- RAIL_TARGETS ---");
        SceneManager.MoveGameObjectToScene(railsRoot, targetScene);

        // Merkezi menajer bileşeni
        BoothTargetManager targetManager = railsRoot.AddComponent<BoothTargetManager>();
        targetManager.boothTargets = new List<RailTargetMover>();

        // Kabin parametreleri
        // Poligonda 5 atış hattı (Lanes 1 to 5) bulunur.
        // Kabin 1 (Lane 1) merkez: X ≈ -11.0f, Z ≈ -0.96f
        // Kabinler Z ekseninde sıralanır, Raylar +X yönünde ileriye uzanır.
        // Ray yüksekliği (Trolley merkezi): Y ≈ 2.25m
        Vector3 baseLane1 = new Vector3(-10.92f, 2.25f, -0.96f);
        float laneSpacingZ = 1.35f; // Kabinler arası mesafe
        Vector3 forwardDir = Vector3.right; // +X hedef yönü

        // Standart 5 mesafe seviyesi: 5m, 10m, 15m, 20m, 25m
        float[] initialDistances = new float[] { 5.0f, 10.0f, 15.0f, 20.0f, 25.0f };

        Material railMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Tirgames/ShootingRangeInteriors/Materials/Metall/Metall03.mat")
                        ?? AssetDatabase.LoadAssetAtPath<Material>("Assets/Tirgames/ShootingRangeInteriors/Materials/Metall/MetallBlack.mat");

        for (int i = 0; i < 5; i++)
        {
            Vector3 laneOrigin = baseLane1 + new Vector3(0f, 0f, (i - 2) * laneSpacingZ);
            float dist = initialDistances[i];
            Vector3 targetPos = laneOrigin + forwardDir * dist;

            GameObject targetInstance;
            if (railTargetPrefab != null)
            {
                targetInstance = (GameObject)PrefabUtility.InstantiatePrefab(railTargetPrefab, targetScene);
                targetInstance.name = $"Rail_Target_Lane_{i + 1}";
                targetInstance.transform.SetParent(railsRoot.transform);
                targetInstance.transform.position = targetPos;
                // Hedef yüzü atış kabinindeki oyuncuya dönük olsun
                targetInstance.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            }
            else
            {
                // Fallback: Standart GameObject olarak oluştur
                targetInstance = new GameObject($"Rail_Target_Lane_{i + 1}");
                targetInstance.transform.SetParent(railsRoot.transform);
                targetInstance.transform.position = targetPos;
            }

            // Ray hareket bileşeni (RailTargetMover)
            RailTargetMover mover = targetInstance.GetComponent<RailTargetMover>();
            if (mover == null) mover = targetInstance.AddComponent<RailTargetMover>();
            mover.laneNumber = i + 1;
            mover.railOrigin = laneOrigin;
            mover.railDirection = forwardDir;
            mover.moveSpeed = 3.0f;
            mover.minDistance = 2.0f;
            mover.maxDistance = 28.0f;
            mover.SetTargetDistance(dist, immediate: true);

            targetManager.boothTargets.Add(mover);

            // Ray göstergesi / Kılavuz Demiri (28 metre boyunda, demir bar boyunca uzanır)
            GameObject ironRailGuide = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ironRailGuide.name = $"Iron_Guide_Rail_Lane_{i + 1}";
            ironRailGuide.transform.SetParent(railsRoot.transform);
            // Kabinden hedef sonuna (28 metre) kadar uzanan üst demir kılavuz ray
            ironRailGuide.transform.position = laneOrigin + forwardDir * 14.0f + new Vector3(0f, 0.05f, 0f);
            ironRailGuide.transform.localScale = new Vector3(28.0f, 0.04f, 0.05f);

            if (railMat != null) ironRailGuide.GetComponent<Renderer>().sharedMaterial = railMat;
            UnityEngine.Object.DestroyImmediate(ironRailGuide.GetComponent<Collider>());
        }

        // Kabinlerin önünde sabit ve hareketsiz duran VR Kontrol Panelini inşa et
        BoothTargetPanelBuilder.CreateOrUpdatePanel(railsRoot.transform, targetManager);

        Debug.Log("[TirShootingRangeSceneBuilder] 5 Booth Target Rails and Control Panel successfully placed on shooting lanes.");
    }

    /// <summary>
    /// GÖREV 2: Poligon binasına kapıyla bitişik, editörde her zaman kalıcı,
    /// ara bölmeli (partition) ve taktiksel mankenli yeni CQB Odasını inşa eder.
    /// </summary>
    public static void BuildTacticalCQBRoom(Scene targetScene, GameObject envInstance)
    {
        GameObject roomRoot = new GameObject("--- TACTICAL_CQB_ROOM ---");
        SceneManager.MoveGameObjectToScene(roomRoot, targetScene);

        // Materyaller (Projede halihazırda bulunan PBR materyaller)
        Material wallMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/Duvar_mat.mat")
                        ?? AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/DuvarBoyasi.mat");

        Material floorMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/Yer_mat.mat")
                         ?? AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/ZeminBoyasi.mat");

        Material ceilingMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Tirgames/ShootingRangeInteriors/Materials/Concrete/ConcreteClear01.mat")
                           ?? wallMat;

        Material metalMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Tirgames/ShootingRangeInteriors/Materials/Metall/Metall03.mat");

        // Oda Konumlandırması:
        // Poligon alanının arka-yan koridoruna bitişik:
        // Poligon oyuncu konumu: X ≈ -11.7m, Z ≈ -0.88m, Silah masası: X ≈ -15.4m
        // Odayı X: -23m ile -13m, Z: 2.5m ile 13.5m arasına yerleştiriyoruz.
        // Poligon salonu ile bitişik bağlantı noktası: X = -15m, Z = 2.5m (Giriş Kapısı).
        float roomMinX = -23f;
        float roomMaxX = -13f;
        float roomMinZ = 2.5f;
        float roomMaxZ = 13.5f;
        float roomWidth = roomMaxX - roomMinX; // 10 metre
        float roomLength = roomMaxZ - roomMinZ; // 11 metre
        float roomHeight = 3.25f; // Standart kat yüksekliği

        float centerX = (roomMinX + roomMaxX) * 0.5f; // -18f
        float centerZ = (roomMinZ + roomMaxZ) * 0.5f; // 8.0f
        float wallThickness = 0.25f;

        // 1. ZEMİN (Floor)
        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "CQB_Floor";
        floor.transform.SetParent(roomRoot.transform);
        floor.transform.position = new Vector3(centerX, -0.1f, centerZ);
        floor.transform.localScale = new Vector3(roomWidth + wallThickness, 0.2f, roomLength + wallThickness);
        if (floorMat != null)
        {
            Renderer fr = floor.GetComponent<Renderer>();
            fr.sharedMaterial = floorMat;
            floorMat.mainTextureScale = new Vector2(roomWidth * 0.5f, roomLength * 0.5f);
        }

        // 2. TAVAN (Ceiling)
        GameObject ceiling = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ceiling.name = "CQB_Ceiling";
        ceiling.transform.SetParent(roomRoot.transform);
        ceiling.transform.position = new Vector3(centerX, roomHeight + 0.1f, centerZ);
        ceiling.transform.localScale = new Vector3(roomWidth + wallThickness, 0.2f, roomLength + wallThickness);
        if (ceilingMat != null) ceiling.GetComponent<Renderer>().sharedMaterial = ceilingMat;

        // 3. DIŞ DUVARLAR (Outer Walls)

        // Kuzey Duvarı (Z = roomMaxZ = 13.5)
        CreateWall("Wall_North", new Vector3(centerX, roomHeight * 0.5f, roomMaxZ), new Vector3(roomWidth, roomHeight, wallThickness), wallMat, roomRoot.transform);

        // Batı Duvarı (X = roomMinX = -23.0)
        CreateWall("Wall_West", new Vector3(roomMinX, roomHeight * 0.5f, centerZ), new Vector3(wallThickness, roomHeight, roomLength), wallMat, roomRoot.transform);

        // Doğu Duvarı (X = roomMaxX = -13.0)
        CreateWall("Wall_East", new Vector3(roomMaxX, roomHeight * 0.5f, centerZ), new Vector3(wallThickness, roomHeight, roomLength), wallMat, roomRoot.transform);

        // Güney Duvarı (Z = roomMinZ = 2.5) -> Poligon Salonu ile Geçiş / Kapı Duvarı
        // Ortasında 1.8m genişliğinde açık kapı geçişi bırakıyoruz
        float doorWidth = 1.8f;
        float doorHeight = 2.4f;
        float doorCenterX = -15.5f; // Poligon silah masasının hemen arkasına açılan kapı

        float leftWallWidth = (doorCenterX - doorWidth * 0.5f) - roomMinX;
        float leftWallCenter = roomMinX + leftWallWidth * 0.5f;
        CreateWall("Wall_South_Left", new Vector3(leftWallCenter, roomHeight * 0.5f, roomMinZ), new Vector3(leftWallWidth, roomHeight, wallThickness), wallMat, roomRoot.transform);

        float rightWallWidth = roomMaxX - (doorCenterX + doorWidth * 0.5f);
        float rightWallCenter = (doorCenterX + doorWidth * 0.5f) + rightWallWidth * 0.5f;
        CreateWall("Wall_South_Right", new Vector3(rightWallCenter, roomHeight * 0.5f, roomMinZ), new Vector3(rightWallWidth, roomHeight, wallThickness), wallMat, roomRoot.transform);

        // Kapı Üstü Lento Kirişi
        float overDoorHeight = roomHeight - doorHeight;
        CreateWall("Wall_South_OverDoor", new Vector3(doorCenterX, doorHeight + overDoorHeight * 0.5f, roomMinZ), new Vector3(doorWidth, overDoorHeight, wallThickness), wallMat, roomRoot.transform);

        // Kapı Kasası & Taktiksel Kapı Levhası (Açık kapı kanadı)
        GameObject doorFrame = GameObject.CreatePrimitive(PrimitiveType.Cube);
        doorFrame.name = "Tactical_Door_Frame";
        doorFrame.transform.SetParent(roomRoot.transform);
        doorFrame.transform.position = new Vector3(doorCenterX - doorWidth * 0.48f, doorHeight * 0.5f, roomMinZ);
        doorFrame.transform.localScale = new Vector3(0.08f, doorHeight, 0.35f);
        if (metalMat != null) doorFrame.GetComponent<Renderer>().sharedMaterial = metalMat;
        UnityEngine.Object.DestroyImmediate(doorFrame.GetComponent<Collider>());

        // 4. ARA BÖLME DUVARI (Tactical Partition Wall)
        // Odanın ortasında (Z ≈ 7.5m) taktiksel bölme
        // Bölmenin bir tarafında oyuncu, diğer tarafında ise mankenler/hedefler yer alır.
        // Taktiksel geçiş için sol tarafta 1.5m açıklık bırakılır.
        float partitionZ = 7.5f;
        float partitionWidth = 7.0f; // 10m odada 7m bölme, sol tarafta 3m geçiş koridoru
        float partitionCenterX = roomMaxX - partitionWidth * 0.5f; // -13 - 3.5 = -16.5f

        GameObject partition = CreateWall("Tactical_Partition_Wall",
            new Vector3(partitionCenterX, 2.7f * 0.5f, partitionZ),
            new Vector3(partitionWidth, 2.7f, 0.2f),
            wallMat,
            roomRoot.transform);

        // Bölme üzerine uyarı çizgisi veya üst koruma profili
        GameObject partitionCap = GameObject.CreatePrimitive(PrimitiveType.Cube);
        partitionCap.name = "Partition_Top_Cap";
        partitionCap.transform.SetParent(partition.transform);
        partitionCap.transform.localPosition = new Vector3(0f, 0.5f, 0f);
        partitionCap.transform.localScale = new Vector3(1.02f, 0.05f, 1.2f);
        if (metalMat != null) partitionCap.GetComponent<Renderer>().sharedMaterial = metalMat;
        UnityEngine.Object.DestroyImmediate(partitionCap.GetComponent<Collider>());

        // 5. OYUNCU TARAFI TESPİT & SİPERLER (Z: 2.5m - 7.0m)
        // Oyuncu girişi arkasında siper barikatı
        GameObject coverBarricade = GameObject.CreatePrimitive(PrimitiveType.Cube);
        coverBarricade.name = "Player_Cover_Barricade";
        coverBarricade.transform.SetParent(roomRoot.transform);
        coverBarricade.transform.position = new Vector3(-16.0f, 0.55f, 4.8f);
        coverBarricade.transform.localScale = new Vector3(1.6f, 1.1f, 0.4f);
        Material barricadeMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Tirgames/ShootingRangeInteriors/Materials/Wood/WoodCherry5.mat")
                             ?? metalMat;
        if (barricadeMat != null) coverBarricade.GetComponent<Renderer>().sharedMaterial = barricadeMat;

        // 6. HEDEF VE MANKENLER TARAFI (Z: 8.0m - 13.0m)
        GameObject dummiesRoot = new GameObject("--- DUSMANLAR_VE_HEDEFLER ---");
        dummiesRoot.transform.SetParent(roomRoot.transform);

        GameObject dummyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(DusmanPrefabPath);

        // 3 Adet Taktiksel Manken Yerleşimi
        Vector3[] dummyPositions = new Vector3[]
        {
            new Vector3(-15.0f, 0f, 9.2f),   // 1. Manken: Bölme arkasında doğrudan açı
            new Vector3(-19.5f, 0f, 10.5f),  // 2. Manken: Bölmenin sol geçiş hattında siper arkası
            new Vector3(-14.2f, 0f, 12.2f)   // 3. Manken: Odanın derin sağ köşesinde taktik pusu
        };

        float[] dummyRotations = new float[] { 170f, 140f, 195f };

        int dusmanLayer = LayerMask.NameToLayer("Dusman");

        for (int i = 0; i < dummyPositions.Length; i++)
        {
            GameObject dummy;
            if (dummyPrefab != null)
            {
                dummy = (GameObject)PrefabUtility.InstantiatePrefab(dummyPrefab, targetScene);
                dummy.name = $"Tactical_Dummy_{i + 1}";
                dummy.transform.SetParent(dummiesRoot.transform);
                dummy.transform.position = dummyPositions[i];
                dummy.transform.rotation = Quaternion.Euler(0f, dummyRotations[i], 0f);
            }
            else
            {
                // Fallback dummy
                dummy = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                dummy.name = $"Tactical_Dummy_{i + 1}";
                dummy.transform.SetParent(dummiesRoot.transform);
                dummy.transform.position = dummyPositions[i] + Vector3.up * 1f;
                dummy.transform.localScale = new Vector3(0.5f, 1f, 0.5f);
                dummy.AddComponent<HedefScript>();
            }

            if (dusmanLayer != -1)
            {
                foreach (Transform t in dummy.GetComponentsInChildren<Transform>(true))
                    t.gameObject.layer = dusmanLayer;
            }
        }

        // Taktik Oda Tavan Ray Hedefi
        GameObject railTargetPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TargetRailPrefabBuilder.PrefabPath);
        if (railTargetPrefab != null)
        {
            GameObject roomTarget1 = (GameObject)PrefabUtility.InstantiatePrefab(railTargetPrefab, targetScene);
            roomTarget1.name = "CQB_Ceiling_Target_1";
            roomTarget1.transform.SetParent(dummiesRoot.transform);
            roomTarget1.transform.position = new Vector3(-17.5f, roomHeight - 0.2f, 11.5f);
            roomTarget1.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            if (dusmanLayer != -1)
            {
                foreach (Transform t in roomTarget1.GetComponentsInChildren<Transform>(true))
                    t.gameObject.layer = dusmanLayer;
            }
        }

        // 7. TAKTİKSEL AYDINLATMA (Point Lights)
        GameObject light1 = new GameObject("CQB_Ceiling_Light_PlayerArea");
        light1.transform.SetParent(roomRoot.transform);
        light1.transform.position = new Vector3(centerX, roomHeight - 0.3f, 4.8f);
        Light pl1 = light1.AddComponent<Light>();
        pl1.type = LightType.Point;
        pl1.color = new Color(1.0f, 0.95f, 0.88f);
        pl1.intensity = 1.3f;
        pl1.range = 8.5f;
        pl1.shadows = LightShadows.Soft;

        GameObject light2 = new GameObject("CQB_Ceiling_Light_TargetArea");
        light2.transform.SetParent(roomRoot.transform);
        light2.transform.position = new Vector3(centerX, roomHeight - 0.3f, 10.2f);
        Light pl2 = light2.AddComponent<Light>();
        pl2.type = LightType.Point;
        pl2.color = new Color(0.92f, 0.95f, 1.0f); // Taktiksel hafif soğuk ton
        pl2.intensity = 1.4f;
        pl2.range = 9.0f;
        pl2.shadows = LightShadows.Soft;

        Debug.Log("[TirShootingRangeSceneBuilder] Tactical CQB Room successfully constructed with partition and mannequins.");
    }

    private static GameObject CreateWall(string name, Vector3 pos, Vector3 size, Material mat, Transform parent)
    {
        GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = name;
        wall.transform.SetParent(parent);
        wall.transform.position = pos;
        wall.transform.localScale = size;
        if (mat != null)
        {
            Renderer r = wall.GetComponent<Renderer>();
            r.sharedMaterial = mat;
        }
        return wall;
    }
}
#endif
