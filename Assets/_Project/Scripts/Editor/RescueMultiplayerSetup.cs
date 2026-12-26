using System;
using System.IO;
using CQB.Rescue;
using CQB.Rescue.Coop;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations.Rigging;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Object = UnityEngine.Object;

namespace CQB.Editor
{
    public static class RescueMultiplayerSetup
    {
        public const string ConfigAssetPath = "Assets/_Project/HostageRescue/RescueMultiplayerConfig.asset";
        public const string CoopPlayerPrefabPath = "Assets/_Project/HostageRescue/CoopPlayer.prefab";
        public const string WorldSyncPrefabPath = "Assets/_Project/HostageRescue/RescueWorldSync.prefab";
        public const string RescueScenePath = "Assets/_Project/Scenes/RescueEquipment.unity";
        const string KeypadAlphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        const string DefaultNetworkPrefabsPath = "Assets/DefaultNetworkPrefabs.asset";
        const string HeadMaterialPath = "Assets/_Project/Materials/Swat_Head.mat";
        const string BodyMaterialPath = "Assets/_Project/Materials/Swat_Body.mat";
        const string AvatarFbxPath = "Assets/_Project/Characters/Mixamo/Swat_TPose.fbx";
        const string AvatarControllerPath = "Assets/_Project/Characters/Mixamo/VRPlayerAvatar.controller";
        const string M1911PrefabPath = "Assets/_Project/Prefabs/M1911.prefab";
        const string AK74PrefabPath = "Assets/_Project/Prefabs/AK74.prefab";
        const string PanelMaterialPath = "Assets/_Project/Materials/CQB_Wall_Concrete.mat";
        const string ButtonMaterialPath = "Assets/_Project/Materials/Siper.mat";
        const string RootObjectName = "RescueMultiplayer_Root";
        const string LobbyPanelName = "CoopLobbyPanel";

        [MenuItem("Tools/CQB VR/Çok oyunculu altyapıyı hazırla")]
        public static void Build()
        {
            RescueMultiplayerConfig config = CreateOrUpdateConfig();
            GameObject coopPlayerPrefab = CreateOrUpdateCoopPlayerPrefab(config);
            GameObject worldSyncPrefab = CreateOrUpdateWorldSyncPrefab();
            NetworkPrefabsList prefabsList = EnsureNetworkPrefabRegistered(coopPlayerPrefab);
            EnsureNetworkPrefabRegistered(worldSyncPrefab);

            Scene scene = EditorSceneManager.OpenScene(RescueScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                throw new InvalidOperationException($"Could not open scene: {RescueScenePath}");
            }

            GameObject root = FindOrCreateRoot(scene);

            UnityTransport transport = GetOrAddComponent<UnityTransport>(root);
            NetworkManager networkManager = GetOrAddComponent<NetworkManager>(root);
            RescueSessionManager sessionManager = GetOrAddComponent<RescueSessionManager>(root);

            if (networkManager.NetworkConfig == null)
            {
                networkManager.NetworkConfig = new NetworkConfig();
            }

            networkManager.NetworkConfig.NetworkTransport = transport;
            networkManager.NetworkConfig.PlayerPrefab = coopPlayerPrefab;
            networkManager.NetworkConfig.TickRate = 30;
            networkManager.NetworkConfig.EnableSceneManagement = true;

            if (networkManager.NetworkConfig.Prefabs == null)
            {
                networkManager.NetworkConfig.Prefabs = new NetworkPrefabs();
            }

            var lists = networkManager.NetworkConfig.Prefabs.NetworkPrefabsLists;
            lists.RemoveAll(item => item == null);
            if (!lists.Contains(prefabsList))
            {
                lists.Add(prefabsList);
            }

            sessionManager.config = config;
            sessionManager.networkManager = networkManager;
            sessionManager.worldSyncPrefab = worldSyncPrefab;

            BuildOrReplaceLobbyPanel(scene, sessionManager);

            EditorUtility.SetDirty(config);
            EditorUtility.SetDirty(prefabsList);
            EditorUtility.SetDirty(transport);
            EditorUtility.SetDirty(networkManager);
            EditorUtility.SetDirty(sessionManager);

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                throw new InvalidOperationException($"Failed to save scene: {RescueScenePath}");
            }

            Debug.Log("MULTIPLAYER SETUP PASS: NGO 2.14.0, maxPlayers=4, tickRate=30, CoopPlayer+WorldSync registered");
        }

        static RescueMultiplayerConfig CreateOrUpdateConfig()
        {
            EnsureParentDirectory(ConfigAssetPath);

            RescueMultiplayerConfig config = AssetDatabase.LoadAssetAtPath<RescueMultiplayerConfig>(ConfigAssetPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<RescueMultiplayerConfig>();
                AssetDatabase.CreateAsset(config, ConfigAssetPath);
            }

            config.maxPlayers = 4;
            config.poseSendRateHz = 25f;
            config.interpolationSpeed = 16f;
            config.positionEpsilon = 0.005f;
            config.angleEpsilon = 0.5f;
            config.defaultDirectPort = 7777;
            config.spawnOffsets = new[]
            {
                new Vector3(0f, 0f, 0f),
                new Vector3(-1.1f, 0f, 0f),
                new Vector3(1.1f, 0f, 0f),
                new Vector3(-2.2f, 0f, 0f)
            };

            EditorUtility.SetDirty(config);
            return config;
        }

        static GameObject CreateOrUpdateCoopPlayerPrefab(RescueMultiplayerConfig config)
        {
            EnsureParentDirectory(CoopPlayerPrefabPath);

            GameObject avatarFbx = AssetDatabase.LoadAssetAtPath<GameObject>(AvatarFbxPath);
            if (avatarFbx == null)
            {
                throw new InvalidOperationException($"Missing avatar FBX: {AvatarFbxPath}");
            }

            RuntimeAnimatorController avatarController =
                AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(AvatarControllerPath);
            if (avatarController == null)
            {
                throw new InvalidOperationException($"Missing avatar animator controller: {AvatarControllerPath}");
            }

            EnsureAnimatorIkPass(avatarController);

            Material headMat = AssetDatabase.LoadAssetAtPath<Material>(HeadMaterialPath);
            Material bodyMat = AssetDatabase.LoadAssetAtPath<Material>(BodyMaterialPath);

            GameObject tempRoot = new GameObject("CoopPlayer");
            try
            {
                tempRoot.AddComponent<NetworkObject>();
                RescueCoopPlayer coopPlayer = tempRoot.AddComponent<RescueCoopPlayer>();
                coopPlayer.config = config;

                Transform headTarget = CreateEmptyTarget(tempRoot.transform, "HeadTarget", new Vector3(0f, 1.6f, 0f));
                Transform leftHandTarget = CreateEmptyTarget(tempRoot.transform, "LeftHandTarget", new Vector3(-0.28f, 1.2f, 0.28f));
                Transform rightHandTarget = CreateEmptyTarget(tempRoot.transform, "RightHandTarget", new Vector3(0.28f, 1.2f, 0.28f));

                Transform leftWristTarget = CreateEmptyTarget(leftHandTarget, "LeftWristTarget", Vector3.zero);
                leftWristTarget.localRotation = Quaternion.Euler(0f, 90f, 90f);
                Transform rightWristTarget = CreateEmptyTarget(rightHandTarget, "RightWristTarget", Vector3.zero);
                rightWristTarget.localRotation = Quaternion.Euler(0f, -90f, -90f);

                GameObject avatarGo = (GameObject)PrefabUtility.InstantiatePrefab(avatarFbx, tempRoot.transform);
                avatarGo.name = "AvatarVisual";
                avatarGo.transform.localPosition = Vector3.zero;
                avatarGo.transform.localRotation = Quaternion.identity;
                avatarGo.transform.localScale = Vector3.one;

                Animator animator = GetOrAddComponent<Animator>(avatarGo);
                animator.runtimeAnimatorController = avatarController;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

                SkinnedMeshRenderer[] renderers = avatarGo.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    SkinnedMeshRenderer smr = renderers[i];
                    smr.gameObject.SetActive(true);
                    smr.updateWhenOffscreen = false;

                    if (smr.name == "Soldier_body" && bodyMat != null)
                    {
                        smr.sharedMaterial = bodyMat;
                    }
                    else if (smr.name == "Soldier_head" && bodyMat != null && headMat != null)
                    {
                        smr.sharedMaterials = smr.sharedMaterials.Length >= 2
                            ? new[] { bodyMat, headMat }
                            : new[] { headMat };
                    }
                }

                Transform headBone = FindDeepChild(avatarGo.transform, "mixamorig:Head");
                Transform leftArm = FindDeepChild(avatarGo.transform, "mixamorig:LeftArm");
                Transform leftForeArm = FindDeepChild(avatarGo.transform, "mixamorig:LeftForeArm");
                Transform leftHand = FindDeepChild(avatarGo.transform, "mixamorig:LeftHand");
                Transform rightArm = FindDeepChild(avatarGo.transform, "mixamorig:RightArm");
                Transform rightForeArm = FindDeepChild(avatarGo.transform, "mixamorig:RightForeArm");
                Transform rightHand = FindDeepChild(avatarGo.transform, "mixamorig:RightHand");

                if (headBone == null || leftArm == null || leftForeArm == null || leftHand == null ||
                    rightArm == null || rightForeArm == null || rightHand == null)
                {
                    throw new InvalidOperationException("Swat_TPose.fbx is missing expected mixamorig humanoid bones.");
                }

                headBone.localScale = Vector3.one;

                Transform leftElbowHint = CreateEmptyTarget(avatarGo.transform, "LeftElbowHint", new Vector3(-0.42f, 1.15f, 0f));
                Transform rightElbowHint = CreateEmptyTarget(avatarGo.transform, "RightElbowHint", new Vector3(0.42f, 1.15f, 0f));

                RigBuilder rigBuilder = GetOrAddComponent<RigBuilder>(avatarGo);
                GameObject rigGo = new GameObject("Rig 1");
                rigGo.transform.SetParent(avatarGo.transform, false);
                Rig rig = rigGo.AddComponent<Rig>();
                rig.weight = 1f;

                TwoBoneIKConstraint leftIk = CreateTwoBoneIk(rigGo.transform, "LeftArm_IK", leftArm, leftForeArm, leftHand, leftWristTarget, leftElbowHint);
                TwoBoneIKConstraint rightIk = CreateTwoBoneIk(rigGo.transform, "RightArm_IK", rightArm, rightForeArm, rightHand, rightWristTarget, rightElbowHint);

                rigBuilder.layers.Clear();
                rigBuilder.layers.Add(new RigLayer(rig, true));

                RemoteCoopAvatarDriver driver = avatarGo.AddComponent<RemoteCoopAvatarDriver>();
                driver.headTarget = headTarget;
                driver.leftHandTarget = leftHandTarget;
                driver.rightHandTarget = rightHandTarget;
                driver.animator = animator;
                driver.headBone = headBone;
                driver.leftArm = leftIk;
                driver.rightArm = rightIk;
                driver.avatarRenderers = renderers;
                driver.bodyOffset = new Vector3(0f, 0f, -0.15f);
                driver.alignBodyToTrackedHeight = true;
                driver.referenceEyeHeight = 1.6f;
                driver.maximumCrouchDepth = 0.7f;

                coopPlayer.headVisual = headTarget;
                coopPlayer.leftHandVisual = leftHandTarget;
                coopPlayer.rightHandVisual = rightHandTarget;
                coopPlayer.avatarRoot = avatarGo;
                coopPlayer.avatarDriver = driver;

                coopPlayer.leftHeldM1911 = CreateCosmeticWeaponVisual(leftHandTarget, "LeftHeldM1911", M1911PrefabPath);
                coopPlayer.leftHeldAK74 = CreateCosmeticWeaponVisual(leftHandTarget, "LeftHeldAK74", AK74PrefabPath);
                coopPlayer.rightHeldM1911 = CreateCosmeticWeaponVisual(rightHandTarget, "RightHeldM1911", M1911PrefabPath);
                coopPlayer.rightHeldAK74 = CreateCosmeticWeaponVisual(rightHandTarget, "RightHeldAK74", AK74PrefabPath);

                GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(tempRoot, CoopPlayerPrefabPath);
                if (savedPrefab == null)
                {
                    throw new InvalidOperationException($"Failed to save prefab: {CoopPlayerPrefabPath}");
                }

                return savedPrefab;
            }
            finally
            {
                Object.DestroyImmediate(tempRoot);
            }
        }

        static GameObject CreateOrUpdateWorldSyncPrefab()
        {
            EnsureParentDirectory(WorldSyncPrefabPath);

            GameObject tempRoot = new GameObject("RescueWorldSync");
            try
            {
                tempRoot.AddComponent<NetworkObject>();
                tempRoot.AddComponent<RescueWorldSync>();
                tempRoot.AddComponent<RescueCombatSync>();
                tempRoot.AddComponent<RescueNpcSync>();
                tempRoot.AddComponent<CoopDownedHud>();

                GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(tempRoot, WorldSyncPrefabPath);
                if (savedPrefab == null)
                {
                    throw new InvalidOperationException($"Failed to save prefab: {WorldSyncPrefabPath}");
                }

                return savedPrefab;
            }
            finally
            {
                Object.DestroyImmediate(tempRoot);
            }
        }

        static void EnsureAnimatorIkPass(RuntimeAnimatorController controller)
        {
            if (controller is not AnimatorController animatorController) return;
            AnimatorControllerLayer[] layers = animatorController.layers;
            if (layers == null || layers.Length == 0) return;
            if (!layers[0].iKPass)
            {
                layers[0].iKPass = true;
                animatorController.layers = layers;
                EditorUtility.SetDirty(animatorController);
            }
        }

        static Transform CreateEmptyTarget(Transform parent, string name, Vector3 localPosition)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.identity;
            return go.transform;
        }

        static TwoBoneIKConstraint CreateTwoBoneIk(
            Transform parent,
            string name,
            Transform root,
            Transform mid,
            Transform tip,
            Transform target,
            Transform hint)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            TwoBoneIKConstraint ik = go.AddComponent<TwoBoneIKConstraint>();
            var data = ik.data;
            data.root = root;
            data.mid = mid;
            data.tip = tip;
            data.target = target;
            data.hint = hint;
            data.targetPositionWeight = 1f;
            data.targetRotationWeight = 1f;
            data.hintWeight = 1f;
            data.maintainTargetPositionOffset = false;
            data.maintainTargetRotationOffset = false;
            ik.data = data;
            ik.weight = 0f;
            return ik;
        }

        static GameObject CreateCosmeticWeaponVisual(Transform handTarget, string name, string prefabPath)
        {
            GameObject sourcePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (sourcePrefab == null)
            {
                throw new InvalidOperationException($"Missing weapon prefab: {prefabPath}");
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(sourcePrefab);
            if (PrefabUtility.IsPartOfPrefabInstance(instance))
            {
                PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }

            instance.name = name;

            Vector3 attachPosInRoot = Vector3.zero;
            Quaternion attachRotInRoot = Quaternion.identity;
            XRGrabInteractable grab = instance.GetComponent<XRGrabInteractable>();
            if (grab != null && grab.attachTransform != null)
            {
                attachPosInRoot = instance.transform.InverseTransformPoint(grab.attachTransform.position);
                attachRotInRoot = Quaternion.Inverse(instance.transform.rotation) * grab.attachTransform.rotation;
            }

            Transform[] allTransforms = instance.GetComponentsInChildren<Transform>(true);
            for (int i = allTransforms.Length - 1; i >= 0; i--)
            {
                Transform tr = allTransforms[i];
                if (tr == null || tr == instance.transform) continue;
                if (tr.name == "CINEMA_4D_Editor" || tr.GetComponent<Camera>() != null)
                {
                    Object.DestroyImmediate(tr.gameObject);
                }
            }

            StripToVisualOnly(instance);

            Quaternion invRot = Quaternion.Inverse(attachRotInRoot);
            Vector3 invPos = -(invRot * attachPosInRoot);
            instance.transform.SetParent(handTarget, false);
            instance.transform.localRotation = invRot;
            instance.transform.localPosition = invPos;
            instance.transform.localScale = Vector3.one;
            instance.SetActive(false);
            return instance;
        }

        static void StripToVisualOnly(GameObject root)
        {
            for (int pass = 0; pass < 8; pass++)
            {
                bool removedAny = false;
                Component[] components = root.GetComponentsInChildren<Component>(true);

                // Pass order: MonoBehaviours first, then non-visual Unity components.
                for (int i = components.Length - 1; i >= 0; i--)
                {
                    Component comp = components[i];
                    if (comp == null || comp is Transform || comp is MeshFilter || comp is MeshRenderer) continue;
                    if (comp is MonoBehaviour)
                    {
                        Object.DestroyImmediate(comp);
                        removedAny = true;
                    }
                }

                components = root.GetComponentsInChildren<Component>(true);
                for (int i = components.Length - 1; i >= 0; i--)
                {
                    Component comp = components[i];
                    if (comp == null || comp is Transform || comp is MeshFilter || comp is MeshRenderer) continue;
                    Object.DestroyImmediate(comp);
                    removedAny = true;
                }

                if (!removedAny) break;
            }
        }

        static Transform FindDeepChild(Transform parent, string targetName)
        {
            if (parent == null) return null;
            if (parent.name == targetName) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform found = FindDeepChild(parent.GetChild(i), targetName);
                if (found != null) return found;
            }
            return null;
        }

        static NetworkPrefabsList EnsureNetworkPrefabRegistered(GameObject coopPlayerPrefab)
        {
            NetworkPrefabsList prefabsList = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(DefaultNetworkPrefabsPath);
            if (prefabsList == null)
            {
                prefabsList = ScriptableObject.CreateInstance<NetworkPrefabsList>();
                AssetDatabase.CreateAsset(prefabsList, DefaultNetworkPrefabsPath);
            }

            if (!prefabsList.Contains(coopPlayerPrefab))
            {
                prefabsList.Add(new NetworkPrefab { Prefab = coopPlayerPrefab });
                EditorUtility.SetDirty(prefabsList);
            }

            return prefabsList;
        }

        static GameObject FindOrCreateRoot(Scene scene)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].name == RootObjectName)
                {
                    return roots[i];
                }
            }

            GameObject created = new GameObject(RootObjectName);
            created.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            return created;
        }

        static void BuildOrReplaceLobbyPanel(Scene scene, RescueSessionManager sessionManager)
        {
            DestroyExistingPanels(scene);

            MissionController mission = Object.FindFirstObjectByType<MissionController>();
            Transform stationTransform = mission != null ? mission.transform : null;

            // Keep CoopLobbyPanel as a scene-scoped root object (not a child of
            // RescueMultiplayer_Root, which NetworkManager marks DontDestroyOnLoad).
            GameObject panelGo = new GameObject(LobbyPanelName);

            if (stationTransform != null)
            {
                // Place neatly to the side of Mission Start (local x=+0.95) and away from weapons
                // on the equipment table (local x in [-0.7, +0.55]), facing +Z toward the player.
                panelGo.transform.SetPositionAndRotation(
                    stationTransform.TransformPoint(new Vector3(1.82f, 1.35f, 0.40f)),
                    stationTransform.rotation);
            }
            else
            {
                panelGo.transform.SetPositionAndRotation(new Vector3(-7.83f, 1.35f, -17.25f), Quaternion.identity);
            }

            Material panelMat = AssetDatabase.LoadAssetAtPath<Material>(PanelMaterialPath);
            Material buttonMat = AssetDatabase.LoadAssetAtPath<Material>(ButtonMaterialPath);

            GameObject board = GameObject.CreatePrimitive(PrimitiveType.Cube);
            board.name = "PanelBoard";
            board.transform.SetParent(panelGo.transform, false);
            board.transform.localPosition = Vector3.zero;
            board.transform.localScale = new Vector3(0.86f, 1.04f, 0.04f);
            Collider boardCol = board.GetComponent<Collider>();
            if (boardCol != null) Object.DestroyImmediate(boardCol);
            if (panelMat != null && board.TryGetComponent(out MeshRenderer boardRenderer))
            {
                boardRenderer.sharedMaterial = panelMat;
            }

            CreatePanelLabel(panelGo.transform, "TitleLabel", "CO-OP LOBİ", new Vector3(0f, 0.46f, 0.03f), 48, 0.0044f, Color.white);
            TextMesh statusLabel = CreatePanelLabel(panelGo.transform, "StatusLabel", "DURUM: Tek Oyunculu", new Vector3(0f, 0.395f, 0.03f), 42, 0.0036f, Color.white);
            TextMesh codeLabel = CreatePanelLabel(panelGo.transform, "CodeLabel", "KOD: ------", new Vector3(0f, 0.335f, 0.03f), 46, 0.0040f, new Color(0.55f, 0.92f, 1f));
            TextMesh playersLabel = CreatePanelLabel(panelGo.transform, "PlayersLabel", "OYUNCULAR: 0/4", new Vector3(0f, 0.275f, 0.03f), 42, 0.0036f, Color.white);
            TextMesh inputCodeLabel = CreatePanelLabel(panelGo.transform, "InputCodeLabel", "GİRİŞ: ______", new Vector3(0f, 0.21f, 0.03f), 46, 0.0040f, new Color(1f, 0.92f, 0.45f));

            Vector3 actionButtonScale = new Vector3(0.24f, 0.088f, 0.04f);
            XRSimpleInteractable hostButton = CreateLobbyButton(
                panelGo.transform,
                "HostButton",
                "ODA KUR",
                new Vector3(-0.27f, 0.115f, 0.03f),
                actionButtonScale,
                44,
                0.0034f,
                buttonMat);

            XRSimpleInteractable joinButton = CreateLobbyButton(
                panelGo.transform,
                "JoinButton",
                "KATIL",
                new Vector3(0f, 0.115f, 0.03f),
                actionButtonScale,
                44,
                0.0034f,
                buttonMat);

            XRSimpleInteractable leaveButton = CreateLobbyButton(
                panelGo.transform,
                "LeaveButton",
                "AYRIL",
                new Vector3(0.27f, 0.115f, 0.03f),
                actionButtonScale,
                44,
                0.0034f,
                buttonMat);

            const int columns = 6;
            const float keySpacingX = 0.078f;
            const float keySpacingY = 0.066f;
            const float keypadTopY = 0.005f;
            Vector3 keyScale = new Vector3(0.068f, 0.056f, 0.04f);

            int keyCount = KeypadAlphabet.Length;
            XRSimpleInteractable[] keyButtons = new XRSimpleInteractable[keyCount];
            string[] keyChars = new string[keyCount];

            for (int i = 0; i < keyCount; i++)
            {
                int col = i % columns;
                int row = i / columns;
                float x = (col - 2.5f) * keySpacingX;
                float y = keypadTopY - (row * keySpacingY);
                string token = KeypadAlphabet[i].ToString();

                keyChars[i] = token;
                keyButtons[i] = CreateLobbyButton(
                    panelGo.transform,
                    $"KeyButton_{token}",
                    token,
                    new Vector3(x, y, 0.03f),
                    keyScale,
                    48,
                    0.0034f,
                    buttonMat);
            }

            Vector3 utilityButtonScale = new Vector3(0.24f, 0.076f, 0.04f);
            XRSimpleInteractable backspaceButton = CreateLobbyButton(
                panelGo.transform,
                "BackspaceButton",
                "SİL",
                new Vector3(-0.145f, -0.43f, 0.03f),
                utilityButtonScale,
                44,
                0.0034f,
                buttonMat);

            XRSimpleInteractable clearButton = CreateLobbyButton(
                panelGo.transform,
                "ClearButton",
                "TEMİZLE",
                new Vector3(0.145f, -0.43f, 0.03f),
                utilityButtonScale,
                44,
                0.0034f,
                buttonMat);

            RescueCoopLobbyPanel lobbyPanel = panelGo.AddComponent<RescueCoopLobbyPanel>();
            lobbyPanel.sessionManager = sessionManager;
            lobbyPanel.statusLabel = statusLabel;
            lobbyPanel.codeLabel = codeLabel;
            lobbyPanel.playersLabel = playersLabel;
            lobbyPanel.inputCodeLabel = inputCodeLabel;
            lobbyPanel.hostButton = hostButton;
            lobbyPanel.joinButton = joinButton;
            lobbyPanel.leaveButton = leaveButton;
            lobbyPanel.backspaceButton = backspaceButton;
            lobbyPanel.clearButton = clearButton;
            lobbyPanel.keyButtons = keyButtons;
            lobbyPanel.keyChars = keyChars;

            EditorUtility.SetDirty(lobbyPanel);
        }

        static void DestroyExistingPanels(Scene scene)
        {
            RescueCoopLobbyPanel[] existing = Object.FindObjectsByType<RescueCoopLobbyPanel>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);

            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i] != null && existing[i].gameObject.scene == scene)
                {
                    Object.DestroyImmediate(existing[i].gameObject);
                }
            }

            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].name == LobbyPanelName)
                {
                    Object.DestroyImmediate(roots[i]);
                    continue;
                }

                Transform stray = roots[i].transform.Find(LobbyPanelName);
                if (stray != null)
                {
                    Object.DestroyImmediate(stray.gameObject);
                }
            }
        }

        static TextMesh CreatePanelLabel(
            Transform parent,
            string name,
            string text,
            Vector3 localPosition,
            int fontSize,
            float characterSize,
            Color color)
        {
            GameObject labelGo = new GameObject(name);
            labelGo.transform.SetParent(parent, false);
            labelGo.transform.localPosition = localPosition;
            labelGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            TextMesh textMesh = labelGo.AddComponent<TextMesh>();
            textMesh.anchor = TextAnchor.MiddleCenter;
            textMesh.alignment = TextAlignment.Center;
            textMesh.fontSize = fontSize;
            textMesh.characterSize = characterSize;
            textMesh.color = color;
            textMesh.text = text;
            return textMesh;
        }

        static XRSimpleInteractable CreateLobbyButton(
            Transform parent,
            string name,
            string caption,
            Vector3 localPosition,
            Vector3 localScale,
            int fontSize,
            float characterSize,
            Material buttonMat)
        {
            GameObject button = GameObject.CreatePrimitive(PrimitiveType.Cube);
            button.name = name;
            button.transform.SetParent(parent, false);
            button.transform.localPosition = localPosition;
            button.transform.localRotation = Quaternion.identity;
            button.transform.localScale = localScale;

            if (buttonMat != null && button.TryGetComponent(out MeshRenderer renderer))
            {
                renderer.sharedMaterial = buttonMat;
            }

            CreatePanelLabel(
                parent,
                name + "Label",
                caption,
                localPosition + new Vector3(0f, 0f, 0.03f),
                fontSize,
                characterSize,
                Color.black);

            return button.AddComponent<XRSimpleInteractable>();
        }

        static T GetOrAddComponent<T>(GameObject target) where T : Component
        {
            T existing = target.GetComponent<T>();
            return existing != null ? existing : target.AddComponent<T>();
        }

        static void EnsureParentDirectory(string assetPath)
        {
            string fullDir = Path.GetDirectoryName(Path.GetFullPath(assetPath));
            if (!string.IsNullOrEmpty(fullDir) && !Directory.Exists(fullDir))
            {
                Directory.CreateDirectory(fullDir);
            }
        }
    }
}
