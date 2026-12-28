using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CQB.Editor
{
    /// <summary>
    /// Extracts/retargets 5 Mixamo Humanoid death animations and wires a directional
    /// 1D BlendTree (DeathType: 0=Front, 1=Back, 2=Right, 3=HeadshotFront, 4=HeadshotBack)
    /// into VRPlayerAvatar, ScenarioNpc, and Hostage animator controllers.
    /// </summary>
    public static class DeathAnimationSetup
    {
        const string MixamoAnimDir = "Assets/_Project/Characters/Mixamo/Animations/";
        const string OutputDir = "Assets/_Project/HostageRescue/";
        const string PlayerControllerPath = "Assets/_Project/Characters/Mixamo/VRPlayerAvatar.controller";
        const string NpcControllerPath = "Assets/_Project/HostageRescue/ScenarioNpc.controller";
        const string HostageControllerPath = "Assets/_Project/HostageRescue/Hostage.controller";
        const string DeathTypeParam = "DeathType";
        const string PostureParam = "Posture";
        const int PostureDead = 3;

        [MenuItem("Tools/CQB VR/Ölüm animasyonlarını hazırla")]
        public static void Build()
        {
            AnimationClip front = EnsureHumanoidClip(MixamoAnimDir + "deathfromfront.fbx", "CombatDefeated");
            AnimationClip back = EnsureHumanoidClip(MixamoAnimDir + "deathfromback.fbx", "DeathFromBack");
            AnimationClip right = EnsureHumanoidClip(MixamoAnimDir + "deathfromright.fbx", "DeathFromRight");
            AnimationClip headFront = EnsureHumanoidClip(MixamoAnimDir + "frontheadshot.fbx", "DeathHeadshotFront");
            AnimationClip headBack = EnsureHumanoidClip(MixamoAnimDir + "backheadshot.fbx", "DeathHeadshotBack");

            AnimationClip[] clips = { front, back, right, headFront, headBack };

            ConfigureControllerDeathState(PlayerControllerPath, "Death", clips, new Vector3(540f, 260f, 0f), addPostureAnyStateTransition: false);
            ConfigureControllerDeathState(NpcControllerPath, "Defeated", clips, new Vector3(540f, 180f, 0f), addPostureAnyStateTransition: false);
            // The hostage has different proportions and needs its own grounded root curves.
            var hostageClips = clips.Select(clip =>
                AssetDatabase.LoadAssetAtPath<AnimationClip>(OutputDir + "Hostage" + clip.name + ".anim") ?? clip).ToArray();
            ConfigureControllerDeathState(HostageControllerPath, "Death", hostageClips, new Vector3(540f, 280f, 0f), addPostureAnyStateTransition: true);

            AssetDatabase.SaveAssets();
            Debug.Log("DEATH ANIMATION SETUP PASS: 5 Mixamo Humanoid clips wired into VRPlayerAvatar, ScenarioNpc, and Hostage controllers");
        }

        static AnimationClip EnsureHumanoidClip(string sourceFbxPath, string outputName)
        {
            string outputPath = OutputDir + outputName + ".anim";
            AnimationClip existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(outputPath);
            if (existing != null && existing.humanMotion)
            {
                return existing;
            }

            if (!File.Exists(sourceFbxPath))
            {
                throw new InvalidOperationException($"Missing death animation source FBX: {sourceFbxPath}");
            }

            string tempFbxPath = OutputDir + outputName + "_Retarget.fbx";
            if (File.Exists(tempFbxPath))
            {
                AssetDatabase.DeleteAsset(tempFbxPath);
            }

            File.Copy(sourceFbxPath, tempFbxPath, overwrite: true);
            try
            {
                AssetDatabase.ImportAsset(tempFbxPath, ImportAssetOptions.ForceSynchronousImport);
                ModelImporter importer = (ModelImporter)AssetImporter.GetAtPath(tempFbxPath);
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.SaveAndReimport();

                AnimationClip sourceClip = AssetDatabase.LoadAllAssetsAtPath(tempFbxPath)
                    .OfType<AnimationClip>()
                    .FirstOrDefault(c => !c.name.StartsWith("__preview", StringComparison.Ordinal) && c.humanMotion);

                if (sourceClip == null)
                {
                    throw new InvalidOperationException($"Retargeted clip is not Humanoid: {sourceFbxPath}");
                }

                AnimationClip created = Object.Instantiate(sourceClip);
                created.name = outputName;
                AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(created);
                settings.loopTime = false;
                settings.loopBlend = false;
                AnimationUtility.SetAnimationClipSettings(created, settings);

                if (existing != null)
                {
                    AssetDatabase.DeleteAsset(outputPath);
                }

                AssetDatabase.CreateAsset(created, outputPath);
                Debug.Log($"[DeathAnimationSetup] Created {outputName}.anim (humanoid={created.humanMotion}, len={created.length:F2}s)");
                return created;
            }
            finally
            {
                AssetDatabase.DeleteAsset(tempFbxPath);
            }
        }

        static void ConfigureControllerDeathState(
            string controllerPath,
            string stateName,
            AnimationClip[] clips,
            Vector3 statePosition,
            bool addPostureAnyStateTransition)
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (controller == null)
            {
                throw new InvalidOperationException($"Missing AnimatorController: {controllerPath}");
            }

            EnsureFloatParameter(controller, DeathTypeParam, 0f);

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            AnimatorState state = sm.states
                .Select(s => s.state)
                .FirstOrDefault(s => s != null && s.name == stateName);

            if (state == null)
            {
                state = sm.AddState(stateName, statePosition);
            }

            // Clean up any previous blend tree sub-asset for this state so rebuilds are idempotent.
            if (state.motion is BlendTree oldTree && AssetDatabase.GetAssetPath(oldTree) == controllerPath)
            {
                Object.DestroyImmediate(oldTree, allowDestroyingAssets: true);
            }

            BlendTree tree = new()
            {
                name = stateName + "_BlendTree",
                blendType = BlendTreeType.Simple1D,
                blendParameter = DeathTypeParam,
                useAutomaticThresholds = false
            };

            AssetDatabase.AddObjectToAsset(tree, controller);

            for (int i = 0; i < clips.Length; i++)
            {
                tree.AddChild(clips[i], i);
            }

            state.motion = tree;
            state.speed = 1f;
            state.writeDefaultValues = true;
            state.iKOnFeet = false;

            if (addPostureAnyStateTransition)
            {
                AnimatorStateTransition transition = sm.anyStateTransitions
                    .FirstOrDefault(t => t != null && t.destinationState == state);

                if (transition == null)
                {
                    transition = sm.AddAnyStateTransition(state);
                }

                transition.hasExitTime = false;
                transition.duration = 0.12f;
                transition.canTransitionToSelf = false;
                transition.conditions = new[]
                {
                    new AnimatorCondition
                    {
                        mode = AnimatorConditionMode.Equals,
                        parameter = PostureParam,
                        threshold = PostureDead
                    }
                };
                EditorUtility.SetDirty(transition);
            }

            EditorUtility.SetDirty(tree);
            EditorUtility.SetDirty(state);
            EditorUtility.SetDirty(controller);
        }

        static void EnsureFloatParameter(AnimatorController controller, string paramName, float defaultValue)
        {
            if (controller.parameters.Any(p => p.name == paramName)) return;
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = paramName,
                type = AnimatorControllerParameterType.Float,
                defaultFloat = defaultValue
            });
        }
    }
}
