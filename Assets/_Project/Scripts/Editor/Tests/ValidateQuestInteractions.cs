using System;
using CQB.Training;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit;
using Object = UnityEngine.Object;
using CQB.Rescue;
using CQB.Rescue.Coop;

public static class ValidateQuestInteractions
{
    const string Pending = "ValidateQuestInteractions";

    public static void Run()
    {
        CQB.Editor.Tests.ValidateCoopMultiplayer.RunBatch();
        EditorSceneManager.OpenScene("Assets/_Project/Scenes/TirShootingRange_Scene.unity");
        ValidateRailTargetMovement.Run();
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Register()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.EraseBool(Pending);
            EditorApplication.delayCall += Check;
        };
    }

    static async void Check()
    {
        try
        {
            await Task.Delay(500);
            var panel = Object.FindFirstObjectByType<BoothTargetControlPanel>();
            var targets = panel.targetManager.boothTargets;
            for (int i = 0; i < 5; i++)
            {
                panel.targetManager.SetAllBoothsDistance(5, true);
                panel.boothButtons[i].onClick.Invoke();
                panel.SetDistance(20);
                for (int j = 0; j < 5; j++)
                {
                    if (targets[j].TargetDistance != (i == j ? 20 : 5)) throw new Exception("Wrong target " + i);
                    if (j > 0 && targets[j].railOrigin.z >= targets[j-1].railOrigin.z) throw new Exception("Reversed lanes");
                }
            }
            Debug.Log("COMMAND PASS five physical booths");
            await ValidateSequentialTraining.Run();
            Debug.Log("COMMAND PASS range shortcuts");
            await UnityEngine.SceneManagement.SceneManager.LoadSceneAsync("RescueEquipment");
            await Task.Delay(500);
            var mission = Object.FindFirstObjectByType<MissionController>();
            var gate = GameObject.Find("Mission entry barrier");
            if (!gate || !gate.GetComponent<BoxCollider>().enabled) throw new Exception("Gate missing");
            var ray = Array.Find(Object.FindObjectsByType<XRRayInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None),
                candidate => candidate.name == "Command pointer");
            if (!ray) throw new Exception("Right ray was not configured");
            // XR modality management disables tracked controllers in headless runs.
            for (var parent = ray.transform; parent; parent = parent.parent) parent.gameObject.SetActive(true);
            var original = ray.rayOriginTransform;
            var t = new GameObject("Test aim").transform;
            ray.rayOriginTransform = t;
            var lobby = Object.FindFirstObjectByType<RescueCoopLobbyPanel>();
            for (int i = 0; i < 36; i++)
            {
                if (i % 6 != 0 && lobby.keyButtons[i].transform.position.x >= lobby.keyButtons[i-1].transform.position.x)
                    throw new Exception("Reversed keys");
            }
            var right = ray.GetComponentInParent<NearFarInteractor>();
            var keyTarget = lobby.keyButtons[0];
            if (right.selectFilters.GetAt(0).Process(right, keyTarget)) throw new Exception("Grip accepted keypad selection");
            var weapon = Object.FindFirstObjectByType<XRGrabInteractable>();
            if (!weapon || ray.selectFilters.GetAt(0).Process(ray, weapon)) throw new Exception("X accepted a weapon");
            Debug.Log("COMMAND PASS object filters");
            lobby.ClearCode();
            InputSystem.RegisterLayout("{\"name\":\"QuestXTest\",\"extend\":\"XRController\",\"controls\":[{\"name\":\"primaryButton\",\"layout\":\"Button\",\"format\":\"FLT\",\"sizeInBits\":32,\"offset\":0}]}");
            var device = InputSystem.AddDevice("QuestXTest");
            InputSystem.SetDeviceUsage(device, UnityEngine.InputSystem.CommonUsages.LeftHand);
            foreach (char c in "A2B4C6")
            {
                int index = Array.IndexOf(lobby.keyChars, c.ToString());
                var key = lobby.keyButtons[index];
                t.position = key.transform.position + Vector3.forward * 0.35f;
                t.rotation = Quaternion.LookRotation(Vector3.back);
                Physics.SyncTransforms();
                await Task.Delay(120);
                Press(device, true);
                await Task.Delay(100);
                Press(device, false);
                await Task.Delay(100);
                if (ray.hasSelection) throw new Exception("Sticky command");
            }
            if (lobby.EnteredCode != "A2B4C6") throw new Exception("Code: " + lobby.EnteredCode);
            ray.rayOriginTransform = original;
            Object.Destroy(t.gameObject);
            InputSystem.RemoveDevice(device);
            Debug.Log("COMMAND PASS X keys and release");
            if (!mission.BeginAuthoritative()) throw new Exception("Start rejected");
            await Task.Delay(100);
            if (gate.activeSelf) throw new Exception("Gate still closed");
            Debug.Log("COMMAND PASS mission gate");
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            EditorApplication.Exit(1);
        }
    }

    static void Press(InputDevice device, bool pressed)
    {
        using var buffer = UnityEngine.InputSystem.LowLevel.StateEvent.From(device, out var e);
        ((UnityEngine.InputSystem.Controls.ButtonControl)device["primaryButton"]).WriteValueIntoEvent(pressed ? 1f : 0f, e);
        InputSystem.QueueEvent(e);
        InputSystem.Update();
    }
}
