using System;
using System.Collections.Generic;
using CQB.Rescue;
using CQB.Rescue.Coop;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations.Rigging;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace CQB.Editor.Tests
{
    public static class ValidateCoopMultiplayer
    {
        const string ConfigPath = RescueMultiplayerSetup.ConfigAssetPath;
        const string CoopPlayerPath = RescueMultiplayerSetup.CoopPlayerPrefabPath;
        const string WorldSyncPath = RescueMultiplayerSetup.WorldSyncPrefabPath;
        const string DefaultPrefabsPath = "Assets/DefaultNetworkPrefabs.asset";
        const string RescueScenePath = RescueMultiplayerSetup.RescueScenePath;

        [MenuItem("Tools/CQB VR/Test/Validate Co-op Multiplayer")]
        public static void Run()
        {
            RunBatch();
        }

        public static void RunBatch()
        {
            int checks = 0;

            checks += ValidateConfigAndNetworkBudget();
            checks += ValidateCoopPlayerAvatarPrefab();
            checks += ValidateWorldSyncPrefabAndScene();
            checks += ValidateMultiTargetProvider();
            checks += ValidateTeamScoringAndAllDownFailure();
            checks += ValidateHostageAndProxyHooks();
            checks += ValidateFriendlyFireAndDeathAnimations();

            Debug.Log($"COOP MULTIPLAYER VALIDATION PASS ({checks} checks)");
        }

        static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException($"[ValidateCoopMultiplayer] FAIL: {message}");
            }
        }

        static int ValidateConfigAndNetworkBudget()
        {
            int count = 0;
            var config = AssetDatabase.LoadAssetAtPath<RescueMultiplayerConfig>(ConfigPath);
            Require(config != null, $"Missing config asset at {ConfigPath}"); count++;
            Require(config.maxPlayers == 4, $"Expected maxPlayers == 4, got {config.maxPlayers}"); count++;
            Require(config.spawnOffsets != null && config.spawnOffsets.Length >= 4, "Expected at least 4 spawn offsets"); count++;

            var seen = new HashSet<Vector3>();
            for (int i = 0; i < 4; i++)
            {
                Require(seen.Add(config.spawnOffsets[i]), $"Duplicate spawnOffset at slot {i}: {config.spawnOffsets[i]}");
            }
            count++;

            var prefabsList = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(DefaultPrefabsPath);
            var coopPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CoopPlayerPath);
            var worldSyncPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WorldSyncPath);
            Require(prefabsList != null, $"Missing {DefaultPrefabsPath}"); count++;
            Require(coopPrefab != null && prefabsList.Contains(coopPrefab), "CoopPlayer.prefab not registered in DefaultNetworkPrefabs.asset"); count++;
            Require(worldSyncPrefab != null && prefabsList.Contains(worldSyncPrefab), "RescueWorldSync.prefab not registered in DefaultNetworkPrefabs.asset"); count++;

            // 4 players (CoopPlayer) + 1 RescueWorldSync = 5 NetworkObjects <= 25 budget.
            int totalNetObjects = config.maxPlayers + 1;
            Require(totalNetObjects <= 25, $"NetworkObject budget exceeded: {totalNetObjects} > 25"); count++;
            return count;
        }

        static int ValidateCoopPlayerAvatarPrefab()
        {
            int count = 0;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CoopPlayerPath);
            Require(prefab != null, $"Missing {CoopPlayerPath}"); count++;

            var netObj = prefab.GetComponent<NetworkObject>();
            var coop = prefab.GetComponent<RescueCoopPlayer>();
            Require(netObj != null && coop != null, "CoopPlayer missing NetworkObject or RescueCoopPlayer"); count++;

            // No legacy primitive placeholder objects or stray MeshRenderers outside cosmetic held weapons.
            Require(prefab.transform.Find("HeadVisual") == null &&
                    prefab.transform.Find("LeftHandVisual") == null &&
                    prefab.transform.Find("RightHandVisual") == null,
                "CoopPlayer.prefab still contains legacy primitive placeholder objects"); count++;

            var heldWeapons = new[]
            {
                coop.leftHeldM1911,
                coop.leftHeldAK74,
                coop.leftHeldM4_8,
                coop.leftHeldUzi,
                coop.rightHeldM1911,
                coop.rightHeldAK74,
                coop.rightHeldM4_8,
                coop.rightHeldUzi
            };
            var allowedWeaponTransforms = new HashSet<Transform>();
            for (int i = 0; i < heldWeapons.Length; i++)
            {
                GameObject w = heldWeapons[i];
                Require(w != null, $"CoopPlayer held weapon slot {i} is null");
                Require(!w.activeSelf, $"CoopPlayer held weapon '{w.name}' must start inactive");
                Require(w.GetComponentsInChildren<MeshRenderer>(true).Length > 0,
                    $"CoopPlayer held weapon '{w.name}' has no MeshRenderer");
                bool hasMagMesh = false;
                foreach (var mf in w.GetComponentsInChildren<MeshFilter>(true))
                {
                    if ((mf.name == "Mag" || mf.name == "Magazin") && mf.sharedMesh != null)
                    {
                        hasMagMesh = true;
                        break;
                    }
                }
                Require(hasMagMesh, $"CoopPlayer held weapon '{w.name}' is missing Mag/Magazin child mesh for remote reload");
                Require(w.GetComponentsInChildren<Collider>(true).Length == 0 &&
                        w.GetComponentsInChildren<Rigidbody>(true).Length == 0 &&
                        w.GetComponentsInChildren<AudioSource>(true).Length == 0 &&
                        w.GetComponentsInChildren<Camera>(true).Length == 0 &&
                        w.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>(true).Length == 0,
                    $"CoopPlayer held weapon '{w.name}' still contains non-visual components");
                foreach (var mr in w.GetComponentsInChildren<MeshRenderer>(true))
                {
                    allowedWeaponTransforms.Add(mr.transform);
                }
            }
            count++;

            var meshRenderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < meshRenderers.Length; i++)
            {
                Require(allowedWeaponTransforms.Contains(meshRenderers[i].transform),
                    $"Unexpected MeshRenderer '{meshRenderers[i].name}' outside cosmetic held weapons");
            }
            count++;

            Require(coop.avatarRoot != null, "CoopPlayer.avatarRoot is null"); count++;
            Require(coop.avatarDriver != null, "CoopPlayer.avatarDriver is null"); count++;
            Require(coop.headVisual != null && coop.leftHandVisual != null && coop.rightHandVisual != null,
                "CoopPlayer target transforms are not wired"); count++;

            // Verify downed pose toggle and untracked-hand guard work cleanly on the driver.
            var testInstance = Object.Instantiate(prefab);
            try
            {
                var instDriver = testInstance.GetComponent<RescueCoopPlayer>().avatarDriver;
                instDriver.SnapToTargets(0f, true);
                instDriver.SetDowned(true, 2);
                var fallenPosition = instDriver.transform.position;
                var fallenRotation = instDriver.transform.rotation;
                instDriver.headTarget.position += Vector3.right;
                instDriver.headTarget.rotation = Quaternion.Euler(0f, 120f, 0f);
                instDriver.Tick(1f, 0.02f, true);
                instDriver.SnapToTargets(1f, true);
                Require(instDriver.transform.position == fallenPosition && instDriver.transform.rotation == fallenRotation,
                    "Head tracking moved a downed avatar");
                Require(instDriver.IsDowned, "RemoteCoopAvatarDriver.SetDowned(true) did not set IsDowned");
                instDriver.SetDowned(false);
                Require(!instDriver.IsDowned, "RemoteCoopAvatarDriver.SetDowned(false) did not clear IsDowned");

                instDriver.SnapToTargets(0f, validPose: true, leftTracked: false, rightTracked: false);
                Require(instDriver.leftArm.weight == 0f && instDriver.rightArm.weight == 0f,
                    "Untracked hands must keep remote IK weights at 0");
            }
            finally
            {
                Object.DestroyImmediate(testInstance);
            }
            count++;

            var smrs = coop.avatarRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            bool hasBody = false;
            bool hasHead = false;
            for (int i = 0; i < smrs.Length; i++)
            {
                var smr = smrs[i];
                Require(smr.gameObject.activeSelf, $"SkinnedMeshRenderer '{smr.name}' must be active");
                if (smr.name == "Soldier_body") hasBody = smr.sharedMaterial != null;
                if (smr.name == "Soldier_head") hasHead = smr.sharedMaterials != null && smr.sharedMaterials.Length >= 2;
            }
            Require(hasBody && hasHead, "CoopPlayer missing active Soldier_body or multi-material Soldier_head"); count++;

            var driver = coop.avatarDriver;
            Require(driver.animator != null && driver.animator.runtimeAnimatorController != null,
                "RemoteCoopAvatarDriver missing Animator or controller"); count++;
            Require(driver.headBone != null && driver.headBone.localScale == Vector3.one,
                "RemoteCoopAvatarDriver.headBone missing or scaled to zero"); count++;
            Require(driver.leftArm != null && driver.rightArm != null,
                "RemoteCoopAvatarDriver missing left/right TwoBoneIKConstraint"); count++;
            Require(driver.leftArm.data.target != null && driver.leftArm.data.hint != null &&
                    driver.rightArm.data.target != null && driver.rightArm.data.hint != null,
                "TwoBoneIKConstraint target/hint missing on CoopPlayer"); count++;

            var rigBuilder = coop.avatarRoot.GetComponent<RigBuilder>();
            Require(rigBuilder != null && rigBuilder.layers.Count == 1 && rigBuilder.layers[0].rig != null,
                "CoopPlayer AvatarVisual missing RigBuilder or active RigLayer"); count++;

            return count;
        }

        static int ValidateWorldSyncPrefabAndScene()
        {
            int count = 0;
            var worldSyncPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WorldSyncPath);
            Require(worldSyncPrefab != null, $"Missing {WorldSyncPath}"); count++;
            Require(worldSyncPrefab.GetComponent<NetworkObject>() != null, "RescueWorldSync missing NetworkObject"); count++;
            Require(worldSyncPrefab.GetComponent<RescueWorldSync>() != null, "RescueWorldSync missing RescueWorldSync component"); count++;
            Require(worldSyncPrefab.GetComponent<RescueCombatSync>() != null, "RescueWorldSync missing RescueCombatSync component"); count++;
            Require(worldSyncPrefab.GetComponent<RescueNpcSync>() != null, "RescueWorldSync missing RescueNpcSync component"); count++;
            Require(worldSyncPrefab.GetComponent<CoopDownedHud>() != null, "RescueWorldSync missing CoopDownedHud component"); count++;

            Scene scene = EditorSceneManager.OpenScene(RescueScenePath, OpenSceneMode.Single);
            Require(scene.IsValid(), $"Failed to open {RescueScenePath}"); count++;

            var netMgr = Object.FindFirstObjectByType<NetworkManager>();
            Require(netMgr != null, "RescueEquipment.unity missing NetworkManager"); count++;
            Require(netMgr.NetworkConfig.TickRate == 30, $"Expected TickRate == 30, got {netMgr.NetworkConfig.TickRate}"); count++;
            Require(netMgr.NetworkConfig.EnableSceneManagement, "NetworkManager.EnableSceneManagement must be true"); count++;
            Require(netMgr.NetworkConfig.PlayerPrefab == AssetDatabase.LoadAssetAtPath<GameObject>(CoopPlayerPath),
                "NetworkManager.PlayerPrefab mismatch"); count++;

            var session = Object.FindFirstObjectByType<RescueSessionManager>();
            Require(session != null && session.worldSyncPrefab == worldSyncPrefab,
                "RescueSessionManager missing or worldSyncPrefab mismatch"); count++;

            var lobby = Object.FindFirstObjectByType<RescueCoopLobbyPanel>();
            Require(lobby != null && lobby.keyButtons != null && lobby.keyButtons.Length == 36,
                "RescueCoopLobbyPanel missing or keypad incomplete"); count++;

            // Verify enlarged 4-player Equipment Table, 6 weapons, and zero overlap with Police SUV.
            var mission = Object.FindFirstObjectByType<MissionController>();
            Require(mission != null, "RescueEquipment.unity missing MissionController"); count++;
            Transform tableTr = mission.transform.Find("Equipment Table");
            Require(tableTr != null, "Equipment Table missing under Police Equipment Station"); count++;
            var tableRenderer = tableTr.GetComponent<MeshRenderer>();
            Require(tableRenderer != null, "Equipment Table missing MeshRenderer"); count++;
            Bounds tableBounds = tableRenderer.bounds;
            Require(tableBounds.size.x >= 3.4f, $"Expected enlarged Equipment Table width >= 3.4m, got {tableBounds.size.x:F2}m"); count++;

            Transform panelBoardTr = lobby.transform.Find("PanelBoard");
            MeshRenderer panelBoardRenderer = panelBoardTr != null ? panelBoardTr.GetComponent<MeshRenderer>() : null;
            Require(panelBoardRenderer != null, "CoopLobbyPanel missing PanelBoard MeshRenderer"); count++;
            Bounds panelBounds = panelBoardRenderer.bounds;

            GameObject policeColGo = GameObject.Find("Police_Blockout Collision");
            BoxCollider policeCol = policeColGo != null ? policeColGo.GetComponent<BoxCollider>() : null;
            Require(policeCol != null, "Police_Blockout Collision missing BoxCollider"); count++;
            Bounds policeBounds = policeCol.bounds;

            Require(!panelBounds.Intersects(policeBounds),
                $"CoopLobbyPanel overlaps Police SUV! panel={panelBounds} police={policeBounds}"); count++;
            Require(!panelBounds.Intersects(tableBounds),
                $"CoopLobbyPanel overlaps Equipment Table! panel={panelBounds} table={tableBounds}"); count++;
            Require(!tableBounds.Intersects(policeBounds),
                $"Equipment Table overlaps Police SUV! table={tableBounds} police={policeBounds}"); count++;

            // Verify Mission Start button is also clear of the Police SUV.
            Transform missionStartTr = mission.transform.Find("Mission Start");
            Renderer missionStartRenderer = missionStartTr != null ? missionStartTr.GetComponent<Renderer>() : null;
            Require(missionStartRenderer != null, "Mission Start button missing Renderer"); count++;
            Require(!missionStartRenderer.bounds.Intersects(policeBounds),
                $"Mission Start overlaps Police SUV! start={missionStartRenderer.bounds} police={policeBounds}"); count++;

            // Verify sprint controller, running animation clip/state, and lowered outdoor ambience.
            var sprint = Object.FindFirstObjectByType<VRSprintController>(FindObjectsInactive.Include);
            Require(sprint != null && sprint.moveProvider != null,
                "RescueEquipment.unity missing VRSprintController or moveProvider"); count++;

            var runClip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/_Project/Characters/Mixamo/Animations/player-run.anim");
            Require(runClip != null, "Missing player-run.anim clip"); count++;

            var controller = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>("Assets/_Project/Characters/Mixamo/VRPlayerAvatar.controller");
            Require(controller != null, "Missing VRPlayerAvatar.controller"); count++;
            bool hasRunRate = false;
            foreach (var param in controller.parameters)
                if (param.name == "RunRate") hasRunRate = true;
            bool hasRunState = false;
            foreach (var st in controller.layers[0].stateMachine.states)
                if (st.state != null && st.state.name == "Running") hasRunState = true;
            Require(hasRunRate && hasRunState, "VRPlayerAvatar.controller missing RunRate parameter or Running state"); count++;

            var ambienceProfile = AssetDatabase.LoadAssetAtPath<RescueAmbienceProfile>("Assets/_Project/Audio/Ambience/RescueAmbienceProfile.asset");
            Require(ambienceProfile != null && ambienceProfile.outdoorVolume <= 0.10f,
                $"Expected lowered outdoorVolume <= 0.10, got {(ambienceProfile != null ? ambienceProfile.outdoorVolume.ToString("F2") : "null")}"); count++;

            var pistols = Object.FindObjectsByType<SilahScript>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var rifles = Object.FindObjectsByType<AutomaticFire>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Require(pistols.Length == 4 && rifles.Length == 6,
                $"Expected 4 M1911 + 6 AutomaticFire (2 AK74 + 2 M4_8 + 2 Uzi = 10 weapons), got {pistols.Length} M1911 + {rifles.Length} auto"); count++;

            int akCount = 0, m4Count = 0, uziCount = 0;
            for (int i = 0; i < rifles.Length; i++)
            {
                if (rifles[i].name.Contains("M4")) m4Count++;
                else if (rifles[i].name.Contains("Uzi")) uziCount++;
                else akCount++;
            }
            Require(akCount == 2 && m4Count == 2 && uziCount == 2,
                $"Expected 2 AK74 + 2 M4_8 + 2 Uzi, got {akCount} AK74 + {m4Count} M4_8 + {uziCount} Uzi"); count++;

            Health hostPlayerHealth = mission.player;
            Bounds expandedTable = tableBounds;
            expandedTable.Expand(new Vector3(0.50f, 1.50f, 0.50f));
            for (int i = 0; i < pistols.Length; i++)
            {
                var src = pistols[i].GetComponent<WeaponDamageSource>();
                Require(src != null && src.Owner == hostPlayerHealth, $"Pistol '{pistols[i].name}' missing player damage owner");
                Vector3 wp = pistols[i].transform.position;
                Require(wp.x >= expandedTable.min.x && wp.x <= expandedTable.max.x &&
                        wp.z >= expandedTable.min.z && wp.z <= expandedTable.max.z,
                    $"Pistol '{pistols[i].name}' at {wp} is outside Equipment Table bounds {expandedTable}");
            }
            for (int i = 0; i < rifles.Length; i++)
            {
                var src = rifles[i].GetComponent<WeaponDamageSource>();
                Require(src != null && src.Owner == hostPlayerHealth, $"Rifle '{rifles[i].name}' missing player damage owner");
                Vector3 wp = rifles[i].transform.position;
                Require(wp.x >= expandedTable.min.x && wp.x <= expandedTable.max.x &&
                        wp.z >= expandedTable.min.z && wp.z <= expandedTable.max.z,
                    $"Rifle '{rifles[i].name}' at {wp} is outside Equipment Table bounds {expandedTable}");
            }
            count++;

            // Verify TirShootingRange_Scene rear wall rack has M4_8 and Uzi with TrainingShotReporter + Mag/Magazin.
            Scene rangeScene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/TirShootingRange_Scene.unity", OpenSceneMode.Single);
            Require(rangeScene.IsValid(), "Failed to open TirShootingRange_Scene.unity"); count++;
            GameObject rackGo = GameObject.Find("Rear Wall Weapon Rack");
            Require(rackGo != null, "TirShootingRange_Scene missing Rear Wall Weapon Rack"); count++;
            Require(rackGo.transform.Find("M4_8 Socket") != null && rackGo.transform.Find("Uzi Socket") != null,
                "Rear Wall Weapon Rack missing M4_8 Socket or Uzi Socket"); count++;
            GameObject rangeM4 = GameObject.Find("M4_8");
            GameObject rangeUzi = GameObject.Find("Uzi");
            Require(rangeM4 != null && rangeM4.GetComponent<AutomaticFire>() != null &&
                    rangeM4.GetComponent<AutomaticFire>().barrelTip != null &&
                    rangeM4.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>() != null &&
                    rangeM4.GetComponent<CQB.Training.TrainingShotReporter>() != null &&
                    rangeM4.transform.Find("Mag") != null,
                "TirShootingRange_Scene M4_8 setup incomplete"); count++;
            Require(rangeUzi != null && rangeUzi.GetComponent<AutomaticFire>() != null &&
                    rangeUzi.GetComponent<AutomaticFire>().barrelTip != null &&
                    rangeUzi.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>() != null &&
                    rangeUzi.GetComponent<CQB.Training.TrainingShotReporter>() != null &&
                    rangeUzi.transform.Find("Magazin") != null,
                "TirShootingRange_Scene Uzi setup incomplete"); count++;
            return count;
        }

        static int ValidateMultiTargetProvider()
        {
            int count = 0;
            Scene temp = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var providerGo = new GameObject("Provider");
            var provider = providerGo.AddComponent<SceneTargetProvider>();

            var players = new GameObject[4];
            var aims = new Transform[4];
            var healths = new Health[4];
            for (int i = 0; i < 4; i++)
            {
                players[i] = new GameObject($"Player_{i}");
                healths[i] = players[i].AddComponent<Health>();
                var aim = new GameObject("AimPoint").transform;
                aim.SetParent(players[i].transform, false);
                aim.localPosition = Vector3.up * 1.3f;
                aims[i] = aim;
                if (i == 0) provider.Configure(players[i].transform, aim);
                else provider.RegisterExtraTarget(players[i].transform, aim);
            }

            // TryGetTarget must stay unchanged (slot 0 primary).
            Require(provider.TryGetTarget(temp, out var singleRoot, out _) && singleRoot == players[0].transform,
                "TryGetTarget did not return primary target"); count++;

            var buf = new List<TargetCandidate>(4);
            int total = provider.GetActiveTargets(temp, buf);
            Require(total == 4, $"Expected 4 active targets, got {total}"); count++;

            // Kill slot 2 -> only 3 alive targets returned.
            healths[2].ApplyDamage(new DamageInfo(new ShotEvent(1, temp, null, Vector3.zero), players[2].transform, aims[2].position, InjuryZone.Head));
            total = provider.GetActiveTargets(temp, buf);
            Require(total == 3, $"Expected 3 active targets after killing slot 2, got {total}"); count++;

            provider.UnregisterExtraTarget(players[1].transform);
            total = provider.GetActiveTargets(temp, buf);
            Require(total == 2, $"Expected 2 active targets after unregistering slot 1, got {total}"); count++;
            return count;
        }

        static int ValidateTeamScoringAndAllDownFailure()
        {
            int count = 0;
            var rules = new MissionScoreRules();

            var closeMethod = typeof(MissionReport).GetMethod(
                "Close",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null,
                new[] { typeof(MissionState), typeof(float), typeof(MissionScoreRules), typeof(int), typeof(int) },
                null);
            Require(closeMethod != null, "Could not locate internal MissionReport.Close(5 args)");

            // 1-player success unchanged.
            var singleReport = new MissionReport();
            closeMethod.Invoke(singleReport, new object[] { MissionState.Success, 42f, rules, 0, 1 });
            Require(singleReport.Score == 1000, $"Expected single-player score 1000, got {singleReport.Score}"); count++;

            // 4-player success, 0 downed.
            var fullTeamReport = new MissionReport();
            closeMethod.Invoke(fullTeamReport, new object[] { MissionState.Success, 42f, rules, 0, 4 });
            Require(fullTeamReport.Score == 1000, $"Expected 4-player perfect score 1000, got {fullTeamReport.Score}"); count++;

            // 4-player success, 1 downed -> 600 + 300 - 150 = 750.
            var oneDownReport = new MissionReport();
            closeMethod.Invoke(oneDownReport, new object[] { MissionState.Success, 42f, rules, 1, 4 });
            Require(oneDownReport.Score == 750, $"Expected 4-player 1-down score 750, got {oneDownReport.Score}"); count++;

            // 4-player success, 2 downed -> 600 + 300 - 300 = 600.
            var twoDownReport = new MissionReport();
            closeMethod.Invoke(twoDownReport, new object[] { MissionState.Success, 42f, rules, 2, 4 });
            Require(twoDownReport.Score == 600, $"Expected 4-player 2-down score 600, got {twoDownReport.Score}"); count++;

            // Network summary override preservation.
            var clientReport = new MissionReport();
            clientReport.ApplyNetworkSummary(MissionState.Success, 55f, 750, 10, 8, 2, 0, 1, 4);
            Require(clientReport.HasNetworkSummary && clientReport.Score == 750 &&
                    clientReport.DownedPlayers == 1 && clientReport.ActivePlayerCount == 4,
                "MissionReport.ApplyNetworkSummary failed to preserve values"); count++;

            // Verify MissionController all-players-down failure semantics in an empty scene.
            Scene temp = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var mcGo = new GameObject("Mission");
            var labelGo = new GameObject("Label");
            var label = labelGo.AddComponent<TextMesh>();
            var btnGo = new GameObject("StartBtn");
            var btn = btnGo.AddComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable>();

            var hostageGo = new GameObject("Hostage");
            var hostage = hostageGo.AddComponent<HostageDecision>();
            hostageGo.AddComponent<Health>();

            var zoneGo = new GameObject("Zone");
            zoneGo.AddComponent<BoxCollider>();
            var zone = zoneGo.AddComponent<RescueZone>();
            zone.hostage = hostage;

            var team = new Health[4];
            for (int i = 0; i < 4; i++)
            {
                var pGo = new GameObject($"TeamPlayer_{i}");
                team[i] = pGo.AddComponent<Health>();
            }

            var mc = mcGo.AddComponent<MissionController>();
            mc.player = team[0];
            mc.zone = zone;
            mc.startButton = btn;
            mc.label = label;
            mc.RegisterTeamPlayer(team[1]);
            mc.RegisterTeamPlayer(team[2]);
            mc.RegisterTeamPlayer(team[3]);
            typeof(MissionController)
                .GetMethod("OnEnable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?.Invoke(mc, null);

            Require(mc.IsTeamPlayer(team[3].transform), "MissionController.IsTeamPlayer failed for teammate"); count++;
            Require(mc.BeginAuthoritative(), "MissionController.BeginAuthoritative failed"); count++;

            var lateUpdate = typeof(MissionController).GetMethod("LateUpdate",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Require(lateUpdate != null, "Could not locate MissionController.LateUpdate");

            // Kill 3 of 4 players -> must stay Running.
            for (int i = 0; i < 3; i++)
            {
                team[i].ApplyDamage(new DamageInfo(new ShotEvent((ulong)(i + 1), temp, null, Vector3.zero), team[i].transform, Vector3.up, InjuryZone.Head));
                lateUpdate.Invoke(mc, null);
                Require(mc.State == MissionState.Running, $"Mission ended early after {i + 1}/4 players died");
            }
            count++;

            // Kill 4th player -> PlayerLost, Score == 0, team label.
            team[3].ApplyDamage(new DamageInfo(new ShotEvent(4, temp, null, Vector3.zero), team[3].transform, Vector3.up, InjuryZone.Head));
            lateUpdate.Invoke(mc, null);
            Require(mc.State == MissionState.PlayerLost, $"Expected PlayerLost when all 4 dead, got {mc.State}"); count++;
            Require(mc.Report.Score == 0, $"Expected Score 0 on PlayerLost, got {mc.Report.Score}"); count++;
            Require(mc.Report.DownedPlayers == 4 && mc.Report.ActivePlayerCount == 4,
                $"Expected 4/4 downed in report, got {mc.Report.DownedPlayers}/{mc.Report.ActivePlayerCount}"); count++;
            Require(label.text == "TÜM TAKIM KAYBEDİLDİ", $"Unexpected team lost label: {label.text}"); count++;

            return count;
        }

        static int ValidateHostageAndProxyHooks()
        {
            int count = 0;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var hostageGo = new GameObject("Hostage");
            var hostage = hostageGo.AddComponent<HostageDecision>();
            hostageGo.AddComponent<Health>();

            bool intercepted = false;
            HostageDecision.CommandInterceptor = _ => { intercepted = true; return true; };
            try
            {
                hostage.ToggleFollow();
                Require(intercepted && hostage.State == HostageState.Waiting,
                    "HostageDecision.CommandInterceptor did not intercept ToggleFollow"); count++;
            }
            finally
            {
                HostageDecision.CommandInterceptor = null;
            }

            hostage.ApplyNetworkState(HostageState.Following);
            Require(hostage.State == HostageState.Following, "HostageDecision.ApplyNetworkState failed"); count++;
            hostage.ApplyNetworkState(HostageState.Waiting);
            Require(hostage.State == HostageState.Waiting, "HostageDecision release failed"); count++;

            return count;
        }

        static int ValidateFriendlyFireAndDeathAnimations()
        {
            int count = 0;

            // 1. Friendly fire penalty scoring & network summary preservation.
            var rules = new MissionScoreRules();
            var tempScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var p0Go = new GameObject("P0");
            var p1Go = new GameObject("P1");
            var hGo = new GameObject("H");
            var p0 = p0Go.AddComponent<Health>();
            var p1 = p1Go.AddComponent<Health>();
            var h = hGo.AddComponent<Health>();

            var recordInjury = typeof(MissionReport).GetMethod(
                "RecordInjury",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var startReport = typeof(MissionReport).GetMethod(
                "Start",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var closeReport = typeof(MissionReport).GetMethod(
                "Close",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null,
                new[] { typeof(MissionState), typeof(float), typeof(MissionScoreRules), typeof(int), typeof(int) },
                null);
            Require(recordInjury != null && startReport != null && closeReport != null,
                "Could not locate internal MissionReport methods");

            for (int players = 2; players <= 4; players++)
            {
                var report = new MissionReport();
                startReport.Invoke(report, new object[] { p0, h });
                var shot = new ShotEvent(1, tempScene, p1Go.transform, p1Go.transform.position);
                var hit = new DamageInfo(shot, p0Go.transform, p0Go.transform.position, InjuryZone.RightArm);
                recordInjury.Invoke(report, new object[] { hit, 1f, MissionParticipant.Player, MissionParticipant.Player });
                closeReport.Invoke(report, new object[] { MissionState.Success, 30f, rules, 0, players });
                Require(report.FriendlyFireHits == 1 && report.PlayerInjuries == 1 && report.Score == 800,
                    $"Single friendly hit failed for {players} players");
                count++;
            }

            var ffReport = new MissionReport();
            startReport.Invoke(ffReport, new object[] { p0, h });
            var shot1 = new ShotEvent(1, tempScene, p0Go.transform, p0Go.transform.position);
            var dmg1 = new DamageInfo(shot1, p1Go.transform, p1Go.transform.position, InjuryZone.LeftArm);
            recordInjury.Invoke(ffReport, new object[] { dmg1, 5f, MissionParticipant.Player, MissionParticipant.Player });
            Require(ffReport.FriendlyFireHits == 1, $"Expected 1 friendly fire hit, got {ffReport.FriendlyFireHits}"); count++;

            var shot2 = new ShotEvent(2, tempScene, p0Go.transform, p0Go.transform.position);
            var dmg2 = new DamageInfo(shot2, p1Go.transform, p1Go.transform.position, InjuryZone.RightArm);
            recordInjury.Invoke(ffReport, new object[] { dmg2, 8f, MissionParticipant.Player, MissionParticipant.Player });
            Require(ffReport.FriendlyFireHits == 2, $"Expected 2 friendly fire hits, got {ffReport.FriendlyFireHits}"); count++;

            // Self-damage must NOT count as friendly fire.
            var selfShot = new ShotEvent(3, tempScene, p0Go.transform, p0Go.transform.position);
            var selfDmg = new DamageInfo(selfShot, p0Go.transform, p0Go.transform.position, InjuryZone.LeftArm);
            recordInjury.Invoke(ffReport, new object[] { selfDmg, 9f, MissionParticipant.Player, MissionParticipant.Player });
            Require(ffReport.FriendlyFireHits == 2, "Self-damage must not increment FriendlyFireHits"); count++;

            closeReport.Invoke(ffReport, new object[] { MissionState.Success, 30f, rules, 0, 4 });
            // 600 (evac) + 300 (hostage unharmed) - 200 (2 friendly fire hits) = 700
            Require(ffReport.Score == 700, $"Expected 700 with 2 friendly fire hits, got {ffReport.Score}"); count++;

            var syncedReport = new MissionReport();
            syncedReport.ApplyNetworkSummary(MissionState.Success, 30f, 700, 10, 5, 3, 0, 0, 4, friendlyFireHits: 2);
            Require(syncedReport.FriendlyFireHits == 2 && syncedReport.Score == 700,
                "ApplyNetworkSummary failed to preserve FriendlyFireHits"); count++;

            Require(p1.ApplyReplicatedDamage(Vector3.zero, InjuryZone.Head, VitalState.Deceased, 1, 4)
                && p1.DeathVariant == 4, "Replicated death lost the server variant"); count++;

            // 2. Verify all 5 Humanoid non-looping death animation clips exist.
            string[] clipNames = { "CombatDefeated", "DeathFromBack", "DeathFromRight", "DeathHeadshotFront", "DeathHeadshotBack" };
            for (int i = 0; i < clipNames.Length; i++)
            {
                string path = $"Assets/_Project/HostageRescue/{clipNames[i]}.anim";
                AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                Require(clip != null && clip.humanMotion, $"Missing or non-Humanoid death clip: {path}");
                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                Require(!settings.loopTime, $"Death clip must not loop: {path}");
            }
            count++;

            // 3. Verify controllers have DeathType + BlendTree states + Hostage Posture==3 transition.
            VerifyControllerDeathBlendTree("Assets/_Project/Characters/Mixamo/VRPlayerAvatar.controller", "Death", false); count++;
            VerifyControllerDeathBlendTree("Assets/_Project/HostageRescue/ScenarioNpc.controller", "Defeated", false); count++;
            VerifyControllerDeathBlendTree("Assets/_Project/HostageRescue/Hostage.controller", "Death", true); count++;

            // 4. Verify directional death variant math.
            p0Go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Require(Health.ComputeDeathVariant(p0Go.transform, InjuryZone.Chest, new Vector3(0f, 1f, 5f), true) == 0, "Front chest -> 0");
            Require(Health.ComputeDeathVariant(p0Go.transform, InjuryZone.Chest, new Vector3(0f, 1f, -5f), true) == 1, "Back chest -> 1");
            Require(Health.ComputeDeathVariant(p0Go.transform, InjuryZone.Chest, new Vector3(5f, 1f, 0f), true) == 2, "Right side -> 2");
            Require(Health.ComputeDeathVariant(p0Go.transform, InjuryZone.Head, new Vector3(0f, 1f, 5f), true) == 3, "Front headshot -> 3");
            Require(Health.ComputeDeathVariant(p0Go.transform, InjuryZone.Head, new Vector3(0f, 1f, -5f), true) == 4, "Back headshot -> 4");
            count++;

            return count;
        }

        static void VerifyControllerDeathBlendTree(string path, string stateName, bool requirePostureTransition)
        {
            var controller = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(path);
            Require(controller != null, $"Missing controller: {path}");
            bool hasParam = false;
            foreach (var p in controller.parameters)
                if (p.name == "DeathType") hasParam = true;
            Require(hasParam, $"{path} missing DeathType parameter");

            var sm = controller.layers[0].stateMachine;
            UnityEditor.Animations.AnimatorState targetState = null;
            foreach (var entry in sm.states)
                if (entry.state != null && entry.state.name == stateName) targetState = entry.state;
            Require(targetState != null && targetState.motion is UnityEditor.Animations.BlendTree tree && tree.children.Length == 5,
                $"{path} state '{stateName}' missing 5-clip BlendTree");

            if (requirePostureTransition)
            {
                bool hasTransition = false;
                foreach (var tr in sm.anyStateTransitions)
                {
                    if (tr.destinationState == targetState)
                    {
                        foreach (var cond in tr.conditions)
                            if (cond.parameter == "Posture" && Mathf.Approximately(cond.threshold, 3f))
                                hasTransition = true;
                    }
                }
                Require(hasTransition, $"{path} missing AnyState Posture==3 transition to '{stateName}'");
            }
        }
    }
}
