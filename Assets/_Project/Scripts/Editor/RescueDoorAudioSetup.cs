using System;
using System.Collections.Generic;
using System.IO;
using CQB.Rescue;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CQB.Editor
{
    public static class RescueDoorAudioSetup
    {
        private const string AudioFolder = "Assets/_Project/Audio/Doors";
        private const string ProfileAssetPath = "Assets/_Project/Audio/Doors/RescueDoorAudioProfile.asset";
        private const string ScenePath = "Assets/_Project/Scenes/RescueEquipment.unity";
        private const string DoorsRootName = "Doors_Root";
        private const int ExpectedDoorCount = 11;

        [MenuItem("Tools/CQB VR/Kapı seslerini hazırla")]
        public static void Run()
        {
            if (!AssetDatabase.IsValidFolder(AudioFolder))
                throw new InvalidOperationException($"Audio folder '{AudioFolder}' does not exist.");

            AudioClip latchClip = FindAndConfigureClip("DoorLatch");
            AudioClip hingeClip = FindAndConfigureClip("DoorHinge");
            AudioClip closeClip = FindAndConfigureClip("DoorClose");

            var profile = AssetDatabase.LoadAssetAtPath<RescueDoorAudioProfile>(ProfileAssetPath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<RescueDoorAudioProfile>();
                AssetDatabase.CreateAsset(profile, ProfileAssetPath);
            }

            profile.latchClip = latchClip;
            profile.hingeClip = hingeClip;
            profile.closeClip = closeClip;
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            GameObject doorsRoot = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == DoorsRootName)
                {
                    doorsRoot = root;
                    break;
                }
            }

            if (doorsRoot == null)
                throw new InvalidOperationException($"Root GameObject '{DoorsRootName}' not found in '{ScenePath}'.");

            var doors = doorsRoot.GetComponentsInChildren<RescueDoor>(true);
            if (doors.Length != ExpectedDoorCount)
                throw new InvalidOperationException(
                    $"Expected {ExpectedDoorCount} RescueDoor components under '{DoorsRootName}', found {doors.Length}.");

            foreach (var door in doors)
            {
                if (door.leaf == null)
                    throw new InvalidOperationException($"RescueDoor '{door.name}' is missing its leaf BoxCollider reference.");

                var doorAudio = door.GetComponent<RescueDoorAudio>();
                if (doorAudio == null)
                    doorAudio = door.gameObject.AddComponent<RescueDoorAudio>();

                var leafSource = door.leaf.GetComponent<AudioSource>();
                if (leafSource == null)
                    leafSource = door.leaf.gameObject.AddComponent<AudioSource>();

                doorAudio.door = door;
                doorAudio.source = leafSource;
                doorAudio.profile = profile;
                doorAudio.ApplySourceSettings();

                EditorUtility.SetDirty(leafSource);
                EditorUtility.SetDirty(doorAudio);
                EditorUtility.SetDirty(door);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException($"Failed to save scene '{ScenePath}'.");

            Debug.Log(
                $"DOOR AUDIO SETUP PASS: {doors.Length} doors configured, mono clips verified " +
                $"(latch={latchClip.name}, hinge={hingeClip.name}, close={closeClip.name})");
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
            importer.loadInBackground = false;
            importer.ambisonic = false;

            var defaultSettings = importer.defaultSampleSettings;
            defaultSettings.loadType = AudioClipLoadType.DecompressOnLoad;
            defaultSettings.compressionFormat = AudioCompressionFormat.Vorbis;
            defaultSettings.quality = 0.7f;
            defaultSettings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            importer.defaultSampleSettings = defaultSettings;

            var androidSettings = importer.GetOverrideSampleSettings("Android");
            androidSettings.loadType = AudioClipLoadType.DecompressOnLoad;
            androidSettings.compressionFormat = AudioCompressionFormat.Vorbis;
            androidSettings.quality = 0.7f;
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
