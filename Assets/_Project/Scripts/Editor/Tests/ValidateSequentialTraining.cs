using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using CQB.Training;

public static class ValidateSequentialTraining
{
    private static void SetButton(InputDevice device, string name, float value)
    {
        using (var buffer = UnityEngine.InputSystem.LowLevel.StateEvent.From(device, out var eventPtr))
        {
            ((ButtonControl)device[name]).WriteValueIntoEvent(value, eventPtr);
            InputSystem.QueueEvent(eventPtr);
        }
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline) await Task.Delay(25);
        if (!condition()) throw new Exception("Timed out waiting for training state");
    }

    public static async Task<object> Run()
    {
        if (!UnityEditor.EditorApplication.isPlaying) throw new Exception("Run in Play Mode");
        var session = UnityEngine.Object.FindFirstObjectByType<TrainingSessionController>();
        float duration = session.durationSeconds, min = session.minimumDelay, max = session.maximumDelay, visible = session.targetVisibleSeconds;
        int countdown = session.countdownSeconds;
        bool timed = session.timedTargetMode;
        var originalMovement = UnityEngine.Object.FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>(FindObjectsSortMode.None)
            .ToDictionary(grab => grab, grab => grab.movementType);
        InputDevice device = null;
        int passed = 0;
        try
        {
            session.timedTargetMode = true; session.countdownSeconds = 0; session.durationSeconds = 30;
            session.minimumDelay = 0.1f; session.maximumDelay = 0.2f; session.targetVisibleSeconds = 0.5f;
            session.ResetSession();
            if (session.ActiveTargets.Any(t => t.gameObject.activeSelf)) throw new Exception("Targets visible before start");
            passed++;
            InputSystem.RegisterLayout("{\"name\":\"CQBTestController\",\"extend\":\"XRController\",\"controls\":[{\"name\":\"primary2DAxisClick\",\"layout\":\"Button\",\"format\":\"FLT\",\"sizeInBits\":32,\"offset\":0},{\"name\":\"secondaryButton\",\"layout\":\"Button\",\"format\":\"FLT\",\"sizeInBits\":32,\"offset\":4}]}");
            device = InputSystem.AddDevice("CQBTestController");
            InputSystem.SetDeviceUsage(device, UnityEngine.InputSystem.CommonUsages.RightHand);
            await Task.Delay(100);
            SetButton(device, "primary2DAxisClick", 1f);
            InputSystem.Update();
            await WaitFor(() => session.State == TrainingState.Running);
            passed++;
            SetButton(device, "primary2DAxisClick", 0f); InputSystem.Update();
            TrainingTarget previous = null;
            Vector3 previousPosition = default;
            for (int i = 0; i < 6; i++)
            {
                await WaitFor(() => session.ActiveTargets.Any(t => t.gameObject.activeSelf));
                var active = session.ActiveTargets.Where(t => t.gameObject.activeSelf).ToArray();
                if (active.Length != 1) throw new Exception("More than one active target");
                if (active[0] == previous && session.ActiveTargets.Count > 1)
                    throw new Exception("The same fixed target appeared twice");
                if (active[0] == previous && (active[0].transform.position - previousPosition).sqrMagnitude < 0.000001f)
                    throw new Exception("The reusable target did not move");
                passed++;
                await Task.Delay(60);
                if (!session.RecordShot(session.areaCenter, active[0])) throw new Exception("Visible target could not be scored");
                if (session.LastResponseSeconds <= 0 || session.AverageResponseSeconds <= 0) throw new Exception("Response time not recorded");
                previous = active[0];
                previousPosition = previous.transform.position;
            }
            if (session.Data.CompletedTargets != 6 || session.State != TrainingState.Running) throw new Exception("Repeated appearances ended session");
            passed++;
            await WaitFor(() => session.MissedAppearances > 0);
            passed++;
            InputSystem.SetDeviceUsage(device, UnityEngine.InputSystem.CommonUsages.LeftHand);
            SetButton(device, "secondaryButton", 1f); InputSystem.Update();
            await Task.Delay(150);
            SetButton(device, "secondaryButton", 0f); InputSystem.Update();
            if (session.State != TrainingState.Running) throw new Exception("Short Y press ended session");
            passed++;
            SetButton(device, "secondaryButton", 1f); InputSystem.Update();
            await WaitFor(() => session.State == TrainingState.Finished);
            if (session.FinishReason != "Kullanici bitirdi") throw new Exception("Y hold did not finish session");
            passed++;
            foreach (var grab in UnityEngine.Object.FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>(FindObjectsSortMode.None))
            {
                if (grab.GetComponent<SilahScript>() == null && grab.GetComponent<AutomaticFire>() == null) continue;
                if (!originalMovement.TryGetValue(grab, out var before) || grab.movementType != before)
                    throw new Exception("Original weapon grab not restored");
                passed++;
            }
            return new { passed, appearances = session.Data.CompletedTargets, averageSeconds = session.AverageResponseSeconds };
        }
        finally
        {
            if (device != null) InputSystem.RemoveDevice(device);
            InputSystem.RemoveLayout("CQBTestController");
            session.durationSeconds = duration; session.minimumDelay = min; session.maximumDelay = max;
            session.targetVisibleSeconds = visible; session.countdownSeconds = countdown; session.timedTargetMode = timed; session.ResetSession();
        }
    }
}
