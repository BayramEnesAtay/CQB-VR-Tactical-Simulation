using System;
using System.IO;
using CQB.Rescue;
using CQB.Rescue.Coop;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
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

            Material headMat = AssetDatabase.LoadAssetAtPath<Material>(HeadMaterialPath);
            Material bodyMat = AssetDatabase.LoadAssetAtPath<Material>(BodyMaterialPath);

            GameObject tempRoot = new GameObject("CoopPlayer");
            try
            {
                tempRoot.AddComponent<NetworkObject>();
                RescueCoopPlayer coopPlayer = tempRoot.AddComponent<RescueCoopPlayer>();
                coopPlayer.config = config;

                Transform headVisual = CreateProxyPart(
                    tempRoot.transform,
                    "HeadVisual",
                    PrimitiveType.Sphere,
                    new Vector3(0f, 1.6f, 0f),
                    new Vector3(0.22f, 0.25f, 0.24f),
                    headMat != null ? headMat : bodyMat);

                Transform leftHandVisual = CreateProxyPart(
                    tempRoot.transform,
                    "LeftHandVisual",
                    PrimitiveType.Cube,
                    new Vector3(-0.22f, 1.25f, 0.25f),
                    new Vector3(0.09f, 0.09f, 0.14f),
                    bodyMat);

                Transform rightHandVisual = CreateProxyPart(
                    tempRoot.transform,
                    "RightHandVisual",
                    PrimitiveType.Cube,
                    new Vector3(0.22f, 1.25f, 0.25f),
                    new Vector3(0.09f, 0.09f, 0.14f),
                    bodyMat);

                coopPlayer.headVisual = headVisual;
                coopPlayer.leftHandVisual = leftHandVisual;
                coopPlayer.rightHandVisual = rightHandVisual;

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

        static Transform CreateProxyPart(
            Transform parent,
            string name,
            PrimitiveType primitiveType,
            Vector3 localPosition,
            Vector3 localScale,
            Material material)
        {
            GameObject part = GameObject.CreatePrimitive(primitiveType);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localRotation = Quaternion.identity;
            part.transform.localScale = localScale;

            Collider col = part.GetComponent<Collider>();
            if (col != null)
            {
                Object.DestroyImmediate(col);
            }

            if (material != null && part.TryGetComponent(out MeshRenderer renderer))
            {
                renderer.sharedMaterial = material;
            }

            return part.transform;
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
