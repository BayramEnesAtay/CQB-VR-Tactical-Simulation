using System;
using System.Linq;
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
    public static class ValidateOptionalNpc
    {
        const string ScenePath = "Assets/_Project/Scenes/RescueEquipment.unity";
        const string Pending = "CQB.ValidateOptionalNpc";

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
            try
            {
                await Task.Delay(800);
                await Verify(false);
                await EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
                await Task.Delay(800);
                await Verify(true);
                await EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
                await Task.Delay(800);
                Require(Object.FindObjectsByType<EnemyScenarioActor>(FindObjectsSortMode.None).Length == 1, "Default restored on reload");
                var fresh = Object.FindFirstObjectByType<MissionController>();
                Require(fresh && fresh.State == MissionState.Ready && fresh.Report.Entries.Count == 0 &&
                    fresh.Report.Score == 0 && !fresh.GetComponent<MissionReportPanel>().Visible, "Clean report after two NPCs");
                Debug.Log("OPTIONAL NPC PASS: both configurations and default reload");
                EditorApplication.Exit(0);
            }
            catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
        }

        static async Task Verify(bool enableSecond)
        {
            var all = Object.FindObjectsByType<EnemyScenarioActor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Require(all.Length == 2, "Two scene instances");
            var optional = all.Single(a => !a.gameObject.activeSelf);
            var main = all.Single(a => a.gameObject.activeSelf);
            Require(main.marker && optional.marker && main.marker != optional.marker, "Separate marker bindings");
            optional.gameObject.SetActive(enableSecond);
            await Task.Delay(200);
            var active = Object.FindObjectsByType<EnemyScenarioActor>(FindObjectsSortMode.None);
            Require(active.Length == (enableSecond ? 2 : 1), "Active NPC count");
            foreach (var actor in active)
            {
                actor.SetAutonomousEnabled(false);
                Require(actor.GetComponent<NavMeshAgent>().isOnNavMesh, "NPC on NavMesh");
                actor.RequestMove();
            }
            var end = EditorApplication.timeSinceStartup + 20;
            while (active.Any(a => Vector3.Distance(a.transform.position, a.marker.position) > 0.25f))
            {
                Require(EditorApplication.timeSinceStartup < end, "Marker arrival timed out");
                await Task.Delay(30);
            }
            var zone = Object.FindFirstObjectByType<RescueZone>();
            var mission = Object.FindFirstObjectByType<MissionController>();
            Require(mission && mission.zone == zone && mission.Begin(), "Start mission in selected configuration");
            int results = 0;
            mission.Finished += _ => results++;
            Require(zone.hostage.State == HostageState.Waiting, "Hostage waiting");
            zone.hostage.ToggleFollow();
            int events = 0;
            zone.HostageRescued += () => events++;
            Require(zone.hostage.GetComponentInChildren<NavMeshAgent>().Warp(zone.GetComponent<BoxCollider>().bounds.center), "Hostage warp");
            await Task.Delay(800);
            Require(zone.hostage.State == HostageState.Rescued && events == 1, "Single rescue event");
            var report = mission.Report;
            Require(results == 1 && mission.State == MissionState.Success && report.Result == mission.State &&
                mission.GetComponent<MissionReportPanel>().Visible, "Single live evacuation report");
            Require(report.Shots == 0 && report.Hits == 0 && report.Accuracy == 0f &&
                report.PlayerInjuries == 0 && report.HostageInjuries == 0 &&
                report.Score == mission.scoring.evacuation + mission.scoring.unharmedPlayer + mission.scoring.unharmedHostage,
                "Uninjured evacuation earns both bonuses without firing");
            Debug.Log($"5E EVACUATION PASS active={active.Length} score={report.Score} results={results}");
            if (enableSecond)
            {
                optional.gameObject.SetActive(false);
                Require(Object.FindObjectsByType<EnemyScenarioActor>(FindObjectsSortMode.None).Length == 1, "Disable optional NPC");
            }
            Debug.Log($"OPTIONAL NPC PASS: {active.Length} active, own markers reached, one rescue event");
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
