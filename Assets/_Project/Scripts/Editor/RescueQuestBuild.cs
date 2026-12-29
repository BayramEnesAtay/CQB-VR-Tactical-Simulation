using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.XR.OpenXR.Features;

namespace CQB.Editor
{
    public static class RescueQuestBuild
    {
        const string ScenePath = "Assets/_Project/Scenes/RescueEquipment.unity";
        const string PackageId = "com.cqb.rescue.dev";
        const string AndroidXrFeatureSetId = "com.unity.openxr.featureset.android";

        [MenuItem("Tools/CQB VR/Build Rescue Quest Development APK")]
        public static void Run() => Build(PackageId, PlayerSettings.productName, "Logs/Quest2-EyeGrip.apk");

        public static void RunTest() => Build(PackageId + ".griptest", "CQB Grip Test", "Logs/Quest2-DownedTest.apk");

        static void Build(string identifier, string title, string output)
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
                throw new InvalidOperationException("Unity Android Build Support is missing.");

            string path = Path.GetFullPath(output);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var namedTarget = NamedBuildTarget.Android;
            string previousTitle = PlayerSettings.productName;
            string previousId = PlayerSettings.GetApplicationIdentifier(namedTarget);
            bool previousInternetPermission = PlayerSettings.Android.forceInternetPermission;
            var androidGroup = BuildTargetGroup.Android;
            var quest = FeatureHelpers.GetFeatureWithIdForBuildTarget(androidGroup, "com.unity.openxr.feature.metaquest");
            if (quest == null || !quest.enabled) throw new InvalidOperationException("Meta Quest OpenXR support must be enabled.");

            // The generic Android XR feature set injects Android-XR-specific manifest requirements.
            // Keep the shared project settings and temporarily use the existing Meta Quest support.
            var androidXrSet = OpenXRFeatureSetManager.GetFeatureSetWithId(androidGroup, AndroidXrFeatureSetId);
            var androidXrFeatures = androidXrSet != null
                ? FeatureHelpers.GetFeaturesWithIdsForBuildTarget(androidGroup, androidXrSet.featureIds)
                : Array.Empty<OpenXRFeature>();
            bool previousSet = androidXrSet != null && androidXrSet.isEnabled;
            bool[] previousFeatures = androidXrFeatures.Select(feature => feature.enabled).ToArray();
            try
            {
                // A separate dev package can coexist with the training app on the headset.
                PlayerSettings.productName = title;
                PlayerSettings.SetApplicationIdentifier(namedTarget, identifier);
                // Guarantee INTERNET permission so Relay + Sessions multiplayer works in APK builds.
                PlayerSettings.Android.forceInternetPermission = true;
                if (androidXrSet != null)
                {
                    androidXrSet.isEnabled = false;
                    OpenXRFeatureSetManager.SetFeaturesFromEnabledFeatureSets(androidGroup);
                    foreach (var feature in androidXrFeatures) feature.enabled = false;
                    if (androidXrFeatures.Any(feature => feature.enabled))
                        throw new InvalidOperationException("Android XR features could not be disabled for the Quest-only build.");
                }
                AssetDatabase.SaveAssets();
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { "Assets/_Project/Scenes/TrainingMenu.unity", "Assets/_Project/Scenes/TirShootingRange_Scene.unity", ScenePath },
                    locationPathName = path,
                    target = BuildTarget.Android,
                    options = BuildOptions.Development | BuildOptions.ConnectWithProfiler
                });
                if (report.summary.result != BuildResult.Succeeded)
                    throw new InvalidOperationException($"Rescue Android build: {report.summary.result}, {report.summary.totalErrors} errors.");
                Debug.Log($"RESCUE QUEST BUILD PASS: {path}, {report.summary.totalSize} bytes, package {identifier}");
            }
            finally
            {
                PlayerSettings.productName = previousTitle;
                PlayerSettings.SetApplicationIdentifier(namedTarget, previousId);
                PlayerSettings.Android.forceInternetPermission = previousInternetPermission;
                if (androidXrSet != null)
                {
                    androidXrSet.isEnabled = previousSet;
                    OpenXRFeatureSetManager.SetFeaturesFromEnabledFeatureSets(androidGroup);
                    for (int i = 0; i < androidXrFeatures.Length; i++) androidXrFeatures[i].enabled = previousFeatures[i];
                }
                AssetDatabase.SaveAssets();
            }
        }
    }
}
