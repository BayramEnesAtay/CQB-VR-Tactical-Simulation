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

        static async Awaitable VerifyPatrol(ScenarioLayout layout, bool dual)
        {
            int seed = Enumerable.Range(1, 100).First(i => (layout.Preview(i).Optional != null) == dual);
            var expected = layout.Preview(seed);
            string scenePath = layout.gameObject.scene.path;
            ScenarioLayout.RequestReload(scenePath, seed);
            var operation = EditorSceneManager.LoadSceneAsyncInPlayMode(scenePath,
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
            while (!operation.isDone) await Awaitable.NextFrameAsync();
            await Awaitable.NextFrameAsync();
            layout = Object.FindFirstObjectByType<ScenarioLayout>();
            Require(layout.Ready && layout.Current.SamePoints(expected) && layout.optional.gameObject.activeSelf == dual, $"Scene binding seed={seed} dual={dual}");
            var mission = layout.GetComponent<MissionController>();
            var hostage = mission.zone.hostage;
            Require(hostage == Object.FindFirstObjectByType<HostageDecision>() &&
                Vector3.Distance(hostage.transform.position, layout.hostageStarts.Single(t => t.name == expected.Hostage).position) < 0.35f,
                "Zone tracks selected hostage");
            var actors = dual ? new[] { layout.primary, layout.optional } : new[] { layout.primary };
            var homes = new Vector3[actors.Length];
            for (int i = 0; i < actors.Length; i++)
            {
                var actor = actors[i];
                actor.GetComponent<EnemyPerception>().SetTargetProvider(null);
                var route = layout.routes.Single(r => r.start.name == (i == 0 ? expected.Primary : expected.Optional));
                homes[i] = route.start.position;
                Require(actor.marker == route.patrol && actor.GetComponent<NavMeshAgent>().isOnNavMesh &&
                    Vector3.Distance(actor.transform.position, homes[i]) < 0.35f, "Agent begins on selected route " + route.start.name);
            }
            foreach (bool returning in new[] { false, true })
            {
                foreach (var actor in actors) actor.State.SchedulePatrol(Time.time);
                double deadline = EditorApplication.timeSinceStartup + 16;
                for (int i = 0; i < actors.Length; i++)
                {
                    var actor = actors[i];
                    var destination = returning ? homes[i] : actor.marker.position;
                    while (Vector3.Distance(actor.transform.position, destination) > 0.35f || actor.CurrentAction == EnemyAction.Patrol)
                    {
                        if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException($"Seed {seed} actor {i} returning={returning} at {actor.transform.position} expected {destination}");
                        await Awaitable.NextFrameAsync();
                    }
                    actor.State.SchedulePatrol(Time.time + 60f);
                }
                Require(true, $"Patrol leg completed actors={actors.Length} return={returning}");
            }
            var fresh = await Reload(layout, false);
            Require(fresh.Current.SamePoints(expected) && fresh.Current.Seed == seed, "Patrol configuration survives replay");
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
                await VerifyPatrol(layout, false);
                await VerifyPatrol(Object.FindFirstObjectByType<ScenarioLayout>(), true);
                layout = Object.FindFirstObjectByType<ScenarioLayout>();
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
