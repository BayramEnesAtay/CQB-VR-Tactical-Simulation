using System;
using System.IO;
using System.Linq;
using CQB.Rescue;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Object = UnityEngine.Object;

namespace CQB.Editor
{
    public static class RescueCombatSetup
    {
        const string Root = "Assets/_Project/";
        const string Output = Root + "HostageRescue/";
        const string Mixamo = Root + "Characters/Mixamo/";
        const string ScenePath = Root + "Scenes/RescueEquipment.unity";
        const string RiflePath = "Assets/ThirdParty/Low Poly Weapons VOL.1/Prefabs/AK74.prefab";

        public static void Build()
        {
            var aim = HumanoidClip(Mixamo + "Swat_RifleAimingIdle_noskin.fbx", "CombatAim", true);
            var walk = HumanoidClip(Mixamo + "Animations/walking-withrifle-noaim.fbx", "CombatWalk", true);
            var defeated = HumanoidClip(Mixamo + "Animations/deathfromfront.fbx", "CombatDefeated", false, false);
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Output + "ScenarioNpc.controller");
            var machine = controller.layers[0].stateMachine;
            SetMotion(machine, "Aim", aim);
            SetMotion(machine, "Walk", walk);
            SetMotion(machine, "Defeated", defeated);
            EditorUtility.SetDirty(controller);

            var npc = PrefabUtility.LoadPrefabContents(Output + "ScenarioNpc.prefab");
            try
            {
                var health = GetOrAdd<Health>(npc);
                GetOrAdd<WeaponDamageSource>(npc).Configure(health, 15f, ShotSourceKind.Enemy);
                var combat = GetOrAdd<EnemyCombat>(npc);
                var animator = npc.GetComponentInChildren<Animator>();
                var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                if (!hand) throw new InvalidOperationException("NPC right-hand bone missing.");

                var visual = hand.Find("NPC Rifle");
                if (!visual)
                {
                    Quaternion localRotation;
                    Vector3 handScale;
                    AnimationMode.StartAnimationMode();
                    try
                    {
                        AnimationMode.BeginSampling();
                        AnimationMode.SampleAnimationClip(animator.gameObject, aim, Mathf.Min(0.2f, aim.length));
                        AnimationMode.EndSampling();
                        // The existing AK74 model points along local -Z.
                        localRotation = Quaternion.Inverse(hand.rotation) * npc.transform.rotation * Quaternion.Euler(0, 180f, 0);
                        handScale = hand.lossyScale;
                    }
                    finally { AnimationMode.StopAnimationMode(); }

                    var rifle = AssetDatabase.LoadAssetAtPath<GameObject>(RiflePath);
                    visual = ((GameObject)PrefabUtility.InstantiatePrefab(rifle, hand)).transform;
                    visual.name = "NPC Rifle";
                    visual.localRotation = localRotation;
                    visual.localScale = new Vector3(1f / handScale.x, 1f / handScale.y, 1f / handScale.z);
                    var grip = new Vector3(0.0128f, -0.0972f, -0.065f);
                    visual.localPosition = -(visual.localRotation * Vector3.Scale(grip, visual.localScale));
                }
                if (visual.GetComponentInChildren<Collider>(true) || visual.GetComponentInChildren<XRGrabInteractable>(true))
                    throw new InvalidOperationException("NPC rifle must contain only rendering assets.");
                var muzzle = visual.Find("NPC Muzzle");
                if (!muzzle)
                {
                    muzzle = new GameObject("NPC Muzzle").transform;
                    muzzle.SetParent(visual, false);
                    muzzle.localPosition = new Vector3(-0.0009f, -0.0045f, -0.4641f);
                    muzzle.localRotation = Quaternion.Euler(0f, 180f, 0f);
                }

                var audio = GetOrAdd<AudioSource>(npc);
                audio.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "Voice/Sound_Ideas,_AK-47_Single_Shot_01_-_Single_shot_from_an_AK-47_assault_rifle.mp3");
                audio.playOnAwake = false;
                audio.spatialBlend = 1f;
                audio.maxDistance = 20f;
                var shotAudio = GetOrAdd<WeaponAudio>(npc);
                shotAudio.source = audio;
                shotAudio.maxVoices = 4;
                combat.Configure(muzzle, shotAudio);
                npc.GetComponent<EnemyAnimation>().ConfigureWeapon(visual);

                var actor = new SerializedObject(npc.GetComponent<EnemyScenarioActor>());
                var priorities = actor.FindProperty("autonomousPriorities");
                if (!Enumerable.Range(0, priorities.arraySize).Any(i => priorities.GetArrayElementAtIndex(i).intValue == (int)EnemyAction.Engage))
                {
                    priorities.InsertArrayElementAtIndex(0);
                    priorities.GetArrayElementAtIndex(0).intValue = (int)EnemyAction.Engage;
                    actor.ApplyModifiedPropertiesWithoutUndo();
                }
                PrefabUtility.SaveAsPrefabAsset(npc, Output + "ScenarioNpc.prefab");
            }
            finally { PrefabUtility.UnloadPrefabContents(npc); }

            var hostage = PrefabUtility.LoadPrefabContents(Output + "Hostage.prefab");
            try
            {
                GetOrAdd<Health>(hostage);
                PrefabUtility.SaveAsPrefabAsset(hostage, Output + "Hostage.prefab");
            }
            finally { PrefabUtility.UnloadPrefabContents(hostage); }

            var scene = EditorSceneManager.OpenScene(ScenePath);
            var provider = Object.FindFirstObjectByType<SceneTargetProvider>();
            if (!provider || !provider.TryGetTarget(scene, out var player, out _))
                throw new InvalidOperationException("Rescue player binding missing.");
            var playerHealth = GetOrAdd<Health>(player.gameObject);
            var rifles = Object.FindObjectsByType<AutomaticFire>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var pistols = Object.FindObjectsByType<SilahScript>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (rifles.Length != 1 || pistols.Length != 2) throw new InvalidOperationException("Unexpected rescue weapon count.");
            foreach (var rifle in rifles) GetOrAdd<WeaponDamageSource>(rifle.gameObject).Configure(playerHealth, 30f);
            foreach (var pistol in pistols) GetOrAdd<WeaponDamageSource>(pistol.gameObject).Configure(playerHealth, 25f);
            foreach (var actor in Object.FindObjectsByType<EnemyScenarioActor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (!actor.GetComponent<EnemyCombat>() || !actor.GetComponent<Health>())
                    throw new InvalidOperationException("NPC instance did not inherit combat components.");
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Rescue combat scene save failed.");
            AssetDatabase.SaveAssets();
            Debug.Log("RESCUE COMBAT SETUP PASS");
        }

        private static T GetOrAdd<T>(GameObject root) where T : Component =>
            root.TryGetComponent<T>(out var existing) ? existing : root.AddComponent<T>();

        private static void SetMotion(AnimatorStateMachine machine, string name, AnimationClip clip)
        {
            var state = machine.states.Select(entry => entry.state).FirstOrDefault(item => item.name == name);
            if (!state) state = machine.AddState(name);
            state.motion = clip;
            EditorUtility.SetDirty(state);
        }

        // Retarget a copy of the source so generic clips used by the existing test controller are preserved.
        private static AnimationClip HumanoidClip(string source, string name, bool loop, bool copySwatAvatar = true)
        {
            var output = Output + name + ".anim";
            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(output);
            if (existing) return existing;

            string temporary = Output + name + "_Retarget.fbx";
            if (File.Exists(temporary)) throw new InvalidOperationException("Unexpected temporary clip source: " + temporary);
            File.Copy(source, temporary);
            try
            {
                AssetDatabase.ImportAsset(temporary, ImportAssetOptions.ForceSynchronousImport);
                var importer = (ModelImporter)AssetImporter.GetAtPath(temporary);
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = copySwatAvatar ? ModelImporterAvatarSetup.CopyFromOther : ModelImporterAvatarSetup.CreateFromThisModel;
                if (copySwatAvatar)
                    importer.sourceAvatar = AssetDatabase.LoadAllAssetsAtPath(Mixamo + "Swat_TPose.fbx").OfType<Avatar>().First(a => a.isHuman && a.isValid);
                importer.SaveAndReimport();
                var sourceClip = AssetDatabase.LoadAllAssetsAtPath(temporary).OfType<AnimationClip>()
                    .First(c => !c.name.StartsWith("__preview") && c.humanMotion);
                var clip = Object.Instantiate(sourceClip);
                clip.name = name;
                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = loop;
                settings.loopBlend = loop;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                AssetDatabase.CreateAsset(clip, output);
                Debug.Log($"COMBAT CLIP {name}: humanoid={clip.humanMotion} duration={clip.length:F2}s loop={loop}");
                return clip;
            }
            finally { AssetDatabase.DeleteAsset(temporary); }
        }
    }
}
