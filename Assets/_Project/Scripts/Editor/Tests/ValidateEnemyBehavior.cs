using System;
using System.Threading.Tasks;
using CQB.Rescue;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace CQB.Editor
{
    public static class ValidateEnemyBehavior
    {
        const string Pending = "CQB.ValidateEnemyBehavior";

        public static void Run()
        {
            var state = new EnemyBlackboard();
            state.SchedulePatrol(0f);
            EnemyAction[] priority = { EnemyAction.Observe, EnemyAction.Investigate, EnemyAction.Patrol };
            Require(EnemyDecision.Select(state, true, 1f, 6f, priority) == EnemyAction.Patrol, "Pure patrol decision");
            state.NotifySound(Vector3.one, 1f);
            Require(EnemyDecision.Select(state, true, 1f, 6f, priority) == EnemyAction.Protect, "Sound protection decision");
            state.FinishReaction();
            Require(EnemyDecision.Select(state, true, 2f, 6f, priority) == EnemyAction.Investigate, "Sound investigation decision");
            state.FinishSoundInvestigation(1f);
            Require(EnemyDecision.Select(state, true, 2f, 6f, priority) == EnemyAction.Patrol, "Consumed sound is not repeated");
            state.RequestMove();
            Require(EnemyDecision.Select(state, true, 2f, 6f, priority) == EnemyAction.Move, "Manual move overrides autonomy");
            state.Deactivate();
            Require(EnemyDecision.Select(state, true, 2f, 6f, priority) == EnemyAction.Inactive, "Terminal decision");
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
                var actor = Object.FindFirstObjectByType<EnemyScenarioActor>();
                var animator = actor.GetComponentInChildren<Animator>();
                var agent = actor.GetComponent<NavMeshAgent>();
                var perception = actor.GetComponent<EnemyPerception>();
                Require(actor.AutonomousEnabled && actor.marker, "Autonomous scene binding");
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                perception.SetTargetProvider(null);
                Vector3 home = actor.transform.position;
                actor.State.SchedulePatrol(Time.time);
                await Until(() => actor.CurrentAction == EnemyAction.Patrol, "Patrol starts");
                await Until(() => animator.GetCurrentAnimatorStateInfo(0).IsName("Walk"), "Walk animation");
                Require(animator.GetFloat("WalkRate") > 0f && animator.GetFloat("WalkRate") <= 1.5f, "Walk rate parameter");
                await Until(() => Vector3.Distance(actor.transform.position, actor.marker.position) < 0.35f && actor.CurrentAction != EnemyAction.Patrol, "Patrol reaches marker");
                actor.State.SchedulePatrol(Time.time);
                await Until(() => Vector3.Distance(actor.transform.position, home) < 0.35f && actor.CurrentAction != EnemyAction.Patrol, "Patrol returns home");

                Vector3 direction = Vector3.ProjectOnPlane(actor.marker.position - home, Vector3.up).normalized;
                actor.transform.rotation = Quaternion.LookRotation(direction);
                var target = new GameObject("Behavior test target");
                var aim = new GameObject("Aim");
                aim.transform.SetParent(target.transform);
                aim.transform.localPosition = Vector3.up * 1.6f;
                target.transform.position = actor.transform.position + direction * 0.75f;
                var provider = target.AddComponent<SceneTargetProvider>();
                provider.Configure(target.transform, aim.transform);
                perception.SetTargetProvider(provider);
                await Until(() => actor.CurrentAction == EnemyAction.Observe && actor.State.Target.Visible, "Visible target observed");
                Require(!agent.hasPath, "Observe stops navigation");
                await Until(() => animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"), "Standing observation pose");
                var head = animator.GetBoneTransform(HumanBodyBones.Head);
                var leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                var rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                float standingHead = head.position.y - actor.transform.position.y;
                float standingLeft = leftFoot.position.y - actor.transform.position.y;
                float standingRight = rightFoot.position.y - actor.transform.position.y;
                target.transform.position += Vector3.forward * 30f;
                await Until(() => actor.CurrentAction == EnemyAction.Investigate, "Lost target investigated");
                await Until(() => actor.CurrentAction != EnemyAction.Investigate && !actor.State.Target.Target, "Investigation ends after memory expiry");
                perception.SetTargetProvider(null);
                Object.Destroy(target);

                var optional = Array.Find(Object.FindObjectsByType<EnemyScenarioActor>(FindObjectsInactive.Include, FindObjectsSortMode.None), a => a != actor);
                Require(optional && !optional.gameObject.activeSelf, "Optional actor starts disabled");
                var source = new GameObject("Behavior test sound source");
                source.transform.position = actor.marker.position;
                Require(WeaponProjectileFlight.Launch(source.transform, source.transform, 1f, 1f, null), "Real sound event through existing projectile pool");
                await Until(() => actor.CurrentAction == EnemyAction.Protect, "Sound protection starts");
                optional.gameObject.SetActive(true);
                optional.GetComponent<EnemyPerception>().SetTargetProvider(null);
                optional.State.SchedulePatrol(Time.time + 60f);
                await Until(() => animator.GetCurrentAnimatorStateInfo(0).IsName("Duck"), "Duck animation");
                await Until(() => animator.GetCurrentAnimatorStateInfo(0).IsName("Crouch"), "Crouch animation");
                float crouchHead = head.position.y - actor.transform.position.y;
                float crouchLeft = leftFoot.position.y - actor.transform.position.y;
                float crouchRight = rightFoot.position.y - actor.transform.position.y;
                Debug.Log($"NPC POSE standingHead={standingHead:F3} crouchHead={crouchHead:F3} feet={crouchLeft:F3}/{crouchRight:F3}");
                Require(standingHead - crouchHead > 0.15f, "Mocap crouch lowers head");
                Require(crouchLeft >= standingLeft - 0.15f && crouchRight >= standingRight - 0.15f, "Crouch feet remain above ground tolerance");
                await Until(() => animator.GetCurrentAnimatorStateInfo(0).IsName("Recover"), "Recovery animation");
                Require(optional.CurrentAction == EnemyAction.Idle && !optional.State.ReactionPending, "Two NPC states isolated");
                await Until(() => actor.CurrentAction != EnemyAction.Protect, "Protection completes");
                Object.Destroy(source);
                await Profile(actor, optional);
                actor.Deactivate();
                actor.RequestMove();
                await Until(() => animator.GetCurrentAnimatorStateInfo(0).IsName("Inactive"), "Terminal animation");
                Require(actor.CurrentAction == EnemyAction.Inactive && !agent.hasPath, "Terminal stops navigation");
                Debug.Log("ENEMY BEHAVIOR PASS");
                EditorApplication.Exit(0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                EditorApplication.Exit(1);
            }
        }

        static async Task Profile(EnemyScenarioActor a, EnemyScenarioActor b)
        {
            a.State.SchedulePatrol(Time.time);
            b.State.SchedulePatrol(Time.time);
            long peak = 0, bytes = 0, frameTicks = 0, enginePeakNs = 0;
            int lastFrame = Time.frameCount;
            int samples = 0;
            var ai = UnityEngine.Profiling.Recorder.Get("PreUpdate.AIUpdate");
            var aiPost = UnityEngine.Profiling.Recorder.Get("PreLateUpdate.AIUpdatePostScript");
            var animation = UnityEngine.Profiling.Recorder.Get("PreLateUpdate.DirectorUpdateAnimationBegin");
            ai.enabled = aiPost.enabled = animation.enabled = true;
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
                float end = Time.time + 6f;
                while (Time.time < end)
                {
                    await Awaitable.NextFrameAsync();
                    enginePeakNs = Math.Max(enginePeakNs, ai.elapsedNanoseconds + aiPost.elapsedNanoseconds + animation.elapsedNanoseconds);
                }
            }
            finally { NpcEditorTiming.Report = null; ai.enabled = aiPost.enabled = animation.enabled = false; }
            peak = Math.Max(peak, frameTicks);
            Debug.Log($"AUTONOMOUS PROFILE ticks={samples} peakFrameMs={1000d * peak / System.Diagnostics.Stopwatch.Frequency:F4} GCBytes={bytes} sceneEnginePeakMs={enginePeakNs / 1e6:F4}");
            Require(samples > 0 && bytes == 0, "Autonomous AI tick allocation free");
        }

        static async Task Until(Func<bool> condition, string message)
        {
            double deadline = EditorApplication.timeSinceStartup + 12d;
            while (!condition())
            {
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException(message);
                await Awaitable.NextFrameAsync();
            }
            Debug.Log("BEHAVIOR PASS: " + message);
        }

        static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
            Debug.Log("BEHAVIOR PASS: " + message);
        }
    }
}
