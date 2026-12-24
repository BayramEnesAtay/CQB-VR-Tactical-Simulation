using System;
using System.Collections.Generic;
using System.Linq;
using CQB.Rescue;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace CQB.Editor
{
    public static class RescueLayoutSetup
    {
        const string Path = "Assets/_Project/Scenes/RescueEquipment.unity";

        public static void Build()
        {
            var scene = EditorSceneManager.OpenScene(Path);
            var mission = Object.FindFirstObjectByType<MissionController>();
            if (mission.GetComponent<ScenarioLayout>()) throw new InvalidOperationException("Layout already configured");
            var actors = Object.FindObjectsByType<EnemyScenarioActor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var layout = mission.gameObject.AddComponent<ScenarioLayout>();
            layout.primary = actors.Single(a => a.gameObject.activeSelf);
            layout.optional = actors.Single(a => !a.gameObject.activeSelf);
            var root = new GameObject("Scenario Points").transform;
            var points = new List<Transform>();
            var routes = new List<ScenarioLayout.Route>();
            Transform Point(string id, Vector3 position)
            {
                var t = new GameObject(id).transform;
                t.SetParent(root, false);
                t.position = position;
                return t;
            }
            var hostage = mission.zone.hostage.transform;
            var doors = Object.FindObjectsByType<RescueDoor>(FindObjectsSortMode.None);
            var path = new NavMeshPath();
            var used = new List<Vector3>();
            foreach (var anchor in new[] { hostage, layout.primary.transform, layout.optional.transform })
            {
                if (!NavMesh.SamplePosition(anchor.position, out var start, 1f, NavMesh.AllAreas))
                    throw new InvalidOperationException("Missing NavMesh near " + anchor.name);
                Debug.Log($"SCENARIO anchor {anchor.name} {start.position}");
                for (int i = 0; i < 32; i++)
                {
                    var dir = Quaternion.Euler(0, i * 45f, 0) * Vector3.forward;
                    var sample = start.position + dir * (1.5f + (i / 8) * 1.25f);
                    if (!NavMesh.SamplePosition(sample, out var hit, 0.35f, NavMesh.AllAreas)) continue;
                    var pos = hit.position;
                    if (used.Any(p => (p - pos).sqrMagnitude < 1.44f) ||
                        doors.Any(d => Vector3.ProjectOnPlane(pos - d.transform.position, Vector3.up).magnitude < 1.5f) ||
                        Physics.CheckCapsule(pos + Vector3.up * 0.35f, pos + Vector3.up * 1.47f, 0.28f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                        !NavMesh.CalculatePath(start.position, pos, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                    used.Add(pos);
                    if (points.Count < 5) points.Add(Point($"H{points.Count + 1}", pos));
                    else
                    {
                        var goal = Vector3.Distance(start.position, pos) >= 1.3f ? start.position : anchor.position;
                        if (Vector3.Distance(goal, pos) < 1.3f) continue;
                        routes.Add(new ScenarioLayout.Route { start = Point($"N{routes.Count + 1}", pos), patrol = Point($"P{routes.Count + 1}", goal) });
                    }
                    if (routes.Count >= 10) break;
                }
                if (routes.Count >= 10) break;
            }
            foreach (var route in routes)
            {
                var neighbor = routes.Where(other => other != route && Vector3.Distance(route.start.position, other.start.position) >= 1.2f &&
                    !NavMesh.Raycast(route.start.position, other.start.position, out _, NavMesh.AllAreas))
                    .OrderBy(other => Vector3.Distance(route.start.position, other.start.position)).FirstOrDefault();
                if (neighbor != null) route.patrol.position = neighbor.start.position;
            }
            layout.hostageStarts = points.ToArray();
            layout.routes = routes.ToArray();
            Debug.Log($"SCENARIO points={points.Count} routes={routes.Count}");
            if (points.Count < 2 || routes.Count < 2 || !EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("Insufficient scene points");
        }
    }
}
