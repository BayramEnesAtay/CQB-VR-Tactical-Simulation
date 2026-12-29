using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Jump;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using System;
using System.Linq;
using CQB.Rescue;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CQB.Editor
{
    public static class ValidateRescueMotion
    {
        const string Key = "CQB.RescueMotionTest";
        const string Path = "Assets/_Project/Scenes/RescueEquipment.unity";

        public static void RunRange() => Open("Assets/_Project/Scenes/TirShootingRange_Scene.unity");
        public static void RunRangeWeapons()
        {
            SessionState.SetBool("CQB.RangeWeapons", true);
            RunRange();
        }
        public static void Run() => Open(Path);

        static void Open(string path)
        {
            EditorSceneManager.OpenScene(path);
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Register()
        {
            EditorApplication.playModeStateChanged += change =>
            {
                if (change != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
                SessionState.EraseBool(Key);
                EditorApplication.delayCall += Check;
            };
        }

        static void Require(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
            Debug.Log("MOTION PASS " + message);
        }

        static async void Check()
        {
            try
            {
                await Awaitable.WaitForSecondsAsync(1);
                if (SessionState.GetBool("CQB.RangeWeapons", false))
                {
                    SessionState.EraseBool("CQB.RangeWeapons");
                    await TestRangeWeapons();
                    EditorApplication.Exit(0);
                    return;
                }
                await TestJump();
                if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path == Path)
                    await TestRescue();
                Debug.Log("MOTION PASS complete");
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        static async Awaitable TestRangeWeapons()
        {
            var body = Object.FindFirstObjectByType<VRAvatarController>();
            var origin = body.transform.parent;
            var start = origin.position;
            var forward = Vector3.ProjectOnPlane(body.headCamera.forward, Vector3.up).normalized;
            var environment = GameObject.Find("ShootingRange_Environment");
            int held = LayerMask.NameToLayer("HeldWeapon");
            var partitions = environment.GetComponentsInChildren<Collider>()
                .Where(c => c.name == "partition" || c.name == "partition-up" || c.name.StartsWith("Bolme_Col_"))
                .ToArray();
            Require(partitions.Length == 8 && partitions.All(c => c.enabled && !c.isTrigger &&
                c.excludeLayers.value == (1 << held)), "Only held weapons excluded from booth partitions");
            Require(environment.GetComponentsInChildren<Collider>().Except(partitions)
                .All(c => (c.excludeLayers.value & (1 << held)) == 0), "Other range colliders retain held weapon contact");
            var hand = new GameObject("Range test hand").AddComponent<XRDirectInteractor>();
            hand.handedness = InteractorHandedness.Right;
            hand.keepSelectedTargetValid = true;
            hand.transform.SetParent(origin, false);
            hand.transform.SetPositionAndRotation(start + Vector3.up * 1.25f + forward * .45f,
                Quaternion.LookRotation(forward));
            var guns = Object.FindObjectsByType<XRGrabInteractable>(FindObjectsSortMode.None)
                .Where(g => g.GetComponent<AutomaticFire>() || g.GetComponent<SilahScript>()).ToArray();
            Require(guns.Length == 5, "Five range weapons available");
            foreach (var gun in guns)
            {
                origin.position = start;
                foreach (var owner in gun.interactorsSelecting.ToArray())
                    gun.interactionManager.SelectExit(owner, gun);
                hand.StartManualInteraction((IXRSelectInteractable)gun);
                await Awaitable.WaitForSecondsAsync(.4f);
                Require(gun.isSelected && gun.colliders.All(c => c.gameObject.layer == held), gun.name + " held layer");
                var initial = gun.transform.rotation;
                float maximum = 0f;
                for (int i = 0; i <= 15; i++)
                {
                    origin.position = start + forward * (.1f * i);
                    await Awaitable.WaitForSecondsAsync(.09f);
                    maximum = Mathf.Max(maximum, Quaternion.Angle(initial, gun.transform.rotation));
                }
                Require(maximum < 2f && gun.isSelected, $"{gun.name} booth approach max rotation={maximum:F2}");
                hand.EndManualInteraction();
                Require(gun.colliders.All(c => c.gameObject.layer == 0), gun.name + " released layer");
                origin.position = start;
                await Awaitable.WaitForSecondsAsync(.2f);
            }
            Debug.Log("RANGE WEAPONS PASS");
        }

        static async Awaitable TestJump()
        {
            var rig = Object.FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>();
            var jump = Object.FindFirstObjectByType<JumpProvider>();
            var gravity = Object.FindFirstObjectByType<GravityProvider>();
            var button = new XRInputButtonReader("Jump test", inputSourceMode: XRInputButtonReader.InputSourceMode.ManualValue);
            jump.jumpInput = button;
            var controller = rig.GetComponent<CharacterController>();
            var hand = new GameObject("Test hand").AddComponent<XRDirectInteractor>();
            hand.handedness = InteractorHandedness.Right;
            hand.keepSelectedTargetValid = true;
            hand.transform.SetParent(rig.transform, false);
            hand.transform.localPosition = Vector3.up;
            // The rifle spans the grounding cast when the controller is held under the head.
            var weapons = Object.FindObjectsByType<AutomaticFire>(FindObjectsSortMode.None);
            var weapon = Array.Find(weapons, gun => gun.name.StartsWith("M4", StringComparison.OrdinalIgnoreCase));
            if (!weapon) weapon = Array.Find(weapons, gun => gun.GetComponent<XRGrabInteractable>().secondaryAttachTransform);
            Require(weapon, "Two-handed rifle available");
            Require(weapon.GetComponent<XRGrabInteractable>().farAttachMode == UnityEngine.XR.Interaction.Toolkit.Attachment.InteractableFarAttachMode.Near,
                "Distant gun uses controller grip");
            Require(weapon.GetComponent<Rigidbody>().collisionDetectionMode == CollisionDetectionMode.ContinuousSpeculative,
                "Continuous collision detection enabled");
            var setup = rig.GetComponent<QuestHeightSetup>();
            Require(setup, "Quest calibration available");
            Require(typeof(QuestHeightSetup).GetMethod("ToggleSeated") == null, "No manual mode switch");
            var grab = weapon.GetComponent<XRGrabInteractable>();
            var manager = grab.interactionManager;
            int original = grab.gameObject.layer;
            foreach (float speed in new[] { 0f, 2.5f, 4.125f })
            {
                float start = Time.time;
                float floor = rig.transform.position.y;
                float peak = 0;
                button.QueueManualState(true, 1);
                while (Time.time - start < 1.8f)
                {
                    await Awaitable.NextFrameAsync();
                    if (Time.time - start < 0.6f && speed > 0f)
                        controller.Move(Vector3.forward * (speed * Time.deltaTime));
                    peak = Mathf.Max(peak, rig.transform.position.y - floor);
                }
                button.QueueManualState(false, 0);
                Require(peak > 0.15f && Mathf.Abs(rig.transform.position.y - floor) < 0.12f && gravity.isGrounded,
                    $"Jump speed={speed} rise={peak} landing={rig.transform.position.y-floor}");
                await Awaitable.WaitForSecondsAsync(0.3f);
            }

            // A socket may still own the rifle before the first grab in the range.
            foreach (var owner in grab.interactorsSelecting.ToArray())
                manager.SelectExit(owner, grab);
            manager.SelectEnter((IXRSelectInteractor)hand, grab);
            await Awaitable.WaitForSecondsAsync(0.5f);
            var collider = grab.GetComponent<Collider>();
            Vector3 head = rig.Camera.transform.position;
            hand.transform.position += Vector3.ProjectOnPlane(head - collider.bounds.center, Vector3.up);
            await Awaitable.WaitForSecondsAsync(0.35f);
            var hits = Physics.SphereCastAll(rig.Camera.transform.position, gravity.sphereCastRadius, Vector3.down,
                rig.CameraInOriginSpaceHeight + gravity.sphereCastDistanceBuffer, ~0, QueryTriggerInteraction.Ignore);
            Require(Array.Exists(hits, hit => hit.collider == collider),
                $"Raw probe covers {weapon.name} selected={grab.isSelected} head={rig.Camera.transform.position} bounds={collider.bounds}");
            Require(grab.isSelected && grab.gameObject.layer == LayerMask.NameToLayer("HeldWeapon"),
                $"Held {weapon.name} excluded from ground probes");
            var menu = Object.FindFirstObjectByType<TrainingMenu>();
            foreach (bool pause in new[] {false, true})
            {
                float floor = rig.transform.position.y;
                button.QueueManualState(true, 1);
                await Awaitable.WaitForSecondsAsync(0.22f);
                Require(rig.transform.position.y > floor + 0.15f && !gravity.isGrounded, "Airborne with gun");
                if (pause)
                {
                    menu.ToggleMenu();
                    await Awaitable.NextFrameAsync();
                    float pausedAt = rig.transform.position.y;
                    menu.ToggleMenu();
                    double end = EditorApplication.timeSinceStartup + 8;
                    while (TrainingMenu.Paused && EditorApplication.timeSinceStartup < end)
                        await Awaitable.NextFrameAsync();
                    Require(!TrainingMenu.Paused && Mathf.Abs(rig.transform.position.y-pausedAt) < 0.12f, "Countdown");
                }
                await Awaitable.WaitForSecondsAsync(1.5f);
                Require(grab.isSelected && gravity.isGrounded && Mathf.Abs(rig.transform.position.y-floor) < 0.12f,
                    $"Landed with held weapon, countdown={pause}, delta={rig.transform.position.y-floor}");
                button.QueueManualState(false, 0);
                await Awaitable.WaitForSecondsAsync(0.3f);
            }
            manager.SelectExit((IXRSelectInteractor)hand, grab);
            Require(grab.gameObject.layer == original, "Release restores layer");
            Object.Destroy(hand.gameObject);
            await Awaitable.WaitForSecondsAsync(0.5f);
        }

        static async Awaitable TestRescue()
        {
            var mission = Object.FindFirstObjectByType<MissionController>();
            var zone = mission.zone;
            var nav = zone.hostage.GetComponent<HostageNavigation>();
            var agent = nav.agent;
            var rig = Object.FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>();
            var cc = rig.GetComponent<CharacterController>();
            float floor = rig.transform.position.y;
            Vector3 goal = zone.transform.position;
            goal.y = floor;
            cc.enabled = false;
            rig.transform.position = goal;
            cc.enabled = true;
            Physics.SyncTransforms();
            Require(mission.Begin(), "Begin");
            Require(agent.Warp(goal + Vector3.back * 2.4f - Vector3.up * floor), "Approach on NavMesh");
            await Awaitable.WaitForSecondsAsync(0.6f);
            Require(rig.Camera.transform.Find("Evacuation hint"), "Evacuation hint");
            Require(mission.State == MissionState.Running && zone.hostage.State == HostageState.Waiting, "Waiting hostage cannot evacuate");
            var health = zone.hostage.GetComponent<Health>();
            var shot = new ShotEvent(1, mission.gameObject.scene, null, goal);
            Require(health.ApplyDamage(new DamageInfo(shot, health.transform, health.transform.position, InjuryZone.Abdomen)), "Critical injury");
            zone.hostage.ToggleFollow();
            await Awaitable.WaitForSecondsAsync(4f);
            Require(mission.State == MissionState.Success && zone.hostage.State == HostageState.Rescued &&
                health.IsAlive && mission.Report.Score == 700, $"Evacuation outcome={mission.State} score={mission.Report.Score} pos={agent.transform.position}");
        }
    }
}
