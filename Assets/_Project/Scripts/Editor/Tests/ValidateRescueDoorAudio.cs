using System;
using System.Threading.Tasks;
using CQB.Rescue;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using Object = UnityEngine.Object;

namespace CQB.Editor
{
    public static class ValidateRescueDoorAudio
    {
        const string Pending = "CQB.ValidateRescueDoorAudio";
        static readonly Collider[] OverlapHits = new Collider[32];

        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/RescueEquipment.unity");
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

                // 1. Validate all 11 doors in RescueEquipment.unity
                var doors = Object.FindObjectsByType<RescueDoor>(FindObjectsSortMode.InstanceID);
                Require(doors.Length == 11, $"Expected 11 RescueDoor instances, found {doors.Length}");

                RescueDoorAudioProfile sharedProfile = null;
                AudioClip sharedLatch = null;
                AudioClip sharedHinge = null;
                AudioClip sharedClose = null;
                int activeDoorSourcesAtRest = 0;
                int minDoorPriority = int.MaxValue;

                foreach (var door in doors)
                {
                    Require(door.leaf != null, $"{door.name} missing leaf BoxCollider");
                    Require(door.handle != null, $"{door.name} missing handle XRSimpleInteractable");

                    var doorAudio = door.GetComponent<RescueDoorAudio>();
                    Require(doorAudio != null, $"{door.name} missing RescueDoorAudio component");
                    Require(doorAudio.door == door, $"{door.name} RescueDoorAudio.door mismatch");
                    Require(
                        doorAudio.source != null && doorAudio.source.transform == door.leaf.transform,
                        $"{door.name} RescueDoorAudio.source must be on door.leaf.transform");
                    Require(doorAudio.profile != null, $"{door.name} RescueDoorAudio.profile is null");

                    if (sharedProfile == null)
                    {
                        sharedProfile = doorAudio.profile;
                        sharedLatch = sharedProfile.latchClip;
                        sharedHinge = sharedProfile.hingeClip;
                        sharedClose = sharedProfile.closeClip;

                        ValidateClip(sharedLatch, "latchClip");
                        ValidateClip(sharedHinge, "hingeClip");
                        ValidateClip(sharedClose, "closeClip");
                    }
                    else
                    {
                        Require(
                            ReferenceEquals(doorAudio.profile, sharedProfile),
                            $"{door.name} does not share the same RescueDoorAudioProfile asset reference");
                        Require(
                            ReferenceEquals(doorAudio.profile.latchClip, sharedLatch),
                            $"{door.name} does not share the same latchClip reference");
                        Require(
                            ReferenceEquals(doorAudio.profile.hingeClip, sharedHinge),
                            $"{door.name} does not share the same hingeClip reference");
                        Require(
                            ReferenceEquals(doorAudio.profile.closeClip, sharedClose),
                            $"{door.name} does not share the same closeClip reference");
                    }

                    var src = doorAudio.source;
                    Require(
                        Mathf.Approximately(src.spatialBlend, 1f),
                        $"{door.name} AudioSource.spatialBlend must be 1.0, got {src.spatialBlend}");
                    Require(!src.playOnAwake, $"{door.name} AudioSource.playOnAwake must be false");
                    Require(!src.loop, $"{door.name} AudioSource.loop must be false");
                    Require(
                        Mathf.Approximately(src.dopplerLevel, 0f),
                        $"{door.name} AudioSource.dopplerLevel must be 0.0, got {src.dopplerLevel}");
                    Require(
                        src.priority >= 150,
                        $"{door.name} AudioSource.priority must be >= 150, got {src.priority}");

                    if (src.isPlaying) activeDoorSourcesAtRest++;
                    if (src.priority < minDoorPriority) minDoorPriority = src.priority;
                }

                Require(
                    activeDoorSourcesAtRest == 0,
                    $"Expected 0 playing door AudioSources at rest, found {activeDoorSourcesAtRest}");

                // 2. Weapon audio coexistence check
                var weapons = Object.FindObjectsByType<WeaponAudio>(FindObjectsSortMode.None);
                Require(weapons.Length > 0, "Expected at least 1 WeaponAudio in RescueEquipment.unity");
                int checkedWeaponSources = 0;
                foreach (var weapon in weapons)
                {
                    var weaponSource = weapon.source != null ? weapon.source : weapon.GetComponent<AudioSource>();
                    if (weaponSource == null) continue;
                    checkedWeaponSources++;
                    Require(
                        minDoorPriority > weaponSource.priority,
                        $"Door AudioSource priority ({minDoorPriority}) must be > WeaponAudio priority ({weaponSource.priority}) on {weapon.name}");
                }

                // 3. Open + repeated XR selection spam test
                RescueDoor testDoor = SelectClearClosedDoor(doors);
                Require(testDoor != null, "No closed RescueDoor available for audio runtime test");
                var testAudio = testDoor.GetComponent<RescueDoorAudio>();
                Quaternion closedLocalRot = testDoor.transform.localRotation;

                int start0 = testAudio.StartPlayCount;
                int close0 = testAudio.ClosePlayCount;
                int blocked0 = testAudio.BlockedCount;

                testDoor.handle.selectEntered.Invoke(new SelectEnterEventArgs());
                await Until(
                    () => testDoor.IsSwinging && testAudio.StartPlayCount == start0 + 1,
                    $"{testDoor.name} open start",
                    2.0);

                bool isPlayingOnStart = testAudio.source.isPlaying;
                Debug.Log(
                    $"DOOR AUDIO START: door={testDoor.name}, isPlaying={isPlayingOnStart}, " +
                    $"speakerMode={AudioSettings.speakerMode}");

                // Spam 3 more XR selections immediately mid-swing
                for (int i = 0; i < 3; i++)
                    testDoor.handle.selectEntered.Invoke(new SelectEnterEventArgs());

                await Until(() => !testDoor.IsSwinging && testDoor.IsOpen, $"{testDoor.name} open complete", 5.0);

                Require(
                    testAudio.StartPlayCount == start0 + 1,
                    $"Repeated XR selection spam restarted audio: expected StartPlayCount={start0 + 1}, got {testAudio.StartPlayCount}");
                Require(
                    testAudio.ClosePlayCount == close0,
                    $"Opening door must never play close sound: expected ClosePlayCount={close0}, got {testAudio.ClosePlayCount}");

                // 4. Blocked closing reversal test
                blocker = new GameObject("DoorAudioTestBlocker");
                var cc = blocker.AddComponent<CharacterController>();
                cc.radius = 0.25f;
                cc.height = 1.6f;
                cc.center = new Vector3(0f, 0.8f, 0f);

                PositionBlockerAlongClosingArc(testDoor, closedLocalRot, blocker, cc);

                testDoor.handle.selectEntered.Invoke(new SelectEnterEventArgs());
                await WaitNextFrame();
                await Until(() => !testDoor.IsSwinging, $"{testDoor.name} blocked reversal complete", 5.0);

                Require(
                    testAudio.BlockedCount == blocked0 + 1,
                    $"Expected BlockedCount={blocked0 + 1}, got {testAudio.BlockedCount}");
                Require(
                    testDoor.IsOpen,
                    "Blocked closing reversal must return door to open state (IsOpen == true)");
                Require(
                    testAudio.StartPlayCount == start0 + 2,
                    $"Expected StartPlayCount={start0 + 2} after blocked close attempt, got {testAudio.StartPlayCount}");
                Require(
                    testAudio.ClosePlayCount == close0,
                    $"Blocked reversal must NEVER play close sound: expected ClosePlayCount={close0}, got {testAudio.ClosePlayCount}");

                blocker.SetActive(false);
                Object.Destroy(blocker);
                blocker = null;
                Physics.SyncTransforms();
                await WaitNextFrame();

                // 5. Full close completion test
                testDoor.handle.selectEntered.Invoke(new SelectEnterEventArgs());
                await Until(() => !testDoor.IsSwinging && !testDoor.IsOpen, $"{testDoor.name} full close complete", 5.0);

                Require(
                    testAudio.StartPlayCount == start0 + 3,
                    $"Expected StartPlayCount={start0 + 3} after full close, got {testAudio.StartPlayCount}");
                Require(
                    testAudio.ClosePlayCount == close0 + 1,
                    $"Expected ClosePlayCount={close0 + 1} after full close, got {testAudio.ClosePlayCount}");

                // 6. OnDisable stop & steady-state GC / voice check
                testAudio.enabled = false;
                Require(!testAudio.source.isPlaying, "Disabling RescueDoorAudio must stop its AudioSource");
                testAudio.enabled = true;

                int activeAfter = 0;
                foreach (var door in doors)
                {
                    var audio = door.GetComponent<RescueDoorAudio>();
                    if (audio != null && audio.source != null && audio.source.isPlaying)
                        activeAfter++;
                }
                Require(
                    activeAfter == 0,
                    $"Expected 0 playing door AudioSources at rest after tests, found {activeAfter}");

                await Task.Delay(100);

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
                    ? $"gcAvgBytes={gcSum / (double)gcSamples:F1}, gcPeakBytes={gcPeak} (includes Editor overhead)"
                    : "gcRecorder=unavailable";

                Debug.Log($"DOOR AUDIO GC ({gcSamples} frames): {gcSummary}");
                Debug.Log(
                    $"DOOR AUDIO PASS: {doors.Length}/11 doors, shared clips, mono=true, 3D=1.0, spam=blocked, " +
                    $"obstacle-reversal closeCount=0, full-close closeCount=1, activeDoorSourcesAtRest={activeAfter}, " +
                    $"speakerMode={AudioSettings.speakerMode}, weaponsChecked={checkedWeaponSources}, {gcSummary}");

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

        static void ValidateClip(AudioClip clip, string label)
        {
            Require(clip != null, $"RescueDoorAudioProfile.{label} is null");
            Require(clip.channels == 1, $"{label} ({clip.name}) must be mono (channels == 1), got {clip.channels}");
            Require(
                clip.loadType == AudioClipLoadType.DecompressOnLoad,
                $"{label} ({clip.name}) must have loadType == DecompressOnLoad, got {clip.loadType}");
        }

        static RescueDoor SelectClearClosedDoor(RescueDoor[] doors)
        {
            RescueDoor fallback = null;
            foreach (var door in doors)
            {
                if (door.IsOpen || Mathf.Approximately(door.openAngle, 0f)) continue;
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
            Debug.LogWarning($"DoorAudioTestBlocker fell back to leaf center at mid-arc for {door.name}");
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
