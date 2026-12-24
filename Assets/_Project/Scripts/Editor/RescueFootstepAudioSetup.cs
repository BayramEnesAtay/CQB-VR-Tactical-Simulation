using System;
using System.Collections.Generic;
using System.IO;
using CQB.Rescue;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CQB.Editor
{
    public static class RescueFootstepAudioSetup
    {
        private const string AudioRootFolder = "Assets/_Project/Audio/Footsteps";
        private const string IndoorFolder = "Assets/_Project/Audio/Footsteps/Indoor";
        private const string OutdoorFolder = "Assets/_Project/Audio/Footsteps/Outdoor";
        private const string ProfileAssetPath = "Assets/_Project/Audio/Footsteps/RescueFootstepAudioProfile.asset";
        private const string HostagePrefabPath = "Assets/_Project/HostageRescue/Hostage.prefab";
        private const string EnemyPrefabPath = "Assets/_Project/HostageRescue/ScenarioNpc.prefab";
        private const string ScenePath = "Assets/_Project/Scenes/RescueEquipment.unity";
        private const string FootstepChildName = "FootstepAudio";
        private const int ExpectedHostageCount = 1;
        private const int ExpectedEnemyCount = 2;

        private static readonly string[] IndoorClipNames =
        {
            "FootstepIndoor_01",
            "FootstepIndoor_02",
            "FootstepIndoor_03",
            "FootstepIndoor_04"
        };

        private static readonly string[] OutdoorClipNames =
        {
            "FootstepOutdoor_01",
            "FootstepOutdoor_02",
            "FootstepOutdoor_03",
            "FootstepOutdoor_04"
        };

        private static readonly Vector3 FootstepSourceLocalPosition = new Vector3(0f, 0.08f, 0f);

        [MenuItem("Tools/CQB VR/Ayak seslerini hazırla")]
        public static void Run()
        {
            if (!AssetDatabase.IsValidFolder(AudioRootFolder))
                throw new InvalidOperationException($"Audio folder '{AudioRootFolder}' does not exist.");
            if (!AssetDatabase.IsValidFolder(IndoorFolder))
                throw new InvalidOperationException($"Indoor audio folder '{IndoorFolder}' does not exist.");
            if (!AssetDatabase.IsValidFolder(OutdoorFolder))
                throw new InvalidOperationException($"Outdoor audio folder '{OutdoorFolder}' does not exist.");

            var indoorClips = new AudioClip[IndoorClipNames.Length];
            for (int i = 0; i < IndoorClipNames.Length; i++)
                indoorClips[i] = FindAndConfigureClip(IndoorFolder, IndoorClipNames[i]);

            var outdoorClips = new AudioClip[OutdoorClipNames.Length];
            for (int i = 0; i < OutdoorClipNames.Length; i++)
                outdoorClips[i] = FindAndConfigureClip(OutdoorFolder, OutdoorClipNames[i]);

            var profile = AssetDatabase.LoadAssetAtPath<RescueFootstepAudioProfile>(ProfileAssetPath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<RescueFootstepAudioProfile>();
                AssetDatabase.CreateAsset(profile, ProfileAssetPath);
            }

            profile.indoorClips = indoorClips;
            profile.outdoorClips = outdoorClips;
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            ConfigureHostagePrefab(profile);
            ConfigureEnemyPrefab(profile);

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            var playerAvatar = UnityEngine.Object.FindFirstObjectByType<VRAvatarController>(FindObjectsInactive.Include);
            if (playerAvatar == null)
                throw new InvalidOperationException($"VRAvatarController not found in '{ScenePath}'.");

            ConfigureFootstepComponent(
                playerAvatar.gameObject,
                profile,
                isPlayer: true,
                playerAvatar: playerAvatar,
                hostageNavigation: null,
                enemyAnimation: null);

            var hostages = UnityEngine.Object.FindObjectsByType<HostageNavigation>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (hostages.Length != ExpectedHostageCount)
                throw new InvalidOperationException(
                    $"Expected {ExpectedHostageCount} HostageNavigation instance in '{ScenePath}', found {hostages.Length}.");

            foreach (var hostage in hostages)
                VerifyAndConfigureSceneNpc(hostage.gameObject, profile, hostageNavigation: hostage, enemyAnimation: null);

            var enemies = UnityEngine.Object.FindObjectsByType<EnemyAnimation>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (enemies.Length != ExpectedEnemyCount)
                throw new InvalidOperationException(
                    $"Expected {ExpectedEnemyCount} EnemyAnimation instances in '{ScenePath}', found {enemies.Length}.");

            foreach (var enemy in enemies)
                VerifyAndConfigureSceneNpc(enemy.gameObject, profile, hostageNavigation: null, enemyAnimation: enemy);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException($"Failed to save scene '{ScenePath}'.");

            Debug.Log(
                $"FOOTSTEP AUDIO SETUP PASS: {indoorClips.Length} indoor + {outdoorClips.Length} outdoor mono clips, " +
                $"player + hostage + {enemies.Length} enemies configured");
        }

        private static void ConfigureHostagePrefab(RescueFootstepAudioProfile profile)
        {
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(HostagePrefabPath);
            if (prefabRoot == null)
                throw new InvalidOperationException($"Failed to load prefab '{HostagePrefabPath}'.");

            try
            {
                var hostageNav = prefabRoot.GetComponent<HostageNavigation>();
                if (hostageNav == null)
                    throw new InvalidOperationException($"HostageNavigation missing on '{HostagePrefabPath}'.");

                ConfigureFootstepComponent(
                    prefabRoot,
                    profile,
                    isPlayer: false,
                    playerAvatar: null,
                    hostageNavigation: hostageNav,
                    enemyAnimation: null);

                PrefabUtility.SaveAsPrefabAsset(prefabRoot, HostagePrefabPath, out bool saved);
                if (!saved)
                    throw new InvalidOperationException($"Failed to save prefab '{HostagePrefabPath}'.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        private static void ConfigureEnemyPrefab(RescueFootstepAudioProfile profile)
        {
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(EnemyPrefabPath);
            if (prefabRoot == null)
                throw new InvalidOperationException($"Failed to load prefab '{EnemyPrefabPath}'.");

            try
            {
                var enemyAnim = prefabRoot.GetComponent<EnemyAnimation>();
                if (enemyAnim == null)
                    throw new InvalidOperationException($"EnemyAnimation missing on '{EnemyPrefabPath}'.");

                ConfigureFootstepComponent(
                    prefabRoot,
                    profile,
                    isPlayer: false,
                    playerAvatar: null,
                    hostageNavigation: null,
                    enemyAnimation: enemyAnim);

                PrefabUtility.SaveAsPrefabAsset(prefabRoot, EnemyPrefabPath, out bool saved);
                if (!saved)
                    throw new InvalidOperationException($"Failed to save prefab '{EnemyPrefabPath}'.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        private static void VerifyAndConfigureSceneNpc(
            GameObject target,
            RescueFootstepAudioProfile profile,
            HostageNavigation hostageNavigation,
            EnemyAnimation enemyAnimation)
        {
            var footstep = target.GetComponent<RescueFootstepAudio>();
            bool needsFix = footstep == null ||
                            footstep.source == null ||
                            footstep.profile != profile ||
                            footstep.isPlayer ||
                            footstep.playerAvatar != null ||
                            footstep.hostageNavigation != hostageNavigation ||
                            footstep.enemyAnimation != enemyAnimation ||
                            !SourceMatchesProfile(footstep.source, profile);

            if (needsFix)
            {
                ConfigureFootstepComponent(
                    target,
                    profile,
                    isPlayer: false,
                    playerAvatar: null,
                    hostageNavigation: hostageNavigation,
                    enemyAnimation: enemyAnimation);
            }
        }

        private static bool SourceMatchesProfile(AudioSource source, RescueFootstepAudioProfile profile)
        {
            if (source == null || profile == null) return false;
            return !source.playOnAwake &&
                   !source.loop &&
                   Mathf.Approximately(source.spatialBlend, 1f) &&
                   Mathf.Approximately(source.dopplerLevel, 0f) &&
                   Mathf.Approximately(source.spread, 0f) &&
                   source.rolloffMode == AudioRolloffMode.Logarithmic &&
                   Mathf.Approximately(source.volume, 1f) &&
                   Mathf.Approximately(source.minDistance, profile.minDistance) &&
                   Mathf.Approximately(source.maxDistance, profile.maxDistance) &&
                   source.priority == profile.priority;
        }

        private static void ConfigureFootstepComponent(
            GameObject target,
            RescueFootstepAudioProfile profile,
            bool isPlayer,
            VRAvatarController playerAvatar,
            HostageNavigation hostageNavigation,
            EnemyAnimation enemyAnimation)
        {
            var footstep = target.GetComponent<RescueFootstepAudio>();
            if (footstep == null)
                footstep = target.AddComponent<RescueFootstepAudio>();

            Transform child = target.transform.Find(FootstepChildName);
            if (child == null)
            {
                var childGo = new GameObject(FootstepChildName);
                child = childGo.transform;
                child.SetParent(target.transform, false);
            }

            child.localPosition = FootstepSourceLocalPosition;
            child.localRotation = Quaternion.identity;
            child.localScale = Vector3.one;

            var audioSource = child.GetComponent<AudioSource>();
            if (audioSource == null)
                audioSource = child.gameObject.AddComponent<AudioSource>();

            footstep.source = audioSource;
            footstep.profile = profile;
            footstep.isPlayer = isPlayer;
            footstep.playerAvatar = playerAvatar;
            footstep.hostageNavigation = hostageNavigation;
            footstep.enemyAnimation = enemyAnimation;
            footstep.ApplySourceSettings();

            EditorUtility.SetDirty(child.gameObject);
            EditorUtility.SetDirty(audioSource);
            EditorUtility.SetDirty(footstep);
            EditorUtility.SetDirty(target);
        }

        private static AudioClip FindAndConfigureClip(string folder, string clipName)
        {
            string[] guids = AssetDatabase.FindAssets($"{clipName} t:AudioClip", new[] { folder });
            var matches = new List<string>();
            foreach (string guid in guids)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                if (string.Equals(Path.GetFileNameWithoutExtension(assetPath), clipName, StringComparison.OrdinalIgnoreCase))
                    matches.Add(assetPath);
            }

            if (matches.Count == 0)
                throw new InvalidOperationException($"Audio clip '{clipName}' not found in '{folder}'.");

            if (matches.Count > 1)
                throw new InvalidOperationException(
                    $"Ambiguous audio clip '{clipName}' in '{folder}': {string.Join(", ", matches)}");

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
