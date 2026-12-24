using System;
using System.Collections.Generic;
using System.Linq;
using CQB.Rescue;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace CQB.Editor
{
    public static class ValidateScenarioLayout
    {
        const string Pending = "CQB.Layout.Test";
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

        static void Require(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException(label);
            Debug.Log("SCENARIO PASS " + label);
        }

        static async Awaitable<ScenarioLayout> Reload(ScenarioLayout layout, bool different)
        {
            var mission = layout.GetComponent<MissionController>();
            Require(mission.Begin(), "Start fresh mission");
            var hostage = mission.zone.hostage;
            hostage.ToggleFollow();
            Require(hostage.GetComponent<NavMeshAgent>().Warp(mission.zone.GetComponent<Collider>().bounds.center), "Enter evacuation area");
            double end = EditorApplication.timeSinceStartup + 20;
            while (mission.State == MissionState.Running)
            {
                if (EditorApplication.timeSinceStartup > end) throw new TimeoutException("Evacuation");
                await Awaitable.NextFrameAsync();
            }
            Require(mission.State == MissionState.Success && mission.Report.Layout.SamePoints(layout.Current), "Live evacuation and report metadata");
            var panel = mission.GetComponent<MissionReportPanel>();
            (different ? panel.NewScenarioButton : panel.RestartButton).onClick.Invoke();
            while (mission || !Object.FindFirstObjectByType<ScenarioLayout>() || !Object.FindFirstObjectByType<ScenarioLayout>().Ready)
            {
                if (EditorApplication.timeSinceStartup > end) throw new TimeoutException("Scenario reload");
                await Awaitable.NextFrameAsync();
            }
            return Object.FindFirstObjectByType<ScenarioLayout>();
        }

        static async void Check()
        {
            try
            {
                await Awaitable.WaitForSecondsAsync(0.5f);
                var layout = Object.FindFirstObjectByType<ScenarioLayout>();
                Require(layout && layout.Ready && layout.Current.Seed == 0 && !layout.optional.gameObject.activeSelf, "Default placement");
                var unique = new HashSet<string>();
                var originalRandom = UnityEngine.Random.state;
                var path = new NavMeshPath();
                var doors = Object.FindObjectsByType<RescueDoor>(FindObjectsSortMode.None);
                void CheckPoint(Transform t)
                {
                    if (!NavMesh.SamplePosition(t.position, out _, 0.2f, NavMesh.AllAreas) ||
                        doors.Any(d => Vector3.ProjectOnPlane(t.position - d.transform.position, Vector3.up).magnitude < 1.45f))
                        throw new Exception("Invalid marker " + t.name);
                }
                void CheckRoute(string id)
                {
                    var route = layout.routes.Single(r => r.start.name == id);
                    CheckPoint(route.start);
                    CheckPoint(route.patrol);
                    if (!NavMesh.CalculatePath(route.start.position, route.patrol.position, NavMesh.AllAreas, path) ||
                        path.status != NavMeshPathStatus.PathComplete) throw new Exception("Invalid patrol " + id);
                }
                int pairs = 0;
                for (int seed = 1; seed <= 100; seed++)
                {
                    var pick = layout.Preview(seed);
                    if (pick.Seed != seed || !pick.SamePoints(layout.Preview(seed))) throw new Exception("Invalid selection " + seed);
                    CheckPoint(layout.hostageStarts.Single(t => t.name == pick.Hostage));
                    CheckRoute(pick.Primary);
                    if (pick.Optional != null)
                    {
                        CheckRoute(pick.Optional);
                        pairs++;
                    }
                    unique.Add($"{pick.Hostage}/{pick.Primary}/{pick.Optional}");
                }
                Require(originalRandom.Equals(UnityEngine.Random.state), "Unity random stream preserved");
                Require(pairs > 0 && pairs < 100, $"100 seeds, {unique.Count} unique, {pairs} with optional NPC");
                layout = await Reload(layout, true);
                var saved = layout.Current;
                Require(saved.Seed != 0 && saved.SamePoints(layout.Preview(saved.Seed)), "New scenario loaded");
                var zone = layout.GetComponent<MissionController>().zone;
                Require(Vector3.Distance(zone.hostage.transform.position, layout.hostageStarts.Single(t => t.name == saved.Hostage).position) < 0.35f, "Selected hostage point");
                Require(layout.optional.gameObject.activeSelf == (saved.Optional != null) &&
                    layout.primary.marker == layout.routes.Single(r => r.start.name == saved.Primary).patrol, "Correct NPC and patrol bindings");
                layout = await Reload(layout, false);
                Require(saved.Seed == layout.Current.Seed && saved.SamePoints(layout.Current) &&
                    layout.GetComponent<MissionController>().Report.Entries.Count == 0, "Exact replay with empty report");
                var firstPoint = layout.hostageStarts[0];
                var originalPosition = firstPoint.position;
                firstPoint.position = Vector3.up * 1000f;
                layout.Rebuild();
                Require(Enumerable.Range(1, 100).All(i => layout.Preview(i).Hostage != firstPoint.name), "Off-mesh start excluded");
                firstPoint.position = originalPosition;
                foreach (var t in layout.hostageStarts) t.gameObject.SetActive(false);
                layout.Rebuild();
                Require(layout.Preview(42).Seed == 0, "Disabled starts trigger fallback");
                Debug.Log("SCENARIO COMPLETE");
                EditorApplication.Exit(0);
            }
            catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
        }
    }
}
