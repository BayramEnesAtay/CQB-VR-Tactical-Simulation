using System;
using CQB.Rescue;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace CQB.Editor
{
    // Batch entry point. Run without -quit so the editor can enter Play Mode.
    public static class ValidateRescueNpc
    {
        const string Pending = "CQB.ValidateRescueNpc";
        static EnemyScenarioActor actor;
        static int step;
        static double deadline;
        static RescueZone zone;
        static int rescueEvents;
        static float enteredAt;
        static AsyncOperation reload;
        const string ScenePath = "Assets/_Project/Scenes/RescueEquipment.unity";

        public static void Run()
        {
            var a = new EnemyBlackboard();
            var b = new EnemyBlackboard();
            Require(EnemyDecision.Select(a) == EnemyAction.Idle, "starts idle");
            a.RequestMove();
            Require(EnemyDecision.Select(a) == EnemyAction.Move, "move request");
            a.NotifyEvent();
            Require(EnemyDecision.Select(a) == EnemyAction.React, "reaction interrupts motion");
            a.FinishReaction();
            Require(EnemyDecision.Select(a) == EnemyAction.Move, "motion resumes");
            a.Deactivate();
            a.NotifyEvent();
            a.RequestMove();
            Require(EnemyDecision.Select(a) == EnemyAction.Inactive && EnemyDecision.Select(b) == EnemyAction.Idle, "terminal and isolated state");
            EditorSceneManager.OpenScene(ScenePath);
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Register()
        {
            if (!SessionState.GetBool(Pending, false)) return;
            deadline = EditorApplication.timeSinceStartup + 90;
            EditorApplication.update += Check;
        }

        static void Check()
        {
            try
            {
                Require(EditorApplication.timeSinceStartup < deadline, "play mode timeout at step " + step);
                if (!EditorApplication.isPlaying || Time.timeSinceLevelLoad < 0.5f) return;
                if (step == 0)
                {
                    actor = UnityEngine.Object.FindFirstObjectByType<EnemyScenarioActor>();
                    Require(actor && actor.marker && actor.GetComponent<NavMeshAgent>().isOnNavMesh, "NPC scene bindings");
                    actor.SetAutonomousEnabled(false);
                    actor.RequestMove();
                    step++;
                }
                else if (step == 1 && Vector3.Distance(actor.transform.position, actor.marker.position) < 0.45f)
                {
                    actor.React();
                    step++;
                }
                else if (step == 2 && actor.GetComponentInChildren<Animator>().GetCurrentAnimatorStateInfo(0).IsName("React"))
                {
                    actor.Deactivate();
                    step++;
                }
                else if (step == 3 && actor.GetComponentInChildren<Animator>().GetCurrentAnimatorStateInfo(0).IsName("Inactive"))
                {
                    zone = UnityEngine.Object.FindFirstObjectByType<RescueZone>();
                    Require(zone && zone.hostage && zone.hostage.State == HostageState.Waiting, "hostage starts waiting");
                    zone.hostage.ToggleFollow();
                    rescueEvents = 0;
                    zone.HostageRescued += () => rescueEvents++;
                    var agent = zone.hostage.GetComponentInChildren<NavMeshAgent>();
                    Require(agent && agent.Warp(zone.GetComponent<BoxCollider>().bounds.center), "hostage placed in rescue zone");
                    enteredAt = Time.fixedTime;
                    step++;
                }
                else if (step == 4 && Time.fixedTime > enteredAt + 0.5f)
                {
                    Require(zone.hostage.State == HostageState.Rescued && rescueEvents == 1, "single rescue event through physics");
                    reload = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
                    step++;
                }
                else if (step == 5 && reload.isDone)
                {
                    Require(!actor && !zone, "previous scene unloaded");
                    zone = UnityEngine.Object.FindFirstObjectByType<RescueZone>();
                    actor = UnityEngine.Object.FindFirstObjectByType<EnemyScenarioActor>();
                    Require(zone && zone.hostage && zone.hostage.State == HostageState.Waiting, "hostage reset after reload");
                    Require(actor && actor.marker && actor.GetComponentInChildren<Animator>().GetCurrentAnimatorStateInfo(0).IsName("Idle"), "NPC reset after reload");
                    Debug.Log("PASS physics rescue, single event, fresh hostage and NPC after scene reload");
                    Finish(0);
                }
            }
            catch (Exception ex) { Debug.LogException(ex); Finish(1); }
        }

        static void Require(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException(description);
        }

        static void Finish(int code)
        {
            Debug.Log("Rescue NPC validation exit " + code);
            SessionState.EraseBool(Pending);
            EditorApplication.update -= Check;
            EditorApplication.Exit(code);
        }
    }
}
