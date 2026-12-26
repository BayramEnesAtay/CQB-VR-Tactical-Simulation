using System;
using CQB.Rescue;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using Object = UnityEngine.Object;

namespace CQB.Editor
{
    public static class ValidateMission
    {
        const string Key = "CQB.MissionTest";
        const string Path = "Assets/_Project/Scenes/RescueEquipment.unity";

        public static void Run()
        {
            EditorSceneManager.OpenScene(Path);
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

        static void Require(bool success, string message)
        {
            if (!success) throw new InvalidOperationException(message);
            Debug.Log("MISSION PASS " + message);
        }

        static async Awaitable RestartMission(MissionController mission, MissionReportPanel panel)
        {
            panel.RestartButton.onClick.Invoke();
            panel.RestartButton.onClick.Invoke();
            Require(panel.Restarting && !panel.RestartButton.interactable, "Double restart guarded");
            double deadline = EditorApplication.timeSinceStartup + 30;
            while (mission || !Object.FindFirstObjectByType<MissionController>())
            {
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Restart failed");
                await Awaitable.NextFrameAsync();
            }
            await Awaitable.NextFrameAsync();
        }

        static async Awaitable CheckFriendlyFire(int playerCount)
        {
            var mission = Object.FindFirstObjectByType<MissionController>();
            var panel = mission.GetComponent<MissionReportPanel>();
            var shooter = mission.player.transform;
            var target = new GameObject("Team target").AddComponent<CQB.Rescue.Coop.RemotePlayerProxy>();
            target.transform.position = new Vector3(1000f, 100f, 1000f);
            mission.RegisterTeamPlayer(target.Health);
            for (int slot = 2; slot < playerCount; slot++)
            {
                var teammate = new GameObject($"Shooter {slot}").AddComponent<CQB.Rescue.Coop.RemotePlayerProxy>();
                teammate.transform.position = target.transform.position + Vector3.back * slot;
                mission.RegisterTeamPlayer(teammate.Health);
                shooter = teammate.transform;
            }

            Require(mission.Begin(), $"Start {playerCount}-player mission");
            Physics.SyncTransforms();
            var origin = target.BodyCollider.bounds.center + Vector3.back;
            Require(WeaponProjectileFlight.LaunchAuthoritative(mission.gameObject.scene, shooter, origin,
                Vector3.forward, 2f, 60f), "Authoritative teammate shot");
            await Awaitable.WaitForSecondsAsync(0.15f);
            Require(target.Health.InjuryCount == 1 && mission.Report.FriendlyFireHits == 1,
                $"One teammate injury and one penalty for {playerCount} players");
            mission.zone.hostage.ToggleFollow();
            mission.zone.SendMessage("OnTriggerEnter", mission.zone.hostage.GetComponent<Collider>());
            await Awaitable.NextFrameAsync();
            await Awaitable.NextFrameAsync();
            Require(mission.Report.ActivePlayerCount == playerCount && mission.Report.Score == 800,
                $"Friendly fire score for {playerCount} players");
            await RestartMission(mission, panel);
        }

        static async void Check()
        {
            try
            {
                for (int players = 2; players <= 4; players++)
                    await CheckFriendlyFire(players);

                foreach (var expected in new[] { MissionState.Success, MissionState.HostageLost, MissionState.PlayerLost })
                {
                    var mission = Object.FindFirstObjectByType<MissionController>();
                    var panel = mission.GetComponent<MissionReportPanel>();
                    Require(panel && !panel.Visible && mission.Report.Entries.Count == 0, "Clean mission before report");
                    panel.Restart();
                    Require(!panel.Restarting, "Restart blocked before finish");
                    int results = 0;
                    mission.Finished += _ => results++;
                    var pistol = Object.FindFirstObjectByType<SilahScript>();
                    var muzzle = new GameObject("Mission test emitter").transform;
                    muzzle.position = new Vector3(1000, 100, 1000);
                    void Fire() => Require(WeaponProjectileFlight.Launch(pistol, muzzle, 8f, 60f, null), "Scene firearm launch");
                    Fire();
                    Require(mission.Report.Entries.Count == 0, "Pre-start shot excluded");
                    Require(mission.State == MissionState.Ready && mission.Elapsed == 0 && mission.Begin() && !mission.Begin(), "Single start");
                    if (expected == MissionState.Success)
                    {
                        await Awaitable.WaitForSecondsAsync(0.25f);
                        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        cube.transform.position = muzzle.position + Vector3.forward * 3f;
                        cube.AddComponent<Health>();
                        Physics.SyncTransforms();
                        Fire();
                        muzzle.rotation = Quaternion.LookRotation(Vector3.right);
                        Fire();
                        await Awaitable.WaitForSecondsAsync(0.3f);
                        Require(mission.Report.Shots == 2 && mission.Report.Hits == 1 && mission.Report.Accuracy == 0.5f, "Live shot and miss attribution");
                    }
                    var player = mission.player;
                    var body = player.GetComponent<CharacterController>();
                    var move = player.GetComponentInChildren<ContinuousMoveProvider>();
                    float speed = move.moveSpeed;
                    var hostage = mission.zone.hostage;
                    var health = hostage.GetComponent<Health>();
                    void Hit(Health receiver, Vector3 point, InjuryZone zone = InjuryZone.Automatic)
                    {
                        var shot = new ShotEvent(1, receiver.gameObject.scene, null, point);
                        Require(receiver.ApplyDamage(new DamageInfo(shot, receiver.transform, point, zone)), "Impact accepted");
                    }
                    Hit(player, body.bounds.center + player.transform.right * body.radius * 0.9f);
                    Require(player.ArmControl(false) < 1 && player.ArmControl(true) == 1, "Independent right arm impairment");
                    Hit(player, body.bounds.center - Vector3.up * body.height * 0.25f);
                    Require(move.moveSpeed < speed && player.State == VitalState.Stable, "Leg affects locomotion without terminal injury");
                    Hit(health, hostage.transform.position, InjuryZone.Abdomen);
                    Require(health.State == VitalState.Critical && health.IsAlive, "Critical hostage still alive");
                    hostage.ToggleFollow();
                    if (expected == MissionState.HostageLost)
                        Hit(health, hostage.transform.position, InjuryZone.Chest);
                    else
                    {
                        mission.zone.SendMessage("OnTriggerEnter", hostage.GetComponent<Collider>());
                        Require(hostage.State == HostageState.Rescued, "Live evacuation");
                        if (expected == MissionState.PlayerLost) Hit(player, player.transform.position, InjuryZone.Head);
                    }
                    await Awaitable.NextFrameAsync();
                    await Awaitable.NextFrameAsync();
                    Require(mission.State == expected && results == 1, expected.ToString());
                    var report = mission.Report;
                    Require(report.Result == expected && report.Score == (expected == MissionState.Success ? mission.scoring.evacuation : 0), "Outcome score");
                    Require(report.PlayerInjuries == (expected == MissionState.PlayerLost ? 3 : 2) && report.HostageInjuries == (expected == MissionState.HostageLost ? 2 : 1), "Participant injury totals");
                    int count = report.Entries.Count;
                    Require(report.Entries[0].Kind == MissionEventKind.Started && report.Entries[count - 1].Kind == MissionEventKind.Finished && report.Duration == mission.Elapsed, "Event boundaries");
                    if (expected == MissionState.Success) Fire();
                    else Require(report.Accuracy == 0f, "Zero-shot accuracy");
                    float stopped = mission.Elapsed;
                    await Awaitable.NextFrameAsync();
                    Require(stopped == mission.Elapsed && results == 1 && report.Entries.Count == count, "Frozen result and timer");
                    Require(panel.Visible && panel.RestartButton.interactable && panel.GetComponentInChildren<Canvas>().renderMode == RenderMode.WorldSpace, "World-space report and restart available");
                    Require(panel.GetComponentInChildren<UnityEngine.UI.Text>().transform.parent.GetComponentsInChildren<UnityEngine.UI.Text>().Length >= 7, "Report text rows");
                    await RestartMission(mission, panel);
                }
                var fixture = new GameObject("Critical expiry").AddComponent<Health>();
                var settings = new SerializedObject(fixture);
                settings.FindProperty("criticalSeconds").floatValue = 0.15f;
                settings.ApplyModifiedPropertiesWithoutUndo();
                var impact = new ShotEvent(2, fixture.gameObject.scene, null, Vector3.zero);
                fixture.ApplyDamage(new DamageInfo(impact, fixture.transform, Vector3.zero, InjuryZone.Chest));
                await Awaitable.WaitForSecondsAsync(0.3f);
                Require(!fixture.IsAlive, "Critical state expires");
                Debug.Log("MISSION PASS complete");
                EditorApplication.Exit(0);
            }
            catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
        }
    }
}


