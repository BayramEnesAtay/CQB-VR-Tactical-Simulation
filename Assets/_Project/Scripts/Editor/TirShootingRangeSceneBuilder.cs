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
/// Automated scene workflow script that builds "TirShootingRange_Scene.unity"
/// by combining the Tirgames Shooting Range environment with the VR setup from "SampleScene.unity".
/// </summary>
[InitializeOnLoad]
public static class TirShootingRangeSceneBuilder
{
    public const string NewScenePath = "Assets/_Project/Scenes/TirShootingRange_Scene.unity";
    public const string SampleScenePath = "Assets/_Project/Scenes/SampleScene.unity";
    public const string TirEnvironmentPrefabPath = "Assets/Tirgames/ShootingRangeInteriors/Models/Interiors/Prefabs/ShootingRange01.prefab";

    static TirShootingRangeSceneBuilder()
    {
        // Delay call to ensure Unity editor is fully initialized before checking auto-build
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
            EditorUtility.DisplayProgressBar("Tir Shooting Range", "Instantiating Tirgames Shooting Range...", 0.35f);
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
            EditorUtility.DisplayProgressBar("Tir Shooting Range", "Setting up lighting and post-processing...", 0.5f);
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
            if (profile != null)
            {
                volume.profile = profile;
            }

            // Reflection Probe
            GameObject probeGo = new GameObject("Reflection Probe");
            probeGo.transform.SetParent(lightingRoot.transform);
            probeGo.transform.position = new Vector3(0f, 2.5f, 0f);
            ReflectionProbe probe = probeGo.AddComponent<ReflectionProbe>();
            probe.size = new Vector3(30f, 10f, 40f);
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;

            // 4. Non-Destructive Copying from SampleScene.unity
            EditorUtility.DisplayProgressBar("Tir Shooting Range", "Transferring VR Setup from SampleScene...", 0.65f);

            if (!File.Exists(SampleScenePath))
            {
                Debug.LogError($"[TirShootingRangeSceneBuilder] SampleScene not found at {SampleScenePath}!");
                EditorUtility.ClearProgressBar();
                return;
            }

            // Open SampleScene additively in read-only fashion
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
                {
                    shouldCopy = true;
                }
                else if (goNameLower.Contains("permission") || goNameLower.Contains("hands permission"))
                {
                    shouldCopy = true;
                }
                else if (goNameLower.Contains("locomotion"))
                {
                    shouldCopy = true;
                }
                else if (goNameLower.Contains("eventsystem") || origGo.GetComponent<UnityEngine.EventSystems.EventSystem>() != null)
                {
                    shouldCopy = true;
                }
                else if (goNameLower.Contains("silah_masasi") || goNameLower.Contains("silahmasasi"))
                {
                    shouldCopy = true;
                }
                else if (goNameLower.Contains("m1911") || goNameLower.Contains("ak74"))
                {
                    shouldCopy = true;
                }

                if (shouldCopy)
                {
                    // Non-destructive duplicate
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

            // Close sampleScene discarding any changes, ensuring it stays 100% untouched
            EditorSceneManager.CloseScene(sampleScene, true);

            // 5. Scene Setup & VR Rig Calibration
            EditorUtility.DisplayProgressBar("Tir Shooting Range", "Calibrating VR player station & booth...", 0.8f);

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

            Vector3 playerPos;
            Quaternion playerRot;

            if (boothTransform != null && targetTransform != null)
            {
                Vector3 toTarget = (targetTransform.position - boothTransform.position);
                toTarget.y = 0;
                if (toTarget.sqrMagnitude > 0.001f)
                {
                    toTarget.Normalize();
                }
                else
                {
                    toTarget = Vector3.forward;
                }

                // Place player ~0.8m behind the booth desk facing downrange towards targets
                playerPos = boothTransform.position - toTarget * 0.85f;
                playerPos.y = 0f; // floor level
                playerRot = Quaternion.LookRotation(toTarget, Vector3.up);
            }
            else if (boothTransform != null)
            {
                playerPos = boothTransform.position + Vector3.back * 0.85f;
                playerPos.y = 0f;
                playerRot = Quaternion.identity;
            }
            else
            {
                playerPos = new Vector3(0f, 0f, -2f);
                playerRot = Quaternion.identity;
            }

            if (clonedXROrigin != null)
            {
                clonedXROrigin.transform.position = playerPos;
                clonedXROrigin.transform.rotation = playerRot;
            }

            // Calibrate Weapons Table & Weapons
            if (clonedSilahMasasi != null && boothTransform != null)
            {
                // Place table next to the booth counter for easy VR weapon access
                Vector3 rightOffset = playerRot * Vector3.right * 1.1f;
                clonedSilahMasasi.transform.position = new Vector3(boothTransform.position.x + rightOffset.x, 0.58f, boothTransform.position.z + rightOffset.z);
                clonedSilahMasasi.transform.rotation = playerRot;
            }

            for (int i = 0; i < clonedWeapons.Count; i++)
            {
                GameObject weapon = clonedWeapons[i];
                Vector3 weaponPos;
                if (clonedSilahMasasi != null)
                {
                    weaponPos = clonedSilahMasasi.transform.position + playerRot * new Vector3((i == 0 ? -0.3f : 0.3f), 0.55f, 0f);
                }
                else if (boothTransform != null)
                {
                    weaponPos = boothTransform.position + playerRot * new Vector3((i == 0 ? -0.2f : 0.2f), 1.0f, 0f);
                }
                else
                {
                    weaponPos = playerPos + playerRot * Vector3.forward * 0.6f + Vector3.up * 0.9f;
                }

                weapon.transform.position = weaponPos;
                weapon.transform.rotation = playerRot * Quaternion.Euler(0, 90f, 0);
            }

            // 6. Camera Conflict Resolution: Ensure Only ONE Main Camera
            EditorUtility.DisplayProgressBar("Tir Shooting Range", "Validating Camera configuration...", 0.9f);
            Camera vrMainCamera = null;
            if (clonedXROrigin != null)
            {
                vrMainCamera = clonedXROrigin.GetComponentInChildren<Camera>(true);
            }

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
                    {
                        cam.gameObject.AddComponent<AudioListener>();
                    }
                }
                else
                {
                    Debug.Log($"[TirShootingRangeSceneBuilder] Disabling non-VR extra camera: {cam.gameObject.name}");
                    cam.enabled = false;
                    if (cam.gameObject.CompareTag("MainCamera"))
                    {
                        cam.gameObject.tag = "Untagged";
                    }
                    AudioListener al = cam.GetComponent<AudioListener>();
                    if (al != null)
                    {
                        UnityEngine.Object.DestroyImmediate(al);
                    }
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

            // 8. Save Scene and Add to Build Settings
            EditorUtility.DisplayProgressBar("Tir Shooting Range", "Saving scene and updating Build Settings...", 0.95f);
            EditorSceneManager.SaveScene(newScene, NewScenePath);

            // Update Build Settings
            List<EditorBuildSettingsScene> buildScenes = EditorBuildSettings.scenes.ToList();
            if (!buildScenes.Any(s => s.path == NewScenePath))
            {
                buildScenes.Add(new EditorBuildSettingsScene(NewScenePath, true));
                EditorBuildSettings.scenes = buildScenes.ToArray();
                Debug.Log($"[TirShootingRangeSceneBuilder] Added '{NewScenePath}' to Build Settings.");
            }

            SceneManager.SetActiveScene(newScene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[TirShootingRangeSceneBuilder] SUCCESS: '{NewScenePath}' was created and calibrated successfully!");
            EditorUtility.DisplayDialog("Tir Shooting Range", $"Scene successfully created and configured!\n\nLocation: {NewScenePath}\n\nThe scene is ready to run directly in VR.", "OK");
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
}
#endif
