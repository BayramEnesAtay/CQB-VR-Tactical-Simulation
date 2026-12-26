using System;
using System.IO;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using Object = UnityEngine.Object;

namespace CQB.Editor
{
    public static class PlayerSprintSetup
    {
        public const string WalkSourceFbxPath = "Assets/_Project/Characters/Mixamo/Animations/walking-normal.fbx";
        public const string RunClipAssetPath = "Assets/_Project/Characters/Mixamo/Animations/player-run.anim";
        public const string AvatarControllerPath = "Assets/_Project/Characters/Mixamo/VRPlayerAvatar.controller";

        static readonly string[] TargetScenes =
        {
            "Assets/_Project/Scenes/RescueEquipment.unity",
            "Assets/_Project/Scenes/TirShootingRange_Scene.unity",
            "Assets/_Project/Scenes/SampleScene.unity"
        };

        [MenuItem("Tools/CQB VR/Oyuncu koşu sistemini hazırla")]
        public static void Build()
        {
            AnimationClip runClip = CreateOrUpdateRunClip();
            UpdateAvatarController(runClip);

            int updatedScenes = 0;
            for (int i = 0; i < TargetScenes.Length; i++)
            {
                string scenePath = TargetScenes[i];
                if (!File.Exists(scenePath))
                {
                    Debug.LogWarning($"[PlayerSprintSetup] Scene not found, skipping: {scenePath}");
                    continue;
                }

                Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                if (!scene.IsValid()) continue;

                if (AttachSprintControllerToScene(scene))
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    if (!EditorSceneManager.SaveScene(scene))
                    {
                        throw new InvalidOperationException($"Failed to save scene: {scenePath}");
                    }
                    updatedScenes++;
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"PLAYER SPRINT SETUP PASS: clip={RunClipAssetPath}, controller={AvatarControllerPath}, scenesUpdated={updatedScenes}");
        }

        static AnimationClip CreateOrUpdateRunClip()
        {
            Object[] fbxAssets = AssetDatabase.LoadAllAssetsAtPath(WalkSourceFbxPath);
            AnimationClip sourceClip = null;
            for (int i = 0; i < fbxAssets.Length; i++)
            {
                if (fbxAssets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                {
                    sourceClip = clip;
                    break;
                }
            }

            if (sourceClip == null)
            {
                throw new InvalidOperationException($"No AnimationClip found inside {WalkSourceFbxPath}");
            }

            AnimationClip runClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(RunClipAssetPath);
            bool isNew = runClip == null;
            if (isNew)
            {
                runClip = new AnimationClip { name = "player-run" };
            }
            else
            {
                runClip.ClearCurves();
            }

            const float cadenceSpeedup = 1.55f;
            const float strideAmplify = 1.32f;

            EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(sourceClip);
            for (int i = 0; i < bindings.Length; i++)
            {
                EditorCurveBinding binding = bindings[i];
                AnimationCurve srcCurve = AnimationUtility.GetEditorCurve(sourceClip, binding);
                if (srcCurve == null) continue;

                string prop = binding.propertyName;
                bool amplify = prop.Contains("Upper Leg", StringComparison.Ordinal) ||
                               prop.Contains("Lower Leg", StringComparison.Ordinal) ||
                               prop.Contains("Foot", StringComparison.Ordinal) ||
                               prop.Contains("Arm", StringComparison.Ordinal) ||
                               prop.Contains("Forearm", StringComparison.Ordinal);
                bool leanForward = prop == "Spine Front-Back" || prop == "Chest Front-Back";

                Keyframe[] srcKeys = srcCurve.keys;
                Keyframe[] dstKeys = new Keyframe[srcKeys.Length];
                for (int k = 0; k < srcKeys.Length; k++)
                {
                    Keyframe kf = srcKeys[k];
                    float val = kf.value;
                    if (amplify) val *= strideAmplify;
                    if (leanForward) val += 0.10f;

                    dstKeys[k] = new Keyframe(
                        kf.time / cadenceSpeedup,
                        val,
                        kf.inTangent * (amplify ? strideAmplify : 1f) * cadenceSpeedup,
                        kf.outTangent * (amplify ? strideAmplify : 1f) * cadenceSpeedup,
                        kf.inWeight,
                        kf.outWeight);
                }

                AnimationCurve dstCurve = new AnimationCurve(dstKeys)
                {
                    preWrapMode = srcCurve.preWrapMode,
                    postWrapMode = srcCurve.postWrapMode
                };
                AnimationUtility.SetEditorCurve(runClip, binding, dstCurve);
            }

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(sourceClip);
            settings.loopTime = true;
            settings.stopTime = sourceClip.length / cadenceSpeedup;
            AnimationUtility.SetAnimationClipSettings(runClip, settings);

            if (isNew)
            {
                AssetDatabase.CreateAsset(runClip, RunClipAssetPath);
            }
            else
            {
                EditorUtility.SetDirty(runClip);
            }

            return runClip;
        }

        static void UpdateAvatarController(AnimationClip runClip)
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(AvatarControllerPath);
            if (controller == null)
            {
                throw new InvalidOperationException($"Missing AnimatorController: {AvatarControllerPath}");
            }

            bool hasRunRate = false;
            AnimatorControllerParameter[] parameters = controller.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].name == "RunRate")
                {
                    hasRunRate = true;
                    break;
                }
            }

            if (!hasRunRate)
            {
                controller.AddParameter(new AnimatorControllerParameter
                {
                    name = "RunRate",
                    type = AnimatorControllerParameterType.Float,
                    defaultFloat = 1f
                });
            }

            AnimatorControllerLayer[] layers = controller.layers;
            if (layers == null || layers.Length == 0)
            {
                throw new InvalidOperationException($"AnimatorController has no Base Layer: {AvatarControllerPath}");
            }

            if (!layers[0].iKPass)
            {
                layers[0].iKPass = true;
                controller.layers = layers;
            }

            AnimatorStateMachine sm = layers[0].stateMachine;
            AnimatorState runState = null;
            ChildAnimatorState[] states = sm.states;
            for (int i = 0; i < states.Length; i++)
            {
                if (states[i].state != null && states[i].state.name == "Running")
                {
                    runState = states[i].state;
                    break;
                }
            }

            if (runState == null)
            {
                runState = sm.AddState("Running", new Vector3(540f, 160f, 0f));
            }

            runState.motion = runClip;
            runState.speed = 1f;
            runState.speedParameterActive = true;
            runState.speedParameter = "RunRate";
            runState.iKOnFeet = false;

            EditorUtility.SetDirty(runState);
            EditorUtility.SetDirty(controller);
        }

        static bool AttachSprintControllerToScene(Scene scene)
        {
            XROrigin xrOrigin = Object.FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
            GameObject targetRoot = xrOrigin != null ? xrOrigin.gameObject : null;
            ContinuousMoveProvider[] movers = Object.FindObjectsByType<ContinuousMoveProvider>(FindObjectsInactive.Include, FindObjectsSortMode.None);

            // Prefer the gameplay mover (highest non-zero speed under the XR Origin, e.g. 2.5 m/s over slow 1.0 m/s duplicate).
            ContinuousMoveProvider chosenMover = null;
            for (int i = 0; i < movers.Length; i++)
            {
                ContinuousMoveProvider m = movers[i];
                if (m == null || m.gameObject.scene != scene || !m.enabled || !m.gameObject.activeInHierarchy) continue;
                if (chosenMover == null || m.moveSpeed > chosenMover.moveSpeed)
                {
                    chosenMover = m;
                }
            }

            if (chosenMover == null)
            {
                for (int i = 0; i < movers.Length; i++)
                {
                    ContinuousMoveProvider m = movers[i];
                    if (m != null && m.gameObject.scene == scene)
                    {
                        chosenMover = m;
                        break;
                    }
                }
            }

            if (targetRoot == null && chosenMover != null)
            {
                targetRoot = chosenMover.transform.root.gameObject;
            }

            if (targetRoot == null || chosenMover == null)
            {
                Debug.LogWarning($"[PlayerSprintSetup] No XROrigin/ContinuousMoveProvider found in {scene.path}");
                return false;
            }

            VRSprintController sprint = targetRoot.GetComponent<VRSprintController>();
            if (sprint == null)
            {
                sprint = targetRoot.AddComponent<VRSprintController>();
            }

            sprint.moveProvider = chosenMover;
            sprint.sprintMultiplier = 1.65f;
            sprint.speedBlendRate = 10f;
            sprint.moveStickThreshold = 0.15f;
            sprint.enableKeyboardShift = true;

            EditorUtility.SetDirty(sprint);
            EditorUtility.SetDirty(targetRoot);
            Debug.Log($"[PlayerSprintSetup] Wired VRSprintController on '{targetRoot.name}' -> '{chosenMover.name}' (baseSpeed={chosenMover.moveSpeed:F2}) in {scene.name}");
            return true;
        }
    }
}
