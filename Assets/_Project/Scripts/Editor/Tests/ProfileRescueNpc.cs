using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using CQB.Rescue;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;
using Scope = CQB.Rescue.NpcEditorTiming.Scope;

namespace CQB.Editor
{
    // Batch entry point without -quit. All fixture changes live in Play Mode.
    public static class ProfileRescueNpc
    {
        const string ScenePath = "Assets/_Project/Scenes/RescueEquipment.unity";
        const string Pending = "CQB.ProfileRescueNpc";
        static readonly int scopeCount = Enum.GetValues(typeof(Scope)).Length;
        static readonly long[] ticks = new long[scopeCount], bytes = new long[scopeCount];
        static readonly int[] calls = new int[scopeCount];
        static int lastFrame, requests, pairedFrames;
        static long frameTicks, peak, pairedPeak;

        public static void Run()
        {
            EditorSceneManager.OpenScene(ScenePath);
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Register()
        {
            EditorApplication.playModeStateChanged += mode =>
            {
                if (mode != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
                SessionState.EraseBool(Pending);
                EditorApplication.delayCall += Check;
            };
        }

        static async void Check()
        {
            try
            {
                await Task.Delay(1200);
                for (int n = 1; n <= 2; n++)
                {
                    await MeasureActors(n);
                    await Reload();
                }
                await Reload();
                Debug.Log("NPC PROFILE complete");
                EditorApplication.Exit(0);
            }
            catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
            finally { NpcEditorTiming.Report = null; }
        }

        static async Task MeasureActors(int n)
        {
            var actors = new EnemyScenarioActor[n];
            actors[0] = Object.FindFirstObjectByType<EnemyScenarioActor>();
            var optional = Object.FindObjectsByType<EnemyScenarioActor>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Single(a => !a.gameObject.activeSelf);
            if (n == 2)
            {
                actors[1] = optional;
                optional.gameObject.SetActive(true);
            }
            var start = actors[0].transform.position;
            var starts = new Vector3[n];
            var goals = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                actors[i].SetAutonomousEnabled(false);
                starts[i] = OnMesh(actors[i].transform.position);
                goals[i] = OnMesh(actors[i].marker.position);
            }
            // Align the real repeating timers for the simultaneous-retry case.
            foreach (var actor in actors) actor.enabled = false;
            foreach (var actor in actors) actor.enabled = true;
            await Task.Delay(1200);
            await Window(n, "idle", 3f, null);

            bool outward = true;
            int trips = 0;
            void Move()
            {
                for (int i = 0; i < n; i++)
                {
                    actors[i].marker.position = outward ? goals[i] : starts[i];
                    actors[i].RequestMove();
                }
                outward = !outward;
            }
            Move();
            await Window(n, "walk", 6f, () =>
            {
                for (int i = 0; i < n; i++)
                {
                    if (Vector3.Distance(actors[i].transform.position, actors[i].marker.position) > 0.23f ||
                        actors[i].GetComponent<NavMeshAgent>().hasPath) return;
                }
                trips++;
                Move();
            });
            if (trips == 0) throw new InvalidOperationException("Movement fixture did not complete a trip");
            // Finish the last request before changing the fixture.
            await Task.Delay(2200);
            var door = Object.FindObjectsByType<RescueDoor>(FindObjectsSortMode.None).First(x => x.name == "west");
            var center = door.leaf.bounds.center;
            center.y = door.leaf.bounds.min.y;
            var normal = door.leaf.bounds.size.x < door.leaf.bounds.size.z ? Vector3.right : Vector3.forward;
            for (int i = 0; i < n; i++)
            {
                var a = OnMesh(center + normal * (0.9f + i * 0.6f));
                var b = OnMesh(center - normal * 0.9f);
                var path = new NavMeshPath();
                if (NavMesh.CalculatePath(a,b,NavMesh.AllAreas,path) && path.status == NavMeshPathStatus.PathComplete)
                    throw new InvalidOperationException("Expected blocked route");
                if (!actors[i].GetComponent<NavMeshAgent>().Warp(a)) throw new InvalidOperationException("Warp failed");
                actors[i].marker.position = b;
                actors[i].RequestMove();
            }
            await Window(n, "blocked", 7f, null);
            if (calls[(int)Scope.NavRequest] < n*2 || (n == 2 && pairedFrames == 0))
                throw new InvalidOperationException("Expected repeated and synchronized requests");

            var sound = typeof(EnemyPerception).GetMethod("OnSound", BindingFlags.Instance | BindingFlags.NonPublic);
            var listeners = actors.Select(a => (Action<Scene,Vector3>)sound.CreateDelegate(typeof(Action<Scene,Vector3>),
                a.GetComponent<EnemyPerception>())).ToArray();
            void Cue()
            {
                foreach (var listener in listeners) listener(door.gameObject.scene, actors[0].transform.position);
            }
            Cue();
            await Window(n, "synthetic-cue", 2f, Cue);
        }

        static Vector3 OnMesh(Vector3 p)
        {
            if (!NavMesh.SamplePosition(p, out var hit, 0.5f, NavMesh.AllAreas))
                throw new InvalidOperationException("Missing NavMesh point " + p);
            return hit.position;
        }

        static void EndFrame()
        {
            peak = Math.Max(peak, frameTicks);
            if (requests >= 2) { pairedFrames++; pairedPeak = Math.Max(pairedPeak, frameTicks); }
            frameTicks = 0;
            requests = 0;
        }

        static void Record(Scope scope, long duration, long allocated)
        {
            int frame = Time.frameCount;
            if (frame != lastFrame) { EndFrame(); lastFrame = frame; }
            int i = (int)scope;
            ticks[i] += duration;
            bytes[i] += allocated;
            calls[i]++;
            if (scope == Scope.Tick || scope == Scope.Perception) frameTicks += duration;
            if (scope == Scope.NavRequest) requests++;
        }

        static async Task Window(int n, string label, float seconds, Action drive)
        {
            Array.Clear(ticks, 0, ticks.Length); Array.Clear(bytes, 0, bytes.Length); Array.Clear(calls, 0, calls.Length);
            peak = frameTicks = pairedPeak = 0;
            requests = pairedFrames = 0;
            int begin = lastFrame = Time.frameCount;
            var end = Time.time + seconds;
            var timeout = EditorApplication.timeSinceStartup + 45;
            var aiUpdate = Recorder.Get("PreUpdate.AIUpdate");
            var aiPost = Recorder.Get("PreLateUpdate.AIUpdatePostScript");
            aiUpdate.enabled = aiPost.enabled = true;
            long engineTotal = 0, enginePeak = 0;
            int engineSamples = 0;
            NpcEditorTiming.Report = Record;
            try
            {
                while (Time.time < end)
                {
                    if (EditorApplication.timeSinceStartup > timeout) throw new TimeoutException(label);
                    drive?.Invoke();
                    await Awaitable.NextFrameAsync();
                    if (aiUpdate.sampleBlockCount != 0 || aiPost.sampleBlockCount != 0)
                    {
                        long engineNs = aiUpdate.elapsedNanoseconds + aiPost.elapsedNanoseconds;
                        engineTotal += engineNs;
                        enginePeak = Math.Max(enginePeak, engineNs);
                        engineSamples++;
                    }
                }
            }
            finally { NpcEditorTiming.Report = null; aiUpdate.enabled = aiPost.enabled = false; }
            EndFrame();
            int frames = Time.frameCount - begin;
            double ms = 1000.0 / Stopwatch.Frequency;
            Debug.Log($"NPC PROFILE n={n} {label} frames={frames} meanMs={(ticks[0]+ticks[4])*ms/frames:F6} peakMs={peak*ms:F6} pairedFrames={pairedFrames} pairedPeakMs={pairedPeak*ms:F6} GCBytes={bytes[0]+bytes[4]}");
            Debug.Log($"NPC ENGINE n={n} {label} framesWithSamples={engineSamples} meanSampleMs={engineTotal/1e6/Math.Max(1,engineSamples):F6} peakMs={enginePeak/1e6:F6}");
            foreach (Scope scope in Enum.GetValues(typeof(Scope)))
            {
                int i = (int)scope;
                if (calls[i] > 0) Debug.Log($"NPC SCOPE {n} {label} {scope} calls={calls[i]} usPerCall={ticks[i]*ms*1000/calls[i]:F3} bytes={bytes[i]}");
            }
        }

        static async Task Reload()
        {
            var previous = Object.FindObjectsByType<EnemyScenarioActor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            await EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            await Resources.UnloadUnusedAssets();
            GC.Collect();
            var live = Resources.FindObjectsOfTypeAll<EnemyScenarioActor>().Where(a => a.gameObject.scene.IsValid()).ToArray();
            if (previous.Any(a => a) || live.Length != 2 || live.Count(a => a.gameObject.activeInHierarchy) != 1)
                throw new InvalidOperationException("Actor retained across reload or incorrect default configuration");
            Debug.Log($"NPC RELOAD old={previous.Length} live={live.Length} active=1 managedHeapBytes={GC.GetTotalMemory(false)}");
        }
    }
}
