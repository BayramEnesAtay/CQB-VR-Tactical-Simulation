using System;
using System.Linq;
using CQB.Rescue;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace CQB.Editor
{
    public static class RescueNpcSetup
    {
        const string AssetsRoot = "Assets/_Project/";
        const string Output = AssetsRoot + "HostageRescue/";
        const string Mixamo = AssetsRoot + "Characters/Mixamo/";
        const string ScenePath = AssetsRoot + "Scenes/RescueEquipment.unity";

        public static void Build()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath);
            var hostage = UnityEngine.Object.FindFirstObjectByType<HostageDecision>();
            if (!hostage || !UnityEngine.Object.FindFirstObjectByType<RescueZone>())
                throw new InvalidOperationException("Missing hostage or rescue zone.");
            if (UnityEngine.Object.FindFirstObjectByType<EnemyScenarioActor>())
                throw new InvalidOperationException("Scene already contains a scenario NPC.");

            Vector3 origin = hostage.transform.position;
            Vector3 start = FindPoint(origin, 1.6f);
            var editorAvatar = AssetDatabase.LoadAssetAtPath<AnimatorController>(Mixamo + "VRPlayerAvatar.controller");
            var idle = editorAvatar.layers[0].stateMachine.defaultState.motion;
            var controller = AnimatorController.CreateAnimatorControllerAtPath(Output + "ScenarioNpc.controller");
            controller.AddParameter(new AnimatorControllerParameter { name = "WalkRate", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            var machine = controller.layers[0].stateMachine;
            var standing = machine.AddState("Idle");
            standing.motion = idle;
            standing.speed = 0;
            var walk = machine.AddState("Walk");
            walk.motion = AssetDatabase.LoadAllAssetsAtPath(Mixamo + "Animations/walking-normal.fbx")
                .OfType<AnimationClip>().First(c => !c.name.StartsWith("__preview"));
            walk.iKOnFeet = true;
            walk.speedParameter = "WalkRate";
            walk.speedParameterActive = true;
            machine.AddState("React").motion = AssetDatabase.LoadAssetAtPath<AnimationClip>(Output + "Mocap/FearReaction.anim");
            machine.AddState("Inactive").motion = AssetDatabase.LoadAssetAtPath<AnimationClip>(Output + "Mocap/Kneeling.anim");
            machine.AddState("Duck").motion = AssetDatabase.LoadAssetAtPath<AnimationClip>(Output + "Mocap/Ducking.anim");
            machine.AddState("Crouch").motion = AssetDatabase.LoadAssetAtPath<AnimationClip>(Output + "Mocap/Crouched.anim");
            machine.AddState("Recover").motion = AssetDatabase.LoadAssetAtPath<AnimationClip>(Output + "Mocap/Recovering.anim");
            var root = new GameObject("Scenario NPC");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Mixamo + "Dusman_TPose.fbx"), root.transform);
            var animator = model.GetComponent<Animator>();
            if (!animator || !animator.avatar || !animator.avatar.isHuman || !animator.avatar.isValid)
                throw new InvalidOperationException("NPC requires valid humanoid rig.");
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
            var capsule = root.AddComponent<CapsuleCollider>();
            capsule.height = 1.75f;
            capsule.radius = 0.25f;
            capsule.center = Vector3.up * capsule.height / 2;
            var agent = root.AddComponent<NavMeshAgent>();
            agent.height = capsule.height;
            agent.radius = capsule.radius;
            agent.speed = 1.2f;
            agent.stoppingDistance = 0.15f;
            root.AddComponent<EnemyScenarioActor>();
            var instance = PrefabUtility.SaveAsPrefabAssetAndConnect(root, Output + "ScenarioNpc.prefab", InteractionMode.AutomatedAction);
            if (!instance) throw new InvalidOperationException("Prefab save failed.");
            root.transform.position = start;
            PrefabUtility.RecordPrefabInstancePropertyModifications(root.transform);
            var marker = new GameObject("NPC Movement Marker");
            marker.transform.position = FindPoint(start, 1.2f);
            var actor = root.GetComponent<EnemyScenarioActor>();
            actor.marker = marker.transform;
            PrefabUtility.RecordPrefabInstancePropertyModifications(actor);
            var perception = root.GetComponent<EnemyPerception>();
            perception.SetTargetProvider(UnityEngine.Object.FindFirstObjectByType<SceneTargetProvider>());
            PrefabUtility.RecordPrefabInstancePropertyModifications(perception);
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Scene save failed.");
        }

        public static void AddOptionalNpc()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath);
            var actors = UnityEngine.Object.FindObjectsByType<EnemyScenarioActor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (actors.Length != 1 || !actors[0].marker)
                throw new InvalidOperationException("Expected exactly one configured NPC.");
            var first = actors[0];
            // Reuse the separate marker route validated by the two-instance Play Mode test.
            var offset = Vector3.forward * 4f;
            if (!NavMesh.SamplePosition(first.transform.position + offset, out var start, 0.45f, NavMesh.AllAreas) ||
                !NavMesh.SamplePosition(first.marker.position + offset, out var goal, 0.45f, NavMesh.AllAreas) ||
                NavMesh.Raycast(start.position, goal.position, out _, NavMesh.AllAreas))
                throw new InvalidOperationException("Second marker route unavailable.");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Output + "ScenarioNpc.prefab");
            var root = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            root.name = "Scenario NPC (Optional)";
            root.transform.position = start.position;
            root.SetActive(false);
            var marker = new GameObject("NPC Movement Marker (Optional)");
            marker.transform.position = goal.position;
            var actor = root.GetComponent<EnemyScenarioActor>();
            actor.marker = marker.transform;
            var perception = root.GetComponent<EnemyPerception>();
            perception.SetTargetProvider(first.GetComponent<EnemyPerception>().TargetProvider);
            PrefabUtility.RecordPrefabInstancePropertyModifications(root);
            PrefabUtility.RecordPrefabInstancePropertyModifications(root.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(actor);
            PrefabUtility.RecordPrefabInstancePropertyModifications(perception);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Scene save failed.");
        }

        static Vector3 FindPoint(Vector3 origin, float distance)
        {
            foreach (Vector3 direction in new[] {Vector3.right, Vector3.forward, Vector3.left, Vector3.back})
            {
                if (!NavMesh.SamplePosition(origin + direction * distance, out var hit, 0.6f, NavMesh.AllAreas)) continue;
                if (!NavMesh.SamplePosition(origin, out var from, 0.6f, NavMesh.AllAreas)) continue;
                if (!NavMesh.Raycast(from.position, hit.position, out _, NavMesh.AllAreas)) return hit.position;
            }
            throw new InvalidOperationException("No nearby connected NavMesh point.");
        }
    }
}
