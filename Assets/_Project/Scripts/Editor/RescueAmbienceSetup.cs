using System;
using System.Collections.Generic;
using System.IO;
using CQB.Rescue;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CQB.Editor
{
    public static class RescueAmbienceSetup
    {
        private const string AudioFolder = "Assets/_Project/Audio/Ambience";
        private const string ProfileAssetPath = "Assets/_Project/Audio/Ambience/RescueAmbienceProfile.asset";
        private const string ScenePath = "Assets/_Project/Scenes/RescueEquipment.unity";
        private const string AmbienceRootName = "RescueAudio_Ambience";
        private const string OutdoorChildName = "OutdoorAmbience";
        private const string IndoorChildName = "IndoorAmbience";
        private const string FloorPlanRootName = "FloorPlan_Root";

        [MenuItem("Tools/CQB VR/Oda ortam seslerini hazırla")]
        public static void Run()
        {
            if (!AssetDatabase.IsValidFolder(AudioFolder))
                throw new InvalidOperationException($"Audio folder '{AudioFolder}' does not exist.");

            AudioClip outdoorClip = FindAndConfigureClip("AmbienceOutdoor");
            AudioClip indoorClip = FindAndConfigureClip("AmbienceIndoor");

            var profile = AssetDatabase.LoadAssetAtPath<RescueAmbienceProfile>(ProfileAssetPath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<RescueAmbienceProfile>();
                AssetDatabase.CreateAsset(profile, ProfileAssetPath);
            }

            profile.outdoorClip = outdoorClip;
            profile.indoorClip = indoorClip;
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            GameObject floorPlanRoot = null;
            GameObject ambienceRoot = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == FloorPlanRootName)
                    floorPlanRoot = root;
                else if (root.name == AmbienceRootName)
                    ambienceRoot = root;
            }

            if (floorPlanRoot == null)
                throw new InvalidOperationException($"Root GameObject '{FloorPlanRootName}' not found in '{ScenePath}'.");

            var floorPlan = floorPlanRoot.GetComponent<FloorPlanGenerator>();
            if (floorPlan == null)
                throw new InvalidOperationException($"FloorPlanGenerator missing on '{FloorPlanRootName}' in '{ScenePath}'.");

            var targetProvider = UnityEngine.Object.FindFirstObjectByType<SceneTargetProvider>(FindObjectsInactive.Include);
            if (targetProvider == null)
                throw new InvalidOperationException($"SceneTargetProvider not found in '{ScenePath}'.");

            if (ambienceRoot == null)
                ambienceRoot = new GameObject(AmbienceRootName);

            ambienceRoot.transform.position = Vector3.zero;
            ambienceRoot.transform.rotation = Quaternion.identity;
            ambienceRoot.transform.localScale = Vector3.one;

            var ambience = ambienceRoot.GetComponent<RescueRoomAmbience>();
            if (ambience == null)
                ambience = ambienceRoot.AddComponent<RescueRoomAmbience>();

            AudioSource outdoorSource = EnsureChildSource(ambienceRoot.transform, OutdoorChildName);
            AudioSource indoorSource = EnsureChildSource(ambienceRoot.transform, IndoorChildName);

            ambience.floorPlan = floorPlan;
            ambience.targetProvider = targetProvider;
            ambience.outdoorSource = outdoorSource;
            ambience.indoorSource = indoorSource;
            ambience.profile = profile;
            ambience.ApplySourceSettings();
            ambience.RefreshRoomCache();

            if (ambience.CachedIndoorRoomCount <= 0)
                throw new InvalidOperationException(
                    $"RescueRoomAmbience failed to cache indoor rooms from '{FloorPlanRootName}' in '{ScenePath}'.");

            EditorUtility.SetDirty(outdoorSource);
            EditorUtility.SetDirty(indoorSource);
            EditorUtility.SetDirty(ambience);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException($"Failed to save scene '{ScenePath}'.");

            Debug.Log(
                $"AMBIENCE AUDIO SETUP PASS: 2 mono clips, 2 ambient sources, {ambience.CachedIndoorRoomCount} indoor rooms cached");
        }

        private static AudioSource EnsureChildSource(Transform parent, string childName)
        {
            Transform child = parent.Find(childName);
            if (child == null)
            {
                var childGo = new GameObject(childName);
                child = childGo.transform;
                child.SetParent(parent, false);
            }

            child.localPosition = Vector3.zero;
            child.localRotation = Quaternion.identity;
            child.localScale = Vector3.one;

            var source = child.GetComponent<AudioSource>();
            if (source == null)
                source = child.gameObject.AddComponent<AudioSource>();

            return source;
        }

        private static AudioClip FindAndConfigureClip(string clipName)
        {
            string[] guids = AssetDatabase.FindAssets($"{clipName} t:AudioClip", new[] { AudioFolder });
            var matches = new List<string>();
            foreach (string guid in guids)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                if (string.Equals(Path.GetFileNameWithoutExtension(assetPath), clipName, StringComparison.OrdinalIgnoreCase))
                    matches.Add(assetPath);
            }

            if (matches.Count == 0)
                throw new InvalidOperationException($"Audio clip '{clipName}' not found in '{AudioFolder}'.");

            if (matches.Count > 1)
                throw new InvalidOperationException(
                    $"Ambiguous audio clip '{clipName}' in '{AudioFolder}': {string.Join(", ", matches)}");

            string path = matches[0];
            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null)
                throw new InvalidOperationException($"AudioImporter not found for '{path}'.");

            importer.forceToMono = true;
            importer.ambisonic = false;
            importer.loadInBackground = false;

            var defaultSettings = importer.defaultSampleSettings;
            defaultSettings.loadType = AudioClipLoadType.CompressedInMemory;
            defaultSettings.compressionFormat = AudioCompressionFormat.Vorbis;
            defaultSettings.quality = 0.65f;
            defaultSettings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            importer.defaultSampleSettings = defaultSettings;

            var androidSettings = importer.GetOverrideSampleSettings("Android");
            androidSettings.loadType = AudioClipLoadType.CompressedInMemory;
            androidSettings.compressionFormat = AudioCompressionFormat.Vorbis;
            androidSettings.quality = 0.65f;
            androidSettings.sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate;
            androidSettings.sampleRateOverride = 22050;
            if (!importer.SetOverrideSampleSettings("Android", androidSettings))
                throw new InvalidOperationException($"Failed to apply Android audio override for '{path}'.");

            importer.SaveAndReimport();

            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null || clip.channels != 1)
                throw new InvalidOperationException(
                    $"Audio clip '{path}' failed mono verification (channels={(clip != null ? clip.channels : -1)}).");

            return clip;
        }
    }
}
