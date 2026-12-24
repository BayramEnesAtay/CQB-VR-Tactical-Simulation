using System;
using System.Threading.Tasks;
using CQB.Rescue;
using FloorPlan3D;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using Object = UnityEngine.Object;

namespace CQB.Editor
{
    public static class ValidateRescueAudioAcceptance
    {
        const string Pending = "CQB.ValidateRescueAudioAcceptance";
        const string ScenePath = "Assets/_Project/Scenes/RescueEquipment.unity";
        static readonly Collider[] OverlapHits = new Collider[32];

        public static void Run()
        {
            EditorSceneManager.OpenScene(ScenePath);
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Register()
        {
            EditorApplication.playModeStateChanged += change =>
            {
                if (change != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
                SessionState.EraseBool(Pending);
                EditorApplication.delayCall += Check;
            };
        }

        static async void Check()
        {
            GameObject blocker = null;
            try
            {
                await Task.Delay(500);
                await WaitNextFrame();
                await Until(() =>
                {
                    var initialLayout = Object.FindFirstObjectByType<ScenarioLayout>();
                    return initialLayout != null && initialLayout.Ready;
                }, "Initial ScenarioLayout.Ready", 10.0);

                // =====================================================================
                // 1. Audio Inventory & Full Priority Hierarchy (weapon < door < footstep < ambience)
                // =====================================================================
                var ambiences = Object.FindObjectsByType<RescueRoomAmbience>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None);
                Require(ambiences.Length == 1, $"Expected 1 RescueRoomAmbience instance, found {ambiences.Length}");
                var ambience = ambiences[0];
                Require(ambience.enabled && ambience.gameObject.activeInHierarchy, "RescueRoomAmbience must be active and enabled");
                Require(ambience.outdoorSource != null && ambience.indoorSource != null, "RescueRoomAmbience outdoorSource/indoorSource missing");
                Require(ambience.outdoorSource != ambience.indoorSource, "RescueRoomAmbience outdoorSource and indoorSource must be distinct AudioSources");
                Require(ambience.profile != null, "RescueRoomAmbience.profile is null");

                ValidateAmbientSource(ambience.outdoorSource, "outdoorSource");
                ValidateAmbientSource(ambience.indoorSource, "indoorSource");
                ValidateAmbientClip(ambience.profile.outdoorClip, "outdoorClip");
                ValidateAmbientClip(ambience.profile.indoorClip, "indoorClip");

                int ambiencePriority = Math.Min(ambience.outdoorSource.priority, ambience.indoorSource.priority);

                var weapons = Object.FindObjectsByType<WeaponAudio>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None);
                Require(weapons.Length > 0, "Expected at least 1 WeaponAudio in RescueEquipment.unity");
                int maxWeaponPriority = int.MinValue;
                int checkedWeapons = 0;
                foreach (var weapon in weapons)
                {
                    var weaponSource = weapon.source != null ? weapon.source : weapon.GetComponent<AudioSource>();
                    if (weaponSource == null) continue;
                    checkedWeapons++;
                    if (weaponSource.priority > maxWeaponPriority)
                        maxWeaponPriority = weaponSource.priority;
                }
                Require(checkedWeapons > 0, "No WeaponAudio AudioSource found for priority check");

                var doors = Object.FindObjectsByType<RescueDoor>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.InstanceID);
                Require(doors.Length == 11, $"Expected 11 RescueDoor instances, found {doors.Length}");
                int minDoorPriority = int.MaxValue;
                foreach (var door in doors)
                {
                    var doorAudio = door.GetComponent<RescueDoorAudio>();
                    Require(doorAudio != null && doorAudio.source != null && doorAudio.profile != null,
                        $"Door {door.name} missing RescueDoorAudio wiring");
                    if (doorAudio.source.priority < minDoorPriority)
                        minDoorPriority = doorAudio.source.priority;
                }

                var footsteps = Object.FindObjectsByType<RescueFootstepAudio>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None);
                Require(footsteps.Length == 4, $"Expected 4 RescueFootstepAudio instances, found {footsteps.Length}");
                int minFootstepPriority = int.MaxValue;
                RescueFootstepAudio playerFootstep = null;
                RescueFootstepAudio hostageFootstep = null;
                foreach (var footstep in footsteps)
                {
                    Require(footstep.source != null && footstep.profile != null,
                        $"Footstep {footstep.name} missing source or profile");
                    if (footstep.source.priority < minFootstepPriority)
                        minFootstepPriority = footstep.source.priority;
                    if (footstep.isPlayer)
                        playerFootstep = footstep;
                    else if (footstep.hostageNavigation != null)
                        hostageFootstep = footstep;
                }
                Require(playerFootstep != null && playerFootstep.playerAvatar != null, "Missing player RescueFootstepAudio binding");
                Require(hostageFootstep != null, "Missing hostage RescueFootstepAudio binding");

                Require(
                    maxWeaponPriority < minDoorPriority &&
                    minDoorPriority < minFootstepPriority &&
                    minFootstepPriority < ambiencePriority,
                    $"Priority hierarchy violated: weapon({maxWeaponPriority}) < door({minDoorPriority}) < footstep({minFootstepPriority}) < ambience({ambiencePriority})");

                var allSourcesBefore = Object.FindObjectsByType<AudioSource>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None);
                int totalSourcesBefore = allSourcesBefore.Length;
                int baseSourcesBefore = CountNonShotVoiceSources(allSourcesBefore);
                int activeAtRest = CountPlayingNonAmbientSources(allSourcesBefore, ambience);

                Debug.Log(
                    $"AUDIO INVENTORY: totalSources={totalSourcesBefore}, baseNonVoiceSources={baseSourcesBefore}, " +
                    $"activeNonAmbientAtRest={activeAtRest}, activeAmbient={ambience.ActiveAmbientSourceCount}, " +
                    $"priority(weapon={maxWeaponPriority} < door={minDoorPriority} < footstep={minFootstepPriority} < ambience={ambiencePriority})");

                Require(
                    activeAtRest == 0,
                    $"Expected 0 playing non-ambient AudioSources at rest, found {activeAtRest}");

                // Capture initial layout info for reload checks before mutating anything
                var layout = Object.FindFirstObjectByType<ScenarioLayout>();
                Require(layout != null && layout.primary != null && layout.optional != null, "ScenarioLayout missing actors");
                int initialSeed = layout.Current.Seed;
                bool optionalInitiallyActive = layout.optional.gameObject.activeInHierarchy;
                var optionalWeapon = layout.optional.GetComponent<WeaponAudio>();
                AudioSource optionalWeaponSource = optionalWeapon != null
                    ? (optionalWeapon.source != null ? optionalWeapon.source : optionalWeapon.GetComponent<AudioSource>())
                    : null;
                int optionalVoiceDelta = (!optionalInitiallyActive && optionalWeapon != null && optionalWeaponSource != null)
                    ? Mathf.Clamp(optionalWeapon.maxVoices, 1, 32)
                    : 0;

                // =====================================================================
                // 2. Room Polygon Detection & Smooth Indoor/Outdoor Crossfade
                // =====================================================================
                DisableAutonomousEnemies();

                await WaitSeconds(0.3f);
                Require(!ambience.IsIndoors, "Expected !ambience.IsIndoors at outdoor spawn");
                Require(ambience.CurrentRoomId == null, $"Expected ambience.CurrentRoomId == null at outdoor spawn, got '{ambience.CurrentRoomId}'");
                Require(ambience.IndoorBlend <= 0.05f, $"Expected ambience.IndoorBlend <= 0.05 at outdoor spawn, got {ambience.IndoorBlend:F3}");
                Require(ambience.ActiveAmbientSourceCount <= 1, $"Expected ActiveAmbientSourceCount <= 1 at outdoor spawn, got {ambience.ActiveAmbientSourceCount}");

                var playerCc = playerFootstep.playerAvatar.characterController;
                Require(playerCc != null, "Player CharacterController is null");
                Vector3 outdoorSpawnPos = playerCc.transform.position;

                var floorPlan = ambience.floorPlan != null ? ambience.floorPlan : Object.FindFirstObjectByType<FloorPlanGenerator>();
                Require(floorPlan != null, "FloorPlanGenerator not found");
                FloorPlanScene floorData = floorPlan.lastLoadedScene;
                if (floorData == null && floorPlan.sceneJson != null)
                    floorData = JsonUtility.FromJson<FloorPlanScene>(floorPlan.sceneJson.text);
                Require(floorData != null && floorData.rooms != null && floorData.rooms.Length > 0, "FloorPlanGenerator has no rooms");

                Vector3 indoorRoomCenter = SelectIndoorRoomCenter(floorPlan, floorData, ambience, outdoorSpawnPos.y, out string targetRoomId);
                SetPlayerPosition(playerCc, indoorRoomCenter);

                await WaitSeconds(1.15f);
                Require(ambience.IsIndoors, $"Expected ambience.IsIndoors == true inside room '{targetRoomId}' at {indoorRoomCenter}");
                Require(!string.IsNullOrEmpty(ambience.CurrentRoomId), "Expected non-empty CurrentRoomId indoors");
                Require(ambience.IndoorBlend >= 0.90f, $"Expected ambience.IndoorBlend >= 0.90 indoors, got {ambience.IndoorBlend:F3}");
                Require(ambience.ActiveAmbientSourceCount <= 2, $"Expected ActiveAmbientSourceCount <= 2 indoors, got {ambience.ActiveAmbientSourceCount}");

                Debug.Log(
                    $"AMBIENCE INDOOR PASS: room={ambience.CurrentRoomId}, blend={ambience.IndoorBlend:F3}, " +
                    $"activeAmbient={ambience.ActiveAmbientSourceCount}");

                SetPlayerPosition(playerCc, outdoorSpawnPos);
                await WaitSeconds(1.15f);
                Require(!ambience.IsIndoors, "Expected !ambience.IsIndoors after returning to outdoor spawn");
                Require(ambience.IndoorBlend <= 0.05f, $"Expected ambience.IndoorBlend <= 0.05 after returning outdoors, got {ambience.IndoorBlend:F3}");
                Require(ambience.ActiveAmbientSourceCount <= 1, $"Expected ActiveAmbientSourceCount <= 1 outdoors, got {ambience.ActiveAmbientSourceCount}");

                Debug.Log(
                    $"AMBIENCE OUTDOOR PASS: blend={ambience.IndoorBlend:F3}, " +
                    $"activeAmbient={ambience.ActiveAmbientSourceCount}");

                // =====================================================================
                // 3. Door Open/Close, Blocked Door & Duplicate-Subscription Safety
                // =====================================================================
                RescueDoor testDoor = SelectClearClosedDoor(doors);
                Require(testDoor != null, "No clear closed RescueDoor available for acceptance test");
                var testDoorAudio = testDoor.GetComponent<RescueDoorAudio>();
                Require(testDoorAudio != null, $"{testDoor.name} missing RescueDoorAudio");

                // Lifecycle cycling twice to verify zero duplicate subscriptions
                for (int cycle = 0; cycle < 2; cycle++)
                {
                    testDoorAudio.enabled = false;
                    playerFootstep.enabled = false;
                    ambience.enabled = false;
                    await WaitNextFrame();

                    testDoorAudio.enabled = true;
                    playerFootstep.enabled = true;
                    ambience.enabled = true;
                    await WaitNextFrame();
                }

                Quaternion closedLocalRot = testDoor.transform.localRotation;
                int start0 = testDoorAudio.StartPlayCount;
                int close0 = testDoorAudio.ClosePlayCount;
                int blocked0 = testDoorAudio.BlockedCount;

                // Open door
                testDoor.handle.selectEntered.Invoke(new SelectEnterEventArgs());
                await Until(() => !testDoor.IsSwinging && testDoor.IsOpen, $"{testDoor.name} open complete", 5.0);

                Require(
                    testDoorAudio.StartPlayCount == start0 + 1,
                    $"Duplicate subscription detected on open: expected StartPlayCount={start0 + 1}, got {testDoorAudio.StartPlayCount}");
                Require(
                    testDoorAudio.ClosePlayCount == close0,
                    $"Opening door must not trigger close sound: expected ClosePlayCount={close0}, got {testDoorAudio.ClosePlayCount}");

                // Blocked closing reversal
                blocker = new GameObject("AudioAcceptanceDoorBlocker");
                var blockerCc = blocker.AddComponent<CharacterController>();
                blockerCc.radius = 0.25f;
                blockerCc.height = 1.6f;
                blockerCc.center = new Vector3(0f, 0.8f, 0f);
                PositionBlockerAlongClosingArc(testDoor, closedLocalRot, blocker, blockerCc);

                testDoor.handle.selectEntered.Invoke(new SelectEnterEventArgs());
                await WaitNextFrame();
                await Until(() => !testDoor.IsSwinging, $"{testDoor.name} blocked reversal complete", 5.0);

                Require(
                    testDoorAudio.BlockedCount == blocked0 + 1,
                    $"Expected BlockedCount={blocked0 + 1}, got {testDoorAudio.BlockedCount}");
                Require(testDoor.IsOpen, "Blocked closing reversal must leave door open (IsOpen == true)");
                Require(
                    testDoorAudio.ClosePlayCount == close0,
                    $"Blocked closing reversal must never play close sound: expected ClosePlayCount={close0}, got {testDoorAudio.ClosePlayCount}");

                blocker.SetActive(false);
                Object.Destroy(blocker);
                blocker = null;
                Physics.SyncTransforms();
                await WaitNextFrame();

                // Clean close
                testDoor.handle.selectEntered.Invoke(new SelectEnterEventArgs());
                await Until(() => !testDoor.IsSwinging && !testDoor.IsOpen, $"{testDoor.name} clean close complete", 5.0);

                Require(
                    testDoorAudio.ClosePlayCount == close0 + 1,
                    $"Expected ClosePlayCount={close0 + 1} after clean close, got {testDoorAudio.ClosePlayCount}");

                Debug.Log(
                    $"DOOR ACCEPTANCE PASS: door={testDoor.name}, startDelta={testDoorAudio.StartPlayCount - start0}, " +
                    $"blockedDelta={testDoorAudio.BlockedCount - blocked0}, closeDelta={testDoorAudio.ClosePlayCount - close0}");

                // =====================================================================
                // 4. Hostage Follow/Wait & Evacuation Audio Cleanliness
                // =====================================================================
                var mission = layout.GetComponent<MissionController>();
                Require(mission != null && mission.zone != null && mission.zone.hostage != null,
                    "MissionController/RescueZone/HostageDecision missing");

                Require(mission.Begin(), "MissionController.Begin() returned false");
                Require(mission.State == MissionState.Running, $"Expected MissionState.Running, got {mission.State}");

                var hostage = mission.zone.hostage;
                Require(hostage.State == HostageState.Waiting, $"Expected initial HostageState.Waiting, got {hostage.State}");

                // Follow -> Wait -> Follow
                hostage.ToggleFollow();
                Require(hostage.State == HostageState.Following, $"Expected HostageState.Following after 1st ToggleFollow, got {hostage.State}");
                await WaitSeconds(0.1f);

                hostage.ToggleFollow();
                Require(hostage.State == HostageState.Waiting, $"Expected HostageState.Waiting after 2nd ToggleFollow, got {hostage.State}");
                await WaitSeconds(0.1f);

                hostage.ToggleFollow();
                Require(hostage.State == HostageState.Following, $"Expected HostageState.Following after 3rd ToggleFollow, got {hostage.State}");
                await WaitSeconds(0.2f);

                Require(
                    hostageFootstep != null && hostageFootstep.source != null && hostageFootstep.profile != null,
                    "Hostage RescueFootstepAudio invalid during Follow/Wait flow");

                // Evacuate hostage to RescueZone center
                Collider zoneCollider = mission.zone.GetComponent<Collider>();
                Vector3 zoneCenter = zoneCollider != null ? zoneCollider.bounds.center : mission.zone.transform.position;
                var hostageAgent = hostage.GetComponent<NavMeshAgent>();
                if (hostageAgent != null && hostageAgent.isOnNavMesh)
                {
                    if (!hostageAgent.Warp(zoneCenter))
                    {
                        if (NavMesh.SamplePosition(zoneCenter, out NavMeshHit hit, 1.5f, hostageAgent.areaMask))
                            hostageAgent.Warp(hit.position);
                        else
                            hostage.transform.position = zoneCenter;
                    }
                }
                else
                {
                    hostage.transform.position = zoneCenter;
                }
                Physics.SyncTransforms();

                await Until(() => mission.State == MissionState.Success, "Hostage evacuation MissionState.Success", 1.5);
                Require(hostage.State == HostageState.Rescued, $"Expected HostageState.Rescued, got {hostage.State}");

                Debug.Log($"HOSTAGE FLOW PASS: state={hostage.State}, mission={mission.State}");

                // Clear all scene object references before reload to prevent stale references
                ambience = null;
                doors = null;
                footsteps = null;
                playerFootstep = null;
                hostageFootstep = null;
                playerCc = null;
                floorPlan = null;
                testDoor = null;
                testDoorAudio = null;
                mission = null;
                hostage = null;
                layout = null;

                // =====================================================================
                // 5. Same Scenario Reload (1 NPC) & New Scenario Reload (2 NPC) + Leak & GC Check
                // =====================================================================
                await ReloadSceneAsync(initialSeed);
                await WaitSeconds(0.5f);

                var sameLayout = Object.FindFirstObjectByType<ScenarioLayout>();
                Require(sameLayout != null && sameLayout.Ready, "ScenarioLayout not ready after same-scenario reload");
                Require(sameLayout.Current.Seed == initialSeed,
                    $"Expected same reload seed {initialSeed}, got {sameLayout.Current.Seed}");

                int activeEnemiesSame = CountActiveEnemies();
                Require(activeEnemiesSame == 1, $"Expected 1 active enemy on same-scenario reload, found {activeEnemiesSame}");

                var sameAmbiences = Object.FindObjectsByType<RescueRoomAmbience>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None);
                Require(sameAmbiences.Length == 1, $"Expected 1 RescueRoomAmbience after reload, found {sameAmbiences.Length}");
                Require(sameAmbiences[0].ActiveAmbientSourceCount <= 2,
                    $"Expected ActiveAmbientSourceCount <= 2 after same reload, got {sameAmbiences[0].ActiveAmbientSourceCount}");

                var sameDoors = Object.FindObjectsByType<RescueDoor>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None);
                Require(sameDoors.Length == 11, $"Expected 11 RescueDoors after reload, found {sameDoors.Length}");
                foreach (var d in sameDoors)
                {
                    var da = d.GetComponent<RescueDoorAudio>();
                    Require(da != null && da.source != null && da.profile != null,
                        $"Door {d.name} missing RescueDoorAudio after reload");
                }

                var sameFootsteps = Object.FindObjectsByType<RescueFootstepAudio>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None);
                Require(sameFootsteps.Length == 4, $"Expected 4 RescueFootstepAudio after reload, found {sameFootsteps.Length}");

                var sameAllSources = Object.FindObjectsByType<AudioSource>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None);
                int sameTotalSources = sameAllSources.Length;
                Require(
                    sameTotalSources == totalSourcesBefore,
                    $"AudioSource leak detected on same-scenario reload: before={totalSourcesBefore}, after={sameTotalSources}");

                Debug.Log($"SAME SCENARIO RELOAD PASS: seed={initialSeed}, activeEnemies={activeEnemiesSame}, totalAudioSources={sameTotalSources}");

                // Find and load a valid 2-NPC seed in 1..25
                int twoNpcSeed = -1;
                for (int seed = 1; seed <= 25; seed++)
                {
                    var probeLayout = Object.FindFirstObjectByType<ScenarioLayout>();
                    if (probeLayout != null && probeLayout.Preview(seed).Optional == null)
                        continue;

                    await ReloadSceneAsync(seed);
                    await WaitSeconds(0.4f);

                    var candidateLayout = Object.FindFirstObjectByType<ScenarioLayout>();
                    if (candidateLayout != null &&
                        candidateLayout.primary != null && candidateLayout.primary.gameObject.activeInHierarchy &&
                        candidateLayout.optional != null && candidateLayout.optional.gameObject.activeInHierarchy)
                    {
                        twoNpcSeed = seed;
                        break;
                    }
                }
                Require(twoNpcSeed > 0, "Could not find a valid 2-NPC scenario seed in range 1..25");

                var doubleLayout = Object.FindFirstObjectByType<ScenarioLayout>();
                Require(
                    doubleLayout != null &&
                    doubleLayout.primary.gameObject.activeInHierarchy &&
                    doubleLayout.optional.gameObject.activeInHierarchy,
                    $"Expected both primary and optional NPCs active for twoNpcSeed={twoNpcSeed}");

                var primaryFootstep = doubleLayout.primary.GetComponent<RescueFootstepAudio>();
                var optionalFootstep = doubleLayout.optional.GetComponent<RescueFootstepAudio>();
                Require(primaryFootstep != null && primaryFootstep.source != null && primaryFootstep.profile != null,
                    "Primary NPC missing valid RescueFootstepAudio in 2-NPC layout");
                Require(optionalFootstep != null && optionalFootstep.source != null && optionalFootstep.profile != null,
                    "Optional NPC missing valid RescueFootstepAudio in 2-NPC layout");

                var doubleAmbiences = Object.FindObjectsByType<RescueRoomAmbience>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None);
                Require(doubleAmbiences.Length == 1, $"Expected 1 RescueRoomAmbience in 2-NPC layout, found {doubleAmbiences.Length}");
                Require(doubleAmbiences[0].ActiveAmbientSourceCount <= 2,
                    $"Expected ActiveAmbientSourceCount <= 2 in 2-NPC layout, got {doubleAmbiences[0].ActiveAmbientSourceCount}");

                var doubleAllSources = Object.FindObjectsByType<AudioSource>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None);
                int doubleTotalSources = doubleAllSources.Length;
                int doubleBaseSources = CountNonShotVoiceSources(doubleAllSources);
                int expectedDoubleSources = totalSourcesBefore + optionalVoiceDelta;

                Require(
                    doubleBaseSources == baseSourcesBefore,
                    $"Persistent AudioSource leak detected in 2-NPC reload: baseBefore={baseSourcesBefore}, baseAfter={doubleBaseSources}");
                Require(
                    doubleTotalSources == expectedDoubleSources,
                    $"Unexpected AudioSource count in 2-NPC reload: expected={expectedDoubleSources} (before={totalSourcesBefore} + optionalWeaponVoices={optionalVoiceDelta}), actual={doubleTotalSources}");

                // Steady-state GC check across 15 frames with autonomous AI paused
                DisableAutonomousEnemies();
                await WaitFrames(3);

                long gcSum = 0;
                long gcPeak = 0;
                int gcSamples = 0;
                using (var gcRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame"))
                {
                    for (int i = 0; i < 15; i++)
                    {
                        await WaitNextFrame();
                        if (gcRecorder.Valid)
                        {
                            long bytes = gcRecorder.LastValue;
                            gcSum += bytes;
                            if (bytes > gcPeak) gcPeak = bytes;
                            gcSamples++;
                        }
                    }
                }

                string gcSummary = gcSamples > 0
                    ? $"gcAvgBytes={gcSum / (double)gcSamples:F1}, gcPeakBytes={gcPeak} (Editor overhead; measure Quest 2 device separately)"
                    : "gcRecorder=unavailable";

                Debug.Log($"AUDIO ACCEPTANCE GC ({gcSamples} frames): {gcSummary}");
                Debug.Log(
                    $"AUDIO ACCEPTANCE PASS: singleNpc=True, doubleNpc=True, twoNpcSeed={twoNpcSeed}, " +
                    $"doors=OK, blockedDoor=OK, hostageFlow=OK, ambienceCrossfade=OK, sameAndNewReload=OK, " +
                    $"duplicateSubs=0, totalAudioSources={sameTotalSources}, activeNonAmbientAtRest={activeAtRest}, " +
                    $"activeAmbient<=2, {gcSummary}");

                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorApplication.Exit(1);
            }
            finally
            {
                if (blocker != null)
                {
                    blocker.SetActive(false);
                    Object.Destroy(blocker);
                    Physics.SyncTransforms();
                }
            }
        }

        static void ValidateAmbientSource(AudioSource src, string label)
        {
            Require(src != null, $"RescueRoomAmbience.{label} is null");
            Require(Mathf.Approximately(src.spatialBlend, 0f), $"{label} spatialBlend must be 0.0 (2D), got {src.spatialBlend}");
            Require(src.loop, $"{label} loop must be true");
            Require(!src.playOnAwake, $"{label} playOnAwake must be false");
            Require(src.priority >= 210, $"{label} priority must be >= 210, got {src.priority}");
        }

        static void ValidateAmbientClip(AudioClip clip, string label)
        {
            Require(clip != null, $"RescueAmbienceProfile.{label} is null");
            Require(clip.channels == 1, $"{label} ({clip.name}) must be mono (channels == 1), got {clip.channels}");
            Require(
                clip.loadType == AudioClipLoadType.CompressedInMemory,
                $"{label} ({clip.name}) must have loadType == CompressedInMemory, got {clip.loadType}");
        }

        static int CountNonShotVoiceSources(AudioSource[] sources)
        {
            int count = 0;
            foreach (var src in sources)
            {
                if (src == null) continue;
                if (src.gameObject.name.StartsWith("ShotVoice_", StringComparison.Ordinal))
                    continue;
                count++;
            }
            return count;
        }

        static int CountPlayingNonAmbientSources(AudioSource[] sources, RescueRoomAmbience ambience)
        {
            int playing = 0;
            foreach (var src in sources)
            {
                if (src == null) continue;
                if (ambience != null && (src == ambience.outdoorSource || src == ambience.indoorSource))
                    continue;
                if (src.isPlaying)
                    playing++;
            }
            return playing;
        }

        static int CountActiveEnemies()
        {
            int count = 0;
            var enemies = Object.FindObjectsByType<EnemyScenarioActor>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            foreach (var enemy in enemies)
            {
                if (enemy != null && enemy.gameObject.activeInHierarchy)
                    count++;
            }
            return count;
        }

        static void DisableAutonomousEnemies()
        {
            var enemies = Object.FindObjectsByType<EnemyScenarioActor>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            foreach (var enemy in enemies)
            {
                if (enemy != null && enemy.gameObject.activeInHierarchy)
                    enemy.SetAutonomousEnabled(false);
            }
        }

        static Vector3 SelectIndoorRoomCenter(
            FloorPlanGenerator floorPlan,
            FloorPlanScene floorData,
            RescueRoomAmbience ambience,
            float playerY,
            out string selectedRoomId)
        {
            Room fallbackRoom = null;
            Vector3 fallbackPos = default;

            foreach (var room in floorData.rooms)
            {
                if (room == null || room.center == null || room.area < 1.0f)
                    continue;

                Vector3 worldCenter = floorPlan.transform.TransformPoint(room.center.ToVector3());
                Vector3 candidate = new Vector3(worldCenter.x, playerY, worldCenter.z);

                if (fallbackRoom == null)
                {
                    fallbackRoom = room;
                    fallbackPos = candidate;
                }

                if (ambience.TryFindRoomAtWorldPosition(candidate, out string detectedId))
                {
                    selectedRoomId = !string.IsNullOrEmpty(detectedId) ? detectedId : room.id;
                    return candidate;
                }
            }

            Require(fallbackRoom != null, "No indoor room with area >= 1.0 found in FloorPlanScene");
            selectedRoomId = fallbackRoom.id;
            return fallbackPos;
        }

        static void SetPlayerPosition(CharacterController cc, Vector3 position)
        {
            bool wasEnabled = cc.enabled;
            cc.enabled = false;
            cc.transform.position = position;
            cc.enabled = wasEnabled;
            Physics.SyncTransforms();
        }

        static RescueDoor SelectClearClosedDoor(RescueDoor[] doors)
        {
            RescueDoor fallback = null;
            foreach (var door in doors)
            {
                if (door == null || door.IsOpen || Mathf.Approximately(door.openAngle, 0f)) continue;
                if (fallback == null) fallback = door;
                if (HasClearSwingPath(door, door.transform.localRotation))
                    return door;
            }
            return fallback;
        }

        static bool HasClearSwingPath(RescueDoor door, Quaternion closedLocalRot)
        {
            foreach (float t in new[] { 0.15f, 0.35f, 0.5f, 0.7f, 0.85f, 1.0f })
            {
                Quaternion testLocal = closedLocalRot * Quaternion.Euler(0f, door.openAngle * t, 0f);
                if (OverlapsPlayerOrHostageAt(door, testLocal))
                    return false;
            }
            return true;
        }

        static void PositionBlockerAlongClosingArc(
            RescueDoor door,
            Quaternion closedLocalRot,
            GameObject blocker,
            CharacterController cc)
        {
            Quaternion openLocalRot = door.transform.localRotation;
            Quaternion midLocalRot = closedLocalRot * Quaternion.Euler(0f, door.openAngle * 0.5f, 0f);
            Quaternion step1LocalRot = closedLocalRot * Quaternion.Euler(0f, Mathf.MoveTowards(door.openAngle, 0f, 4f), 0f);

            Quaternion midRoot = door.transform.parent ? door.transform.parent.rotation * midLocalRot : midLocalRot;
            Quaternion deltaToMid = midRoot * Quaternion.Inverse(door.transform.rotation);
            Vector3 leafOffsetAtOpen = door.leaf.transform.TransformPoint(door.leaf.center) - door.transform.position;
            Vector3 midOffset = deltaToMid * leafOffsetAtOpen;
            Vector3 midFlat = new Vector3(midOffset.x, 0f, midOffset.z);
            float leafBaseY = door.leaf.bounds.min.y;

            foreach (float radialScale in new[] { 1.45f, 1.25f, 1.0f })
            {
                blocker.transform.position = new Vector3(
                    door.transform.position.x + midFlat.x * radialScale,
                    leafBaseY,
                    door.transform.position.z + midFlat.z * radialScale);
                Physics.SyncTransforms();

                bool clearAtOpen = !OverlapsColliderAt(door, openLocalRot, cc);
                bool clearAtStep1 = !OverlapsColliderAt(door, step1LocalRot, cc);
                bool hitsAtMid = OverlapsColliderAt(door, midLocalRot, cc);

                if (clearAtOpen && clearAtStep1 && hitsAtMid)
                    return;
            }

            blocker.transform.position = new Vector3(
                door.transform.position.x + midFlat.x,
                leafBaseY,
                door.transform.position.z + midFlat.z);
            Physics.SyncTransforms();
            Debug.LogWarning($"AudioAcceptanceDoorBlocker fell back to leaf center at mid-arc for {door.name}");
        }

        static int ProbeDoorLeaf(RescueDoor door, Quaternion testLocal)
        {
            Quaternion testRoot = door.transform.parent ? door.transform.parent.rotation * testLocal : testLocal;
            Quaternion delta = testRoot * Quaternion.Inverse(door.transform.rotation);
            Vector3 c = door.transform.position + delta * (door.leaf.transform.TransformPoint(door.leaf.center) - door.transform.position);
            Vector3 h = Vector3.Scale(door.leaf.size, door.leaf.transform.lossyScale) * 0.5f;
            h = new Vector3(Mathf.Abs(h.x), Mathf.Abs(h.y), Mathf.Abs(h.z));
            return Physics.OverlapBoxNonAlloc(c, h, OverlapHits, delta * door.leaf.transform.rotation, ~0, QueryTriggerInteraction.Ignore);
        }

        static bool OverlapsPlayerOrHostageAt(RescueDoor door, Quaternion testLocal)
        {
            int n = ProbeDoorLeaf(door, testLocal);
            for (int i = 0; i < n; i++)
            {
                if (OverlapHits[i] is CharacterController ||
                    OverlapHits[i].GetComponentInParent<HostageDecision>() != null)
                    return true;
            }
            return false;
        }

        static bool OverlapsColliderAt(RescueDoor door, Quaternion testLocal, Collider target)
        {
            int n = ProbeDoorLeaf(door, testLocal);
            for (int i = 0; i < n; i++)
            {
                if (OverlapHits[i] == target)
                    return true;
            }
            return false;
        }

        static async Task ReloadSceneAsync(int seed)
        {
            ScenarioLayout.RequestReload(ScenePath, seed);
            var op = EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Require(op != null, $"LoadSceneAsyncInPlayMode returned null for seed={seed}");

            double deadline = EditorApplication.timeSinceStartup + 20.0;
            while (!op.isDone)
            {
                if (EditorApplication.timeSinceStartup >= deadline)
                    throw new TimeoutException($"Scene reload timed out for seed={seed}");
                await WaitNextFrame();
            }

            await WaitNextFrame();
            await Until(() =>
            {
                var l = Object.FindFirstObjectByType<ScenarioLayout>();
                return l != null && l.Ready;
            }, $"ScenarioLayout.Ready after reload seed={seed}", 10.0);
        }

        static async Task WaitFrames(int count)
        {
            for (int i = 0; i < count; i++)
                await WaitNextFrame();
        }

        static async Task WaitSeconds(float seconds)
        {
            float targetTime = Time.time + seconds;
            double deadline = EditorApplication.timeSinceStartup + Math.Max(3.0, seconds + 2.0);
            while (Time.time < targetTime && EditorApplication.timeSinceStartup < deadline)
                await WaitNextFrame();
        }

        static async Task WaitNextFrame()
        {
            int startFrame = Time.frameCount;
            double deadline = EditorApplication.timeSinceStartup + 2.0;
            while (Time.frameCount == startFrame && EditorApplication.timeSinceStartup < deadline)
                await Task.Yield();
        }

        static async Task Until(Func<bool> condition, string label, double timeoutSeconds)
        {
            double end = EditorApplication.timeSinceStartup + timeoutSeconds;
            while (!condition())
            {
                if (EditorApplication.timeSinceStartup >= end)
                    throw new TimeoutException(label + " timed out");
                await Task.Delay(15);
            }
        }

        static void Require(bool valid, string message)
        {
            if (!valid) throw new InvalidOperationException(message);
        }
    }
}
