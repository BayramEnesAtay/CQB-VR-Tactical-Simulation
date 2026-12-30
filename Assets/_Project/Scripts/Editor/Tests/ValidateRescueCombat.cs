using System;
using System.Linq;
using System.Threading.Tasks;
using CQB.Rescue;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace CQB.Editor
{
    public static class ValidateRescueCombat
    {
        const string ScenePath = "Assets/_Project/Scenes/RescueEquipment.unity";
        const string Pending = "CQB.ValidateRescueCombat";
        static readonly Vector3 TestOrigin = new(1000f, 100f, 1000f);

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
                var actors = Object.FindObjectsByType<EnemyScenarioActor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                var actor = actors.Single(a => a.gameObject.activeSelf);
                var optional = actors.Single(a => !a.gameObject.activeSelf);
                var provider = actor.GetComponent<EnemyPerception>().TargetProvider;
                Require(provider.TryGetTarget(actor.gameObject.scene, out var player, out _), "Scene player target exists");
                var playerHealth = player.GetComponent<Health>();
                Require(playerHealth && playerHealth.IsAlive && player.GetComponent<CharacterController>(), "Player has health and XR character collider");
                var hostage = Object.FindFirstObjectByType<HostageDecision>();
                Require(hostage.GetComponent<Health>().IsAlive, "Hostage has health");
                Require(actors.All(a => a.GetComponent<EnemyCombat>() && a.GetComponent<WeaponDamageSource>().Owner == a.GetComponent<Health>()), "Both NPCs inherit combat and health");
                var pistols = Object.FindObjectsByType<SilahScript>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                var rifles = Object.FindObjectsByType<AutomaticFire>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                Require(pistols.Length >= 2 && rifles.Length >= 1 &&
                    pistols.All(p => p.GetComponent<WeaponDamageSource>().Owner == playerHealth) &&
                    rifles.All(r => r.GetComponent<WeaponDamageSource>().Owner == playerHealth), "All scene firearms carry the player damage source");

                actor.SetAutonomousEnabled(false);
                actor.GetComponent<EnemyPerception>().SetTargetProvider(null);
                await ValidateImpacts(pistols[0]);

                var target = CreateXrTarget(TestOrigin + Vector3.forward * 23f);
                PlaceForCombat(actor, TestOrigin + Vector3.forward * 20f, target.GetComponent<SceneTargetProvider>());
                var source = actor.transform;
                int shots = 0;
                ulong lastId = 0;
                bool validShotIds = true;
                float firstVisualAngle = float.PositiveInfinity;
                void OnShot(ShotEvent shot)
                {
                    if (shot.Source != source) return;
                    validShotIds &= shot.Id > lastId && shot.Scene == actor.gameObject.scene;
                    lastId = shot.Id;
                    shots++;
                    if (shots == 1)
                    {
                        var rifleVisual = actor.GetComponentsInChildren<Transform>().First(t => t.name == "NPC Rifle");
                        firstVisualAngle = Vector3.Angle(-rifleVisual.forward, actor.State.Target.LastPosition - shot.Origin);
                        Debug.Log($"COMBAT FIRST SHOT origin={shot.Origin} target={actor.State.Target.LastPosition} controller={target.GetComponent<CharacterController>().bounds} visualAngle={firstVisualAngle:F1}");
                    }
                }

                WeaponProjectileFlight.GameplayShotLaunched += OnShot;
                try
                {
                    var animator = actor.GetComponentInChildren<Animator>();
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    await Until(() => actor.CurrentAction == EnemyAction.Engage, "NPC selects engagement for visible live target");
                    await Until(() => animator.GetCurrentAnimatorStateInfo(0).IsName("Aim"), "Humanoid aim animation plays");
                    await Until(() => target.InjuryCount > 0, "Autonomous NPC damages XR character controller");
                    Require(target.InjuryCount == 1, "One shot records one injury");
                    Require(validShotIds && lastId != 0, "NPC shot carries unique ID and scene");
                    Require(firstVisualAngle < 18f, "Visual rifle is aligned with the simulated shot");
                    Require(!actor.State.ReactionPending, "NPC ignores own shot sound");

                    var wall = Cube("Combat sight blocker", TestOrigin + new Vector3(0, 1f, 22f), new Vector3(3f, 3f, 0.2f));
                    Physics.SyncTransforms();
                    await Until(() => actor.CurrentAction != EnemyAction.Engage, "Occlusion interrupts engagement");
                    int blockedShots = shots;
                    int blockedInjuries = target.InjuryCount;
                    await WaitForPhysics(1.15f);
                    Require(shots == blockedShots && target.InjuryCount == blockedInjuries, "Occluded target receives no further shots");
                    Object.Destroy(wall);
                    await Until(() => actor.CurrentAction == EnemyAction.Engage, "Engagement resumes when view clears");

                    optional.gameObject.SetActive(true);
                    optional.SetAutonomousEnabled(false);
                    optional.GetComponent<EnemyPerception>().SetTargetProvider(null);
                    Require(optional.GetComponent<Health>().InjuryCount == 0 && optional.CurrentAction != EnemyAction.Engage,
                        "Second NPC has independent combat state and health");

                    await Until(() => !target.IsAlive, "NPC follow-up hit depletes XR player");
                    Require(target.InjuryCount == 2, "Two torso hits are lethal");
                    Object.Destroy(target.gameObject);
                    var replacement = CreateXrTarget(TestOrigin + Vector3.forward * 23f);
                    actor.GetComponent<EnemyPerception>().SetTargetProvider(replacement.GetComponent<SceneTargetProvider>());
                    replacement.Protect();
                    var secondTarget = CreateXrTarget(TestOrigin + new Vector3(5f, 0f, 23f));
                    secondTarget.Protect();
                    PlaceForCombat(optional, TestOrigin + new Vector3(5f, 0f, 20f), secondTarget.GetComponent<SceneTargetProvider>());
                    await Until(() => actor.CurrentAction == EnemyAction.Engage && optional.CurrentAction == EnemyAction.Engage, "Two nearby NPCs engage independently");
                    await WaitForPhysics(2f);
                    await ProfileCombat(actor, optional);

                    var muzzle = new GameObject("Player test muzzle").transform;
                    muzzle.SetPositionAndRotation(actor.GetComponent<CapsuleCollider>().bounds.center + Vector3.back * 2f, Quaternion.LookRotation(Vector3.forward));
                    await FireUntilDepleted(pistols[0], muzzle, actor.GetComponent<Health>());
                    await Until(() => actor.CurrentAction == EnemyAction.Inactive && animator.GetCurrentAnimatorStateInfo(0).IsName("Defeated"), "Health depletion stops actor and plays final animation");
                    int terminalShots = shots;
                    actor.RequestMove();
                    actor.gameObject.SetActive(false);
                    actor.gameObject.SetActive(true);
                    await WaitForPhysics(1.2f);
                    Require(shots == terminalShots && actor.CurrentAction == EnemyAction.Inactive && !actor.GetComponent<Health>().IsAlive, "Terminal NPC remains inactive after re-enable");
                    Require(animator.GetCurrentAnimatorStateInfo(0).IsName("Defeated"), "Defeated animation is restored after re-enable");
                    Require(optional.GetComponent<Health>().IsAlive, "Other NPC remains alive");
                    optional.gameObject.SetActive(false);
                }
                finally { WeaponProjectileFlight.GameplayShotLaunched -= OnShot; }

                hostage.gameObject.SetActive(false);
                hostage.GetComponent<NavMeshAgent>().enabled = false;
                hostage.transform.position = TestOrigin + Vector3.forward * 40f;
                hostage.gameObject.SetActive(true);
                hostage.ToggleFollow();
                Require(hostage.State == HostageState.Following, "Hostage follows while alive");
                var hostageMuzzle = new GameObject("Hostage test muzzle").transform;
                Physics.SyncTransforms();
                hostageMuzzle.SetPositionAndRotation(hostage.GetComponent<CapsuleCollider>().bounds.center - hostage.transform.forward * 2f, Quaternion.LookRotation(hostage.transform.forward));
                await FireUntilDepleted(pistols[0], hostageMuzzle, hostage.GetComponent<Health>());
                hostage.ToggleFollow();
                Require(hostage.State == HostageState.Incapacitated && !hostage.TryRescue(), "Incapacitated hostage cannot follow or complete rescue");

                var terminalPlayerShot = new ShotEvent(lastId + 1, player.gameObject.scene, optional.transform, player.position);
                Require(playerHealth.ApplyDamage(new DamageInfo(terminalPlayerShot, player, player.position, InjuryZone.Head)), "Player health accepts game damage");
                Require(!playerHealth.IsAlive && !provider.TryGetTarget(player.gameObject.scene, out _, out _) &&
                    !WeaponProjectileFlight.Launch(pistols[0], hostageMuzzle, 10f, 60f, null), "Depleted player cannot be targeted or fire");

                var oldActor = actor;
                var operation = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
                while (!operation.isDone) await Awaitable.NextFrameAsync();
                var reloaded = Object.FindFirstObjectByType<EnemyScenarioActor>();
                var reloadedHostage = Object.FindFirstObjectByType<HostageDecision>();
                Require(!oldActor && reloaded && reloaded.GetComponent<Health>().IsAlive && reloadedHostage.State == HostageState.Waiting &&
                    reloadedHostage.GetComponent<Health>().IsAlive, "Scene reload resets NPC and hostage health/state");
                var reloadedProvider = reloaded.GetComponent<EnemyPerception>().TargetProvider;
                Require(reloadedProvider.TryGetTarget(reloaded.gameObject.scene, out var reloadedPlayer, out _) && reloadedPlayer.GetComponent<Health>().IsAlive,
                    "Scene reload resets player health");
                Require(Object.FindObjectsByType<WeaponProjectileFlight>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 0,
                    "Scene reload removes old projectile pool");
                Debug.Log("RESCUE COMBAT PASS");
                EditorApplication.Exit(0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                EditorApplication.Exit(1);
            }
        }

        static async Task ValidateImpacts(Component pistol)
        {
            var fixture = new GameObject("Damage test source");
            fixture.transform.position = TestOrigin;
            var muzzle = new GameObject("Damage test muzzle").transform;
            muzzle.SetParent(fixture.transform);
            muzzle.localPosition = Vector3.up;
            var target = Cube("Damage receiver", TestOrigin + new Vector3(0, 1, 5), Vector3.one).AddComponent<Health>();
            var extra = Cube("Second target collider", target.transform.position, Vector3.one * 0.8f);
            extra.transform.SetParent(target.transform, true);
            var wall = Cube("Blocking wall", TestOrigin + new Vector3(0, 1, 2), new Vector3(2f, 2f, 0.03f));
            int hits = 0;
            target.Damaged += _ => hits++;
            Fire(pistol, muzzle);
            await WaitForPhysics(0.2f);
            Require(hits == 0 && target.InjuryCount == 0, "Solid obstacle stops game damage");
            wall.SetActive(false);

            var other = SceneManager.CreateScene("Rescue damage isolation");
            var foreign = Cube("Foreign scene blocker", TestOrigin + new Vector3(0, 1, 2), Vector3.one).AddComponent<Health>();
            SceneManager.MoveGameObjectToScene(foreign.gameObject, other);
            Fire(pistol, muzzle);
            await WaitForPhysics(0.25f);
            Require(hits == 1 && target.InjuryCount == 1, "Multiple colliders receive one damage event and foreign scene blocker is ignored");
            Require(foreign.InjuryCount == 0, "No cross-scene game damage");
            await SceneManager.UnloadSceneAsync(other);
            Object.Destroy(target.gameObject);
            Object.Destroy(wall);

            async Task Burst()
            {
                for (int i = 0; i < 7; i++)
                {
                    Fire(pistol, muzzle);
                    await WaitForPhysics(0.04f);
                }
                await WaitForPhysics(0.4f);
            }
            // Establish the upper bound of the concurrent burst before checking reuse at cadence.
            for (int i = 0; i < 7; i++) Fire(pistol, muzzle);
            await WaitForPhysics(0.4f);
            var flight = Object.FindFirstObjectByType<WeaponProjectileFlight>(FindObjectsInactive.Include);
            int warmed = flight.transform.childCount;
            await Burst();
            Require(flight.transform.childCount == warmed, $"Warmed rescue projectile pool remains at {warmed} visuals");
            Object.Destroy(fixture);
        }

        static async Task ProfileCombat(EnemyScenarioActor first, EnemyScenarioActor second)
        {
            long bytes = 0, frameTicks = 0, peak = 0;
            int lastFrame = Time.frameCount;
            int samples = 0, firstShots = 0, secondShots = 0;
            long enginePeakNs = 0;
            var ai = UnityEngine.Profiling.Recorder.Get("PreUpdate.AIUpdate");
            var aiPost = UnityEngine.Profiling.Recorder.Get("PreLateUpdate.AIUpdatePostScript");
            var animation = UnityEngine.Profiling.Recorder.Get("PreLateUpdate.DirectorUpdateAnimationBegin");
            ai.enabled = aiPost.enabled = animation.enabled = true;
            void Record(ShotEvent shot)
            {
                if (shot.Source == first.transform) firstShots++;
                if (shot.Source == second.transform) secondShots++;
            }
            WeaponProjectileFlight.GameplayShotLaunched += Record;
            NpcEditorTiming.Report = (scope, duration, allocated) =>
            {
                if (scope != NpcEditorTiming.Scope.Tick) return;
                if (lastFrame != Time.frameCount)
                {
                    peak = Math.Max(peak, frameTicks);
                    frameTicks = 0;
                    lastFrame = Time.frameCount;
                }
                frameTicks += duration;
                bytes += allocated;
                samples++;
            };
            try
            {
                float end = Time.fixedTime + 4f;
                double deadline = EditorApplication.timeSinceStartup + 12d;
                while (Time.fixedTime < end)
                {
                    if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Combat profile physics did not advance");
                    await Awaitable.NextFrameAsync();
                    enginePeakNs = Math.Max(enginePeakNs, ai.elapsedNanoseconds + aiPost.elapsedNanoseconds + animation.elapsedNanoseconds);
                }
            }
            finally
            {
                NpcEditorTiming.Report = null;
                WeaponProjectileFlight.GameplayShotLaunched -= Record;
                ai.enabled = aiPost.enabled = animation.enabled = false;
            }
            peak = Math.Max(peak, frameTicks);
            Debug.Log($"COMBAT PROFILE ticks={samples} peakFrameMs={1000d * peak / System.Diagnostics.Stopwatch.Frequency:F4} GCBytes={bytes} shots={firstShots}/{secondShots} sceneEnginePeakMs={enginePeakNs / 1e6:F4}");
            Require(firstShots > 0 && secondShots > 0, "Both NPCs fire through the shared warmed projectile pool");
            Require(!first.State.ReactionPending && !second.State.ReactionPending, "Nearby allied gunfire does not interrupt engagement");
            Require(samples > 0 && bytes == 0, "Warmed combat AI tick allocation free");
        }

        static Health CreateXrTarget(Vector3 position)
        {
            var root = new GameObject("Combat test XR target");
            root.SetActive(false);
            root.layer = 2;
            root.transform.position = position;
            var controller = root.AddComponent<CharacterController>();
            controller.height = 2f;
            controller.center = Vector3.up;
            controller.radius = 0.4f;
            var offset = new GameObject("Offset");
            offset.transform.SetParent(root.transform, false);
            var cameraObject = new GameObject("Aim");
            cameraObject.transform.SetParent(offset.transform, false);
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            var xr = root.AddComponent<XROrigin>();
            xr.CameraFloorOffsetObject = offset;
            xr.Camera = camera;
            var health = root.AddComponent<Health>();
            var aim = new GameObject("Body observation point").transform;
            aim.SetParent(root.transform, false);
            // Tracked headset above and beside the collision capsule.
            aim.localPosition = new Vector3(0.55f, 2.15f, 0f);
            root.AddComponent<SceneTargetProvider>().Configure(root.transform, aim);
            root.SetActive(true);
            return health;
        }

        static void PlaceForCombat(EnemyScenarioActor actor, Vector3 position, SceneTargetProvider target)
        {
            actor.gameObject.SetActive(false);
            actor.GetComponent<NavMeshAgent>().enabled = false;
            actor.transform.SetPositionAndRotation(position, Quaternion.identity);
            actor.GetComponent<EnemyPerception>().SetTargetProvider(target);
            actor.SetAutonomousEnabled(true);
            actor.gameObject.SetActive(true);
        }

        static async Task FireUntilDepleted(Component weapon, Transform muzzle, Health target)
        {
            for (int i = 0; i < 8 && target.IsAlive; i++)
            {
                Fire(weapon, muzzle);
                await WaitForPhysics(0.16f);
            }
            Require(!target.IsAlive && target.InjuryCount == 2 && (target.LastZone == InjuryZone.Abdomen || target.LastZone == InjuryZone.Chest), $"Two torso impacts trigger terminal state ({target.name}, hits={target.InjuryCount}, last={target.LastZone})");
        }

        static void Fire(Component weapon, Transform muzzle)
        {
            Physics.SyncTransforms();
            Require(WeaponProjectileFlight.Launch(weapon, muzzle, 10f, 60f, null), "Accepted game projectile");
        }

        static GameObject Cube(string name, Vector3 position, Vector3 size)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.transform.position = position;
            cube.transform.localScale = size;
            return cube;
        }

        static Task WaitForPhysics(float duration)
        {
            float end = Time.fixedTime + duration;
            return Until(() => Time.fixedTime >= end, null);
        }

        static async Task Until(Func<bool> condition, string message)
        {
            double deadline = EditorApplication.timeSinceStartup + 12d;
            while (!condition())
            {
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException(message ?? "Physics did not advance");
                await Awaitable.NextFrameAsync();
            }
            if (message != null) Debug.Log("COMBAT PASS: " + message);
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            Debug.Log("COMBAT PASS: " + message);
        }
    }
}
