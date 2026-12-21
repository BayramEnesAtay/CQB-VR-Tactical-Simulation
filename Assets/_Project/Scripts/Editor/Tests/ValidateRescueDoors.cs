using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CQB.Rescue;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace CQB.Editor
{
    public static class ValidateRescueDoors
    {
        const string Pending = "CQB.ValidateRescueDoors";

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
            try
            {
                await Task.Delay(1200);
                var first = Object.FindFirstObjectByType<EnemyScenarioActor>();
                first.SetAutonomousEnabled(false);
                var start = first.transform.position;
                var goal = first.marker.position;
                EnemyScenarioActor second = null;
                bool placed = false;
                foreach (var offset in new[] {Vector3.forward * 4, Vector3.back * 4, Vector3.right * 4, Vector3.left * 4, Vector3.forward * 2, Vector3.back * 2})
                {
                    if (!Sample(start + offset, out var a) || !Sample(goal + offset, out var b)) continue;
                    if (NavMesh.Raycast(a, b, out _, NavMesh.AllAreas)) continue;
                    if (Vector3.Distance(a,b) < 1f) continue;
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/HostageRescue/ScenarioNpc.prefab");
                    second = Object.Instantiate(prefab, a, first.transform.rotation).GetComponent<EnemyScenarioActor>();
                    second.SetAutonomousEnabled(false);
                    second.marker = new GameObject("Second NPC test marker").transform;
                    second.marker.position = b;
                    placed = true;
                    break;
                }
                Require(placed, "Second route unavailable");
                var secondStart = second.transform.position;
                Debug.Log($"Movement fixture: {start} -> {goal}, {secondStart} -> {second.marker.position}");
                await Until(() => second.GetComponent<NavMeshAgent>().isOnNavMesh, "second agent initialized");
                first.RequestMove();
                second.RequestMove();
                bool movementPassed = false;
                try
                {
                    await Until(() => Vector3.Distance(first.transform.position, start) > 0.25f &&
                                  Vector3.Distance(second.transform.position, secondStart) > 0.25f, "two actors moving");
                await Until(() => Arrived(first) && Arrived(second), "two actors reaching separate goals");
                await Until(() => !first.GetComponent<NavMeshAgent>().hasPath &&
                                  !second.GetComponent<NavMeshAgent>().hasPath, "both moves finished");
                await Task.Delay(350);
                    movementPassed = true;
                    Debug.Log("PASS two NPCs reached separate markers");
                }
                catch (TimeoutException ex)
                {
                    var nav = second.GetComponent<NavMeshAgent>();
                    Debug.LogWarning($"{ex.Message}: {first.transform.position}, {second.transform.position}, dest={nav.destination}, hasPath={nav.hasPath}, status={nav.pathStatus}, speed={nav.velocity}, tick={second.IsInvoking()}");
                }
                var doors = Object.FindObjectsByType<RescueDoor>(FindObjectsSortMode.InstanceID);
                Require(doors.Length == 11, "Expected 11 doors");
                int routes = 0;
                bool retryPassed = false;
                foreach (var door in doors)
                {
                    var closed = door.transform.localRotation;
                    var open = closed * Quaternion.Euler(0, door.openAngle, 0);
                    var leaf = door.leaf;
                    var obstacle = leaf.GetComponent<NavMeshObstacle>();
                    Require(obstacle && obstacle.carving && door.handle, door.name + " missing door bindings");
                    var center = leaf.bounds.center;
                    center.y = leaf.bounds.min.y;
                    var normal = leaf.bounds.size.x < leaf.bounds.size.z ? Vector3.right : Vector3.forward;
                    var probes = new List<(Vector3 start, Vector3 end)>();
                    foreach (float offset in new[] { 0f, -0.15f, 0.15f, -0.3f, 0.3f })
                    foreach (float distance in new[] { 0.65f, 0.9f, 1.2f })
                    {
                        var mid = center + Vector3.Cross(Vector3.up, normal) * offset;
                        if (Sample(mid + normal * distance, out var near) &&
                            Sample(mid - normal * distance, out var far) &&
                            NavMesh.Raycast(near, far, out _, NavMesh.AllAreas))
                            probes.Add((near, far));
                    }
                    bool sideA = Sample(center + normal * 0.9f, out var a);
                    bool sideB = Sample(center - normal * 0.9f, out var b);
                    bool blocked = sideA && sideB && NavMesh.Raycast(a, b, out _, NavMesh.AllAreas);
                    var path = new NavMeshPath();
                    bool isolated = blocked && (!NavMesh.CalculatePath(a,b,NavMesh.AllAreas,path) || path.status != NavMeshPathStatus.PathComplete);
                    bool testRetry = !retryPassed && isolated;
                    if (testRetry)
                    {
                        Require(first.GetComponent<NavMeshAgent>().Warp(a), "door approach");
                        first.marker.position = b;
                        first.RequestMove();
                        await Task.Delay(1900);
                        Require(Vector3.Dot(first.transform.position-center, normal) > 0, "crossed closed door");
                    }
                    door.handle.selectEntered.Invoke(new UnityEngine.XR.Interaction.Toolkit.SelectEnterEventArgs());
                    await Until(() => Quaternion.Angle(door.transform.localRotation, open) < 0.1f, door.name + " open");
                    await Task.Delay(850);
                    bool opensRoute = blocked && !NavMesh.Raycast(a,b,out _,NavMesh.AllAreas);
                    probes.RemoveAll(p => NavMesh.Raycast(p.start, p.end, out _, NavMesh.AllAreas));
                    if (testRetry && opensRoute)
                    {
                        try
                        {
                            await Until(() => Arrived(first), door.name + " resumed after opening");
                            retryPassed = true;
                        }
                        catch (TimeoutException)
                        {
                            var agent = first.GetComponent<NavMeshAgent>();
                            Debug.LogWarning($"Retry failed at {door.name}: {agent.nextPosition} -> {b}, {agent.pathStatus}, hasPath={agent.hasPath}");
                        }
                    }
                    door.handle.selectEntered.Invoke(new UnityEngine.XR.Interaction.Toolkit.SelectEnterEventArgs());
                    await Until(() => Quaternion.Angle(door.transform.localRotation, closed) < 0.1f, door.name + " close");
                    await Task.Delay(850);
                    bool verified = probes.Exists(p => NavMesh.Raycast(p.start, p.end, out _, NavMesh.AllAreas));
                    if (verified) routes++;
                    Debug.Log($"PASS swing {door.name} ({door.transform.position}), direct route closed/open/closed: {verified}");
                }
                Debug.Log($"Door results: 11/11 swings, {routes}/11 direct routes, NPC retry: {retryPassed}");
                Require(retryPassed, "No door validated automatic NPC retry");
                Require(movementPassed, "Two-agent movement incomplete");
                Require(routes == doors.Length, "Incomplete door traversal coverage");
                EditorApplication.Exit(0);
            }
            catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
        }

        static bool Sample(Vector3 point, out Vector3 result)
        {
            bool valid = NavMesh.SamplePosition(point, out var hit, 0.45f, NavMesh.AllAreas);
            result = hit.position;
            return valid;
        }

        static bool Arrived(EnemyScenarioActor actor) => Vector3.Distance(actor.transform.position, actor.marker.position) < 0.32f;

        static async Task Until(Func<bool> condition, string label)
        {
            double end = EditorApplication.timeSinceStartup + 20;
            while (!condition())
            {
                if (EditorApplication.timeSinceStartup >= end) throw new TimeoutException(label + " timed out");
                await Task.Delay(30);
            }
        }

        static void Require(bool valid, string message)
        {
            if (!valid) throw new InvalidOperationException(message);
        }
    }
}
