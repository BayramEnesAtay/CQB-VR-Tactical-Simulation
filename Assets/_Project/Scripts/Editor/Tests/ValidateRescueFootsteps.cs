using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using CQB.Rescue;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace CQB.Editor
{
    public static class ValidateRescueFootsteps
    {
        const string Pending = "CQB.ValidateRescueFootsteps";
        const string ScenePath = "Assets/_Project/Scenes/RescueEquipment.unity";
        static readonly RaycastHit[] GroundHits = new RaycastHit[16];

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
            CharacterController playerCc = null;
            Transform headCamera = null;
            Vector3 origCcPos = default;
            Quaternion origCcRot = default;
            Vector3 origHeadLocalPos = default;
            Quaternion origHeadLocalRot = default;
            bool savedPlayerPose = false;

            EnemyScenarioActor testedEnemy = null;
            Transform savedEnemyMarker = null;
            bool replacedEnemyMarker = false;
            GameObject tempEnemyMarker = null;

            Action<Scene, Vector3> onShotLaunched = null;
            Action<Scene, Vector3, Transform> onShotSourceLaunched = null;

            try
            {
                await Task.Delay(500);
                await WaitNextFrame();

                // 1. Wiring, Mono, 3D, Shared Profile & Priority Check
                var footsteps = Object.FindObjectsByType<RescueFootstepAudio>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None);
                Require(footsteps.Length == 4, $"Expected 4 RescueFootstepAudio instances, found {footsteps.Length}");

                RescueFootstepAudioProfile sharedProfile = null;
                RescueFootstepAudio playerFootstep = null;
                RescueFootstepAudio hostageFootstep = null;
                var enemyFootsteps = new List<RescueFootstepAudio>(2);

                int activeFootstepSourcesAtRest = 0;
                int minFootstepPriority = int.MaxValue;

                foreach (var footstep in footsteps)
                {
                    Require(footstep.enabled, $"{footstep.name} RescueFootstepAudio component is disabled");
                    Require(footstep.source != null, $"{footstep.name} RescueFootstepAudio.source is null");
                    Require(footstep.profile != null, $"{footstep.name} RescueFootstepAudio.profile is null");

                    if (sharedProfile == null)
                    {
                        sharedProfile = footstep.profile;
                        ValidateProfile(sharedProfile);
                    }
                    else
                    {
                        Require(
                            ReferenceEquals(footstep.profile, sharedProfile),
                            $"{footstep.name} does not share the same RescueFootstepAudioProfile asset reference");
                    }

                    var src = footstep.source;
                    Require(
                        Mathf.Approximately(src.spatialBlend, 1f),
                        $"{footstep.name} AudioSource.spatialBlend must be 1.0, got {src.spatialBlend}");
                    Require(!src.playOnAwake, $"{footstep.name} AudioSource.playOnAwake must be false");
                    Require(!src.loop, $"{footstep.name} AudioSource.loop must be false");
                    Require(
                        Mathf.Approximately(src.dopplerLevel, 0f),
                        $"{footstep.name} AudioSource.dopplerLevel must be 0.0, got {src.dopplerLevel}");
                    Require(
                        src.priority >= 175,
                        $"{footstep.name} AudioSource.priority must be >= 175, got {src.priority}");

                    if (src.isPlaying) activeFootstepSourcesAtRest++;
                    if (src.priority < minFootstepPriority) minFootstepPriority = src.priority;

                    if (footstep.isPlayer)
                    {
                        Require(playerFootstep == null, "Expected exactly 1 player RescueFootstepAudio");
                        playerFootstep = footstep;
                    }
                    else if (footstep.hostageNavigation != null)
                    {
                        Require(hostageFootstep == null, "Expected exactly 1 hostage RescueFootstepAudio");
                        hostageFootstep = footstep;
                    }
                    else if (footstep.enemyAnimation != null)
                    {
                        enemyFootsteps.Add(footstep);
                    }
                    else
                    {
                        throw new InvalidOperationException(
                            $"{footstep.name} RescueFootstepAudio has no actor role binding");
                    }
                }

                Require(playerFootstep != null, "Missing player RescueFootstepAudio (isPlayer == true)");
                Require(playerFootstep.playerAvatar != null, "Player RescueFootstepAudio.playerAvatar is null");
                Require(hostageFootstep != null, "Missing hostage RescueFootstepAudio (hostageNavigation != null)");
                Require(enemyFootsteps.Count == 2, $"Expected 2 enemy RescueFootstepAudio instances, found {enemyFootsteps.Count}");
                Require(
                    activeFootstepSourcesAtRest == 0,
                    $"Expected 0 playing footstep AudioSources at rest, found {activeFootstepSourcesAtRest}");

                // Priority ordering: weapon < door < footstep
                var doorAudios = Object.FindObjectsByType<RescueDoorAudio>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None);
                Require(doorAudios.Length > 0, "Expected at least 1 RescueDoorAudio in RescueEquipment.unity");
                int minDoorPriority = int.MaxValue;
                int checkedDoorSources = 0;
                foreach (var doorAudio in doorAudios)
                {
                    var doorSrc = doorAudio.source != null
                        ? doorAudio.source
                        : (doorAudio.door != null && doorAudio.door.leaf != null
                            ? doorAudio.door.leaf.GetComponent<AudioSource>()
                            : null);
                    Require(doorSrc != null, $"{doorAudio.name} missing door AudioSource");
                    checkedDoorSources++;
                    if (doorSrc.priority < minDoorPriority) minDoorPriority = doorSrc.priority;
                    Require(
                        minFootstepPriority > doorSrc.priority,
                        $"Footstep priority ({minFootstepPriority}) must be > RescueDoorAudio priority ({doorSrc.priority}) on {doorAudio.name}");
                }
                Require(checkedDoorSources > 0, "No RescueDoorAudio sources checked for priority");

                var allWeapons = Object.FindObjectsByType<WeaponAudio>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None);
                Require(allWeapons.Length > 0, "Expected at least 1 WeaponAudio in RescueEquipment.unity");
                int checkedWeaponSources = 0;
                foreach (var weapon in allWeapons)
                {
                    var weaponSrc = weapon.source != null ? weapon.source : weapon.GetComponent<AudioSource>();
                    if (weaponSrc == null) continue;
                    checkedWeaponSources++;
                    Require(
                        minDoorPriority > weaponSrc.priority,
                        $"Door priority ({minDoorPriority}) must be > WeaponAudio priority ({weaponSrc.priority}) on {weapon.name}");
                    Require(
                        minFootstepPriority > weaponSrc.priority,
                        $"Footstep priority ({minFootstepPriority}) must be > WeaponAudio priority ({weaponSrc.priority}) on {weapon.name}");
                }
                Require(checkedWeaponSources > 0, "No WeaponAudio sources checked for priority");

                // 2. Negative Tests — Idle, Head Movement, Turning In Place, Crouching = 0 steps
                var allEnemies = Object.FindObjectsByType<EnemyScenarioActor>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None);
                foreach (var enemy in allEnemies)
                {
                    if (enemy.gameObject.activeInHierarchy)
                        enemy.SetAutonomousEnabled(false);
                }

                await WaitFrames(10);

                Require(
                    playerFootstep.StepCount == 0,
                    $"Expected player StepCount == 0 after 10 idle frames, got {playerFootstep.StepCount}");
                Require(
                    hostageFootstep.StepCount == 0,
                    $"Expected hostage StepCount == 0 after 10 idle frames, got {hostageFootstep.StepCount}");

                var avatar = playerFootstep.playerAvatar;
                headCamera = avatar.headCamera;
                playerCc = avatar.characterController;
                Require(headCamera != null, "VRAvatarController.headCamera is null");
                Require(playerCc != null, "VRAvatarController.characterController is null");

                var sampleMotionMethod = typeof(VRAvatarController).GetMethod(
                    "SampleMotion",
                    BindingFlags.NonPublic | BindingFlags.Instance,
                    null,
                    new[] { typeof(bool), typeof(float) },
                    null);
                Require(sampleMotionMethod != null, "VRAvatarController.SampleMotion(bool, float) not found via reflection");
                var sampleMotion = (Action<bool, float>)Delegate.CreateDelegate(
                    typeof(Action<bool, float>),
                    avatar,
                    sampleMotionMethod);

                origCcPos = playerCc.transform.position;
                origCcRot = playerCc.transform.rotation;
                origHeadLocalPos = headCamera.localPosition;
                origHeadLocalRot = headCamera.localRotation;
                savedPlayerPose = true;

                // Prime previousPosition
                sampleMotion(false, 0.05f);

                // Head rotation (+/-45 deg) + lean + crouch shift without moving CharacterController
                for (int i = 0; i < 12; i++)
                {
                    float yaw = (i % 2 == 0) ? 45f : -45f;
                    headCamera.localRotation = origHeadLocalRot * Quaternion.Euler(0f, yaw, 0f);
                    headCamera.localPosition = origHeadLocalPos + new Vector3(-0.08f, -0.5f, 0.08f);
                    sampleMotion(false, 0.05f);
                }

                Require(
                    playerFootstep.StepCount == 0,
                    $"Head rotation/lean/crouch must produce 0 footsteps, got {playerFootstep.StepCount}");

                headCamera.localPosition = origHeadLocalPos;
                headCamera.localRotation = origHeadLocalRot;

                // Turn CharacterController in place by 90 deg across 8 calls (no XZ translation)
                for (int i = 1; i <= 8; i++)
                {
                    playerCc.transform.rotation = origCcRot * Quaternion.Euler(0f, 90f * (i / 8f), 0f);
                    sampleMotion(false, 0.05f);
                }

                Require(
                    playerFootstep.StepCount == 0,
                    $"Turning in place must produce 0 footsteps, got {playerFootstep.StepCount}");

                playerCc.transform.rotation = origCcRot;
                Physics.SyncTransforms();

                // 3. Positive Player Movement & Surface Discrimination (Outdoor vs Indoor)
                var slabObj = GameObject.Find("Building_Floor_Slab");
                Collider slabCollider = slabObj != null ? slabObj.GetComponent<Collider>() : null;
                Require(slabCollider != null, "Building_Floor_Slab with Collider not found in RescueEquipment.unity");

                Vector3 outdoorDir = PickOutdoorWalkDirection(playerCc, origCcPos, slabCollider);
                sampleMotion(false, 0.05f);

                for (int i = 1; i <= 14; i++)
                {
                    SetPlayerPosition(playerCc, origCcPos + outdoorDir * (0.12f * i));
                    sampleMotion(false, 0.08f);
                }

                int outdoorSteps = playerFootstep.OutdoorStepCount;
                Require(
                    outdoorSteps >= 1,
                    $"Expected player OutdoorStepCount >= 1 after 1.68 m outdoor walk, got {outdoorSteps}");
                Require(
                    playerFootstep.LastSurface == FootstepSurface.Outdoor,
                    $"Expected LastSurface == Outdoor after outdoor walk, got {playerFootstep.LastSurface}");

                // Allow Time.time to advance past any step interval cooldown before indoor segment
                await WaitSeconds(0.35f);

                Bounds slabBounds = slabCollider.bounds;
                Vector3 indoorStart = new Vector3(slabBounds.center.x, slabBounds.max.y, slabBounds.center.z);
                Vector3 indoorDir = PickIndoorWalkDirection(indoorStart, slabBounds, 0.12f * 14f);

                // Ensure motionSource is characterController before testing warp guard
                sampleMotion(false, 0.08f);
                int stepsBeforeWarp = playerFootstep.StepCount;
                SetPlayerPosition(playerCc, indoorStart);
                sampleMotion(false, 0.08f);

                Require(
                    playerFootstep.StepCount == stepsBeforeWarp,
                    $"Teleporting to Building_Floor_Slab must trigger warp guard with 0 burst steps (before={stepsBeforeWarp}, after={playerFootstep.StepCount})");

                int indoor0 = playerFootstep.IndoorStepCount;
                for (int i = 1; i <= 14; i++)
                {
                    SetPlayerPosition(playerCc, indoorStart + indoorDir * (0.12f * i));
                    sampleMotion(false, 0.08f);
                }

                int indoorSteps = playerFootstep.IndoorStepCount - indoor0;
                Require(
                    indoorSteps > 0,
                    $"Expected player IndoorStepCount > {indoor0} after 1.68 m indoor walk, got {playerFootstep.IndoorStepCount}");
                Require(
                    playerFootstep.LastSurface == FootstepSurface.Indoor,
                    $"Expected LastSurface == Indoor after indoor walk, got {playerFootstep.LastSurface}");

                Debug.Log(
                    $"FOOTSTEP SURFACE CHECK: outdoorSteps={outdoorSteps}, indoorSteps={indoorSteps}, " +
                    $"playerIsPlaying={playerFootstep.source.isPlaying}, speakerMode={AudioSettings.speakerMode}");

                // Restore player to outdoor spawn cleanly (warp guard keeps previousPosition synced)
                SetPlayerPosition(playerCc, origCcPos);
                sampleMotion(false, 0.08f);

                // 4. Enemy Walking Footsteps & OnDisable Stop
                RescueFootstepAudio activeEnemyFootstep = null;
                foreach (var ef in enemyFootsteps)
                {
                    if (ef.gameObject.activeInHierarchy)
                    {
                        activeEnemyFootstep = ef;
                        break;
                    }
                }
                Require(activeEnemyFootstep != null, "No active enemy RescueFootstepAudio found in RescueEquipment.unity");

                testedEnemy = activeEnemyFootstep.enemyAnimation.GetComponentInParent<EnemyScenarioActor>();
                Require(testedEnemy != null, $"Active enemy {activeEnemyFootstep.name} missing EnemyScenarioActor");
                var enemyAgent = testedEnemy.GetComponent<NavMeshAgent>();
                Require(enemyAgent != null && enemyAgent.isOnNavMesh, $"Active enemy {testedEnemy.name} NavMeshAgent not on NavMesh");

                testedEnemy.SetAutonomousEnabled(false);
                await Until(() => testedEnemy.CurrentAction == EnemyAction.Idle, "Active enemy enters Idle", 3.0);

                int enemyStartSteps = activeEnemyFootstep.StepCount;
                await WaitFrames(10);
                Require(
                    activeEnemyFootstep.StepCount == enemyStartSteps,
                    $"Idle enemy must not emit footsteps: expected {enemyStartSteps}, got {activeEnemyFootstep.StepCount}");

                if (!HasValidEnemyMoveMarker(testedEnemy, enemyAgent))
                {
                    Vector3 validPoint = FindReachableNavMeshPoint(testedEnemy.transform.position, enemyAgent);
                    tempEnemyMarker = new GameObject("FootstepTestEnemyMarker");
                    tempEnemyMarker.transform.position = validPoint;
                    savedEnemyMarker = testedEnemy.marker;
                    testedEnemy.marker = tempEnemyMarker.transform;
                    replacedEnemyMarker = true;
                }

                testedEnemy.RequestMove();
                await Until(
                    () => activeEnemyFootstep.StepCount > enemyStartSteps,
                    $"Active enemy ({testedEnemy.name}) walking footsteps",
                    6.0);

                int enemySteps = activeEnemyFootstep.StepCount - enemyStartSteps;

                testedEnemy.gameObject.SetActive(false);
                Require(
                    !activeEnemyFootstep.source.isPlaying,
                    $"Disabling active enemy ({testedEnemy.name}) must stop its footstep AudioSource");

                testedEnemy.State.FinishMove();
                testedEnemy.gameObject.SetActive(true);
                await WaitNextFrame();
                testedEnemy.SetAutonomousEnabled(false);

                // 5. WeaponAudio Coexistence & Perception Isolation
                int shotEvents = 0;
                int shotSourceEvents = 0;
                onShotLaunched = (_, _) => shotEvents++;
                onShotSourceLaunched = (_, _, _) => shotSourceEvents++;
                WeaponProjectileFlight.ShotLaunched += onShotLaunched;
                WeaponProjectileFlight.ShotSourceLaunched += onShotSourceLaunched;

                await WaitSeconds(0.35f);

                SetPlayerPosition(playerCc, indoorStart);
                sampleMotion(false, 0.08f);

                int preIsolationIndoor = playerFootstep.IndoorStepCount;
                for (int i = 1; i <= 14; i++)
                {
                    SetPlayerPosition(playerCc, indoorStart + indoorDir * (0.12f * i));
                    sampleMotion(false, 0.08f);
                    if (playerFootstep.IndoorStepCount > preIsolationIndoor)
                        break;
                }

                Require(
                    playerFootstep.IndoorStepCount > preIsolationIndoor,
                    "Expected 1 indoor player step during perception isolation check");

                bool perceptionIsolated = shotEvents == 0 && shotSourceEvents == 0;
                Require(
                    perceptionIsolated,
                    $"Footsteps must not fire WeaponProjectileFlight shot events (shotEvents={shotEvents}, shotSourceEvents={shotSourceEvents})");

                // Restore player position after isolation step
                SetPlayerPosition(playerCc, origCcPos);
                sampleMotion(false, 0.08f);

                var activeWeapons = Object.FindObjectsByType<WeaponAudio>(FindObjectsSortMode.None);
                WeaponAudio testWeapon = null;
                foreach (var w in activeWeapons)
                {
                    var ws = w.source != null ? w.source : w.GetComponent<AudioSource>();
                    if (ws != null && ws.clip != null)
                    {
                        testWeapon = w;
                        break;
                    }
                }
                Require(testWeapon != null, "No active WeaponAudio with valid AudioClip found for coexistence test");

                bool weaponCoexist = testWeapon.PlayShot();
                Require(
                    weaponCoexist,
                    $"WeaponAudio.PlayShot() on {testWeapon.name} returned false (starved or blocked by footsteps)");

                // 6. Final Rest Check & Pass Log
                foreach (var footstep in footsteps)
                {
                    if (!footstep.gameObject.activeInHierarchy || !footstep.enabled) continue;
                    footstep.enabled = false;
                    Require(
                        !footstep.source.isPlaying,
                        $"Disabling RescueFootstepAudio on {footstep.name} must stop its AudioSource");
                    footstep.enabled = true;
                }

                await WaitNextFrame();

                int activeAfter = 0;
                foreach (var footstep in footsteps)
                {
                    if (footstep != null && footstep.source != null && footstep.source.isPlaying)
                        activeAfter++;
                }
                Require(
                    activeAfter == 0,
                    $"Expected 0 playing footstep AudioSources at rest after tests, found {activeAfter}");

                Debug.Log(
                    $"FOOTSTEP AUDIO PASS: {footsteps.Length}/4 actors, " +
                    $"{sharedProfile.indoorClips.Length} indoor + {sharedProfile.outdoorClips.Length} outdoor mono clips, " +
                    $"idle/head/turn/crouch steps=0, outdoorSteps={outdoorSteps}, indoorSteps={indoorSteps}, " +
                    $"enemySteps={enemySteps}, weaponCoexist={weaponCoexist}, perceptionIsolated={perceptionIsolated}, " +
                    $"speakerMode={AudioSettings.speakerMode}");

                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorApplication.Exit(1);
            }
            finally
            {
                if (onShotLaunched != null)
                    WeaponProjectileFlight.ShotLaunched -= onShotLaunched;
                if (onShotSourceLaunched != null)
                    WeaponProjectileFlight.ShotSourceLaunched -= onShotSourceLaunched;

                if (savedPlayerPose && playerCc != null && headCamera != null)
                {
                    headCamera.localPosition = origHeadLocalPos;
                    headCamera.localRotation = origHeadLocalRot;
                    playerCc.transform.rotation = origCcRot;
                    SetPlayerPosition(playerCc, origCcPos);
                }

                if (replacedEnemyMarker && testedEnemy != null)
                    testedEnemy.marker = savedEnemyMarker;

                if (tempEnemyMarker != null)
                    Object.Destroy(tempEnemyMarker);
            }
        }

        static void ValidateProfile(RescueFootstepAudioProfile profile)
        {
            Require(profile.indoorClips != null && profile.indoorClips.Length == 4,
                $"Expected 4 indoorClips, found {(profile.indoorClips == null ? 0 : profile.indoorClips.Length)}");
            Require(profile.outdoorClips != null && profile.outdoorClips.Length == 4,
                $"Expected 4 outdoorClips, found {(profile.outdoorClips == null ? 0 : profile.outdoorClips.Length)}");
            Require(profile.strideMeters > 0f, $"strideMeters must be > 0, got {profile.strideMeters}");

            for (int i = 0; i < profile.indoorClips.Length; i++)
                ValidateClip(profile.indoorClips[i], $"indoorClips[{i}]");
            for (int i = 0; i < profile.outdoorClips.Length; i++)
                ValidateClip(profile.outdoorClips[i], $"outdoorClips[{i}]");
        }

        static void ValidateClip(AudioClip clip, string label)
        {
            Require(clip != null, $"RescueFootstepAudioProfile.{label} is null");
            Require(clip.channels == 1, $"{label} ({clip.name}) must be mono (channels == 1), got {clip.channels}");
            Require(
                clip.loadType == AudioClipLoadType.DecompressOnLoad,
                $"{label} ({clip.name}) must have loadType == DecompressOnLoad, got {clip.loadType}");
        }

        static void SetPlayerPosition(CharacterController cc, Vector3 position)
        {
            bool wasEnabled = cc.enabled;
            cc.enabled = false;
            cc.transform.position = position;
            cc.enabled = wasEnabled;
            Physics.SyncTransforms();
        }

        static Vector3 PickOutdoorWalkDirection(CharacterController cc, Vector3 start, Collider slabCollider)
        {
            Vector3[] candidates =
            {
                Vector3.right,
                Vector3.left,
                Vector3.back,
                Vector3.forward,
                new Vector3(1f, 0f, -1f).normalized,
                new Vector3(-1f, 0f, -1f).normalized,
                new Vector3(1f, 0f, 1f).normalized,
                new Vector3(-1f, 0f, 1f).normalized,
            };

            float[] probeDistances = { 0.5f, 1.1f, 1.68f };
            foreach (var dir in candidates)
            {
                bool allOutdoor = true;
                foreach (float dist in probeDistances)
                {
                    if (!HasOutdoorGround(start + dir * dist, cc, slabCollider))
                    {
                        allOutdoor = false;
                        break;
                    }
                }
                if (allOutdoor) return dir;
            }
            return Vector3.right;
        }

        static bool HasOutdoorGround(Vector3 position, CharacterController cc, Collider slabCollider)
        {
            Vector3 origin = position + Vector3.up * 0.8f;
            int hitCount = Physics.RaycastNonAlloc(
                origin,
                Vector3.down,
                GroundHits,
                2.5f,
                ~0,
                QueryTriggerInteraction.Ignore);

            float closestDist = float.MaxValue;
            Collider closestCol = null;
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = GroundHits[i].collider;
                if (col == null || col == cc || col.transform.IsChildOf(cc.transform))
                    continue;
                if (GroundHits[i].distance < closestDist)
                {
                    closestDist = GroundHits[i].distance;
                    closestCol = col;
                }
            }

            if (closestCol == null) return false;
            return closestCol != slabCollider && closestCol.name != "Building_Floor_Slab";
        }

        static Vector3 PickIndoorWalkDirection(Vector3 start, Bounds slabBounds, float totalDistance)
        {
            Vector3[] candidates = { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
            const float margin = 0.25f;
            foreach (var dir in candidates)
            {
                Vector3 end = start + dir * totalDistance;
                if (end.x >= slabBounds.min.x + margin && end.x <= slabBounds.max.x - margin &&
                    end.z >= slabBounds.min.z + margin && end.z <= slabBounds.max.z - margin)
                {
                    return dir;
                }
            }
            return Vector3.right;
        }

        static bool HasValidEnemyMoveMarker(EnemyScenarioActor enemy, NavMeshAgent agent)
        {
            if (enemy.marker == null || agent == null || !agent.isOnNavMesh) return false;
            Vector3 delta = enemy.marker.position - enemy.transform.position;
            delta.y = 0f;
            if (delta.magnitude < 1.8f) return false;
            var path = new NavMeshPath();
            return NavMesh.CalculatePath(enemy.transform.position, enemy.marker.position, agent.areaMask, path) &&
                   path.status == NavMeshPathStatus.PathComplete;
        }

        static Vector3 FindReachableNavMeshPoint(Vector3 origin, NavMeshAgent agent)
        {
            float[] radii = { 2.5f, 3.0f, 2.0f, 3.5f, 1.6f };
            var path = new NavMeshPath();
            foreach (float radius in radii)
            {
                for (int i = 0; i < 16; i++)
                {
                    Vector3 dir = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
                    Vector3 candidate = origin + dir * radius;
                    if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 0.5f, agent.areaMask))
                        continue;

                    Vector3 delta = hit.position - origin;
                    delta.y = 0f;
                    if (delta.magnitude < 1.5f) continue;

                    if (NavMesh.CalculatePath(origin, hit.position, agent.areaMask, path) &&
                        path.status == NavMeshPathStatus.PathComplete)
                    {
                        return hit.position;
                    }
                }
            }
            throw new InvalidOperationException("Could not find a reachable NavMesh point ~2.5 m from active enemy");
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
