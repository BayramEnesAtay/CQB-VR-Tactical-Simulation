using System;
using CQB.Rescue;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace CQB.Editor
{
    public static class ValidateEnemyPerception
    {
        const string Pending = "CQB.ValidateEnemyPerception";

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
                var actors = Object.FindObjectsByType<EnemyScenarioActor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                Require(actors.Length == 2, "Two scene NPCs");
                foreach (var actor in actors)
                {
                    var source = actor.GetComponent<EnemyPerception>().TargetProvider;
                    Require(source && source.TryGetTarget(actor.gameObject.scene, out _, out _), "Scene target binding");
                }

                Scene original = SceneManager.GetActiveScene();
                Scene isolated = SceneManager.CreateScene("Perception test", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                SceneManager.SetActiveScene(isolated);
                var npc = new GameObject("Perception NPC");
                var perception = npc.AddComponent<EnemyPerception>();
                var state = new EnemyBlackboard();
                perception.SoundHeard += position => state.NotifySound(position, Time.time);
                var target = new GameObject("Target");
                var aim = new GameObject("Aim");
                aim.transform.SetParent(target.transform);
                aim.transform.localPosition = Vector3.up * 1.6f;
                aim.AddComponent<SphereCollider>().radius = 0.2f;
                target.transform.position = Vector3.forward * 5f;
                var provider = target.AddComponent<SceneTargetProvider>();
                provider.Configure(target.transform, aim.transform);
                perception.SetTargetProvider(provider);

                var self = new GameObject("Self collider");
                self.transform.SetParent(npc.transform);
                self.transform.localPosition = new Vector3(0f, 1.6f, 1f);
                self.AddComponent<BoxCollider>().size = Vector3.one * 0.2f;
                var wall = new GameObject("Occluder");
                wall.transform.position = new Vector3(0f, 1.6f, 2.5f);
                wall.AddComponent<BoxCollider>().size = new Vector3(2f, 2f, 0.3f);
                wall.SetActive(false);

                void Sample(float time)
                {
                    Physics.SyncTransforms();
                    isolated.GetPhysicsScene().Simulate(Time.fixedDeltaTime);
                    perception.SampleVision(state, time);
                }

                Sample(1f);
                Require(state.Target.Visible && state.Target.Target == target.transform, "Visible despite self collider");
                ProfileSight(perception, state, 1f, "visible");
                Vector3 lastSeen = state.Target.LastPosition;
                wall.SetActive(true);
                Sample(2f);
                Require(!state.Target.Visible && state.Target.Target == target.transform && state.Target.LastPosition == lastSeen, "Occlusion preserves memory");
                ProfileSight(perception, state, 2f, "occluded");
                Sample(6f);
                Require(!state.Target.Target, "Memory expires");
                wall.SetActive(false);
                Sample(7f);
                Require(state.Target.Visible, "Reacquire after obstacle removed");
                target.transform.position = Vector3.back * 5f;
                Sample(8f);
                Require(!state.Target.Visible, "Outside field of view");
                target.transform.position = Vector3.forward * 30f;
                Sample(9f);
                Require(!state.Target.Visible, "Outside range");
                target.transform.position = Vector3.forward * 5f;
                Sample(10f);
                Require(state.Target.Visible, "Target returns");

                target.SetActive(false);
                Sample(11f);
                Require(!state.Target.Target, "Inactive target clears memory");
                target.SetActive(true);
                provider.Configure(npc.transform, aim.transform);
                Sample(12f);
                Require(!state.Target.Target, "Invalid aim hierarchy rejected");
                provider.Configure(target.transform, aim.transform);
                SceneManager.SetActiveScene(original);
                var other = new GameObject("Other scene target");
                var otherProvider = other.AddComponent<SceneTargetProvider>();
                otherProvider.Configure(other.transform, other.transform);
                perception.SetTargetProvider(otherProvider);
                Sample(13f);
                Require(!state.Target.Target, "Cross-scene target rejected");
                perception.SetTargetProvider(provider);
                SceneManager.SetActiveScene(isolated);
                var crowded = new GameObject("Saturated sight buffer");
                crowded.transform.SetParent(npc.transform);
                for (int i = 0; i < 16; i++)
                {
                    var collider = new GameObject("Self hit");
                    collider.transform.SetParent(crowded.transform);
                    collider.transform.localPosition = new Vector3(0f, 1.6f, 0.2f + i * 0.25f);
                    collider.AddComponent<BoxCollider>().size = Vector3.one * 0.1f;
                }
                Sample(13.5f);
                Require(!state.Target.Target, "Saturated buffer fails closed");
                crowded.SetActive(false);

                // These are real launch events through the existing projectile pool.
                SceneManager.SetActiveScene(original);
                var sourceObject = new GameObject("Other scene source");
                sourceObject.transform.position = npc.transform.position;
                Require(WeaponProjectileFlight.Launch(sourceObject.transform, sourceObject.transform, 1f, 1f, null), "Other scene launch");
                Require(float.IsNegativeInfinity(state.LastSoundAt), "Cross-scene sound ignored");
                SceneManager.SetActiveScene(isolated);
                var shooter = new GameObject("Synthetic sound source");
                shooter.transform.position = npc.transform.position;
                Require(WeaponProjectileFlight.Launch(npc.transform, npc.transform, 1f, 1f, null), "Self launch");
                Require(float.IsNegativeInfinity(state.LastSoundAt), "Own sound ignored");
                shooter.transform.position = Vector3.forward * 30f;
                Require(WeaponProjectileFlight.Launch(shooter.transform, shooter.transform, 1f, 1f, null), "Far launch");
                Require(float.IsNegativeInfinity(state.LastSoundAt), "Distant sound ignored");
                shooter.transform.position = Vector3.forward * 2f;
                Require(WeaponProjectileFlight.Launch(shooter.transform, shooter.transform, 1f, 1f, null), "Nearby launch");
                Require(!state.ReactionPending && state.LastSoundPosition == shooter.transform.position, "Nearby sound recorded");
                Require(!state.Target.Target, "Sound does not create sight memory");

                state.ClearPerception();
                Require(!state.ReactionPending && float.IsNegativeInfinity(state.LastSoundAt), "Clearing perception removes pending sound reaction");

                Sample(14f);
                state.Deactivate();
                Sample(15f);
                Require(!state.Target.Target && float.IsNegativeInfinity(state.LastSoundAt), "Terminal clears memory");
                perception.enabled = false;
                int calls = 0;
                perception.Heard += () => calls++;
                Require(WeaponProjectileFlight.Launch(shooter.transform, shooter.transform, 1f, 1f, null), "Disabled launch");
                Require(calls == 0, "Disabled NPC unsubscribed");
                perception.enabled = true;
                Require(WeaponProjectileFlight.Launch(shooter.transform, shooter.transform, 1f, 1f, null), "Reenabled launch");
                Require(calls == 1, "Reenabled NPC subscribed once");

                SceneManager.SetActiveScene(original);
                await SceneManager.UnloadSceneAsync(isolated);
                Object.Destroy(other);
                Object.Destroy(sourceObject);
                Debug.Log("ENEMY PERCEPTION PASS: scene binding, visibility, memory, sound, lifecycle");
                EditorApplication.Exit(0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                EditorApplication.Exit(1);
            }
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            Debug.Log("PERCEPTION PASS: " + message);
        }

        static void ProfileSight(EnemyPerception perception, EnemyBlackboard state, float time, string label)
        {
            const int samples = 500;
            for (int i = 0; i < 10; i++) perception.SampleVision(state, time);
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i = 0; i < samples; i++) perception.SampleVision(state, time);
            long elapsed = System.Diagnostics.Stopwatch.GetTimestamp() - start;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            double microseconds = elapsed * 1_000_000d / System.Diagnostics.Stopwatch.Frequency / samples;
            Debug.Log($"SIGHT PROFILE {label}: {samples} samples, {microseconds:F3} us/sample, {bytes} B GC");
            Require(bytes == 0, label + " sight sampling allocates 0 B");
        }
    }
}
