using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using CQB.Training;

public static class ValidatePresentation
{
    public static async Task<object> Run()
    {
        if (!UnityEditor.EditorApplication.isPlaying) throw new Exception("Run in Play Mode");
        int passed = 0;
        var probe = new GameObject("PresentationValidation");
        XRHMD hmd = null;
        try
        {
            foreach (var grab in UnityEngine.Object.FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>(FindObjectsSortMode.None))
            {
                if (grab.GetComponent<AutomaticFire>() == null && grab.GetComponent<SilahScript>() == null) continue;
                if (grab.movementType != UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable.MovementType.Instantaneous)
                    throw new Exception("Grab was not restored");
                passed++;
            }
            var visuals = probe.AddComponent<ShotVisual>();
            for (int i = 0; i < 50; i++) visuals.Emit(Vector3.zero, Vector3.forward * 5);
            if (probe.GetComponentsInChildren<LineRenderer>().Length != 8 || probe.GetComponentsInChildren<Collider>().Length != 0)
                throw new Exception("Tracer pool invalid");
            passed++;
            await Task.Delay(400);
            if (probe.GetComponentsInChildren<LineRenderer>().Any(l => l.enabled)) throw new Exception("Tracer did not expire");
            passed++;
            var panel = UnityEngine.Object.FindFirstObjectByType<TrainingSessionPanel>();
            panel.session.ResetSession(); panel.Refresh();
            if (!panel.metricsText.text.Contains("—") || panel.metricsText.text.Contains("Son ")) throw new Exception("No-data metrics invalid");
            passed++;
            string headTest = "real HMD present; synthetic injection skipped";
            if (!InputSystem.devices.Any(d => d is XRHMD))
            {
                hmd = InputSystem.AddDevice<XRHMD>();
                var rotation = Quaternion.Euler(0, 45, 0);
                using (var buffer = UnityEngine.InputSystem.LowLevel.StateEvent.From(hmd, out var eventPtr))
                {
                    hmd.centerEyePosition.WriteValueIntoEvent(new Vector3(0, 1.6f, 0), eventPtr);
                    hmd.centerEyeRotation.WriteValueIntoEvent(rotation, eventPtr);
                    hmd.trackingState.WriteValueIntoEvent(3, eventPtr);
                    hmd.isTracked.WriteValueIntoEvent(1f, eventPtr);
                    InputSystem.QueueEvent(eventPtr);
                }
                InputSystem.Update();
                await Task.Delay(150);
                var camera = UnityEngine.Object.FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>().Camera;
                if (Quaternion.Angle(camera.transform.localRotation, rotation) > 1f) throw new Exception("Head rotation did not reach camera");
                passed++;
                headTest = "Synthetic HMD rotation reaches camera (45 degrees)";
            }
            return new { passed, headTest };
        }
        finally
        {
            if (hmd != null) InputSystem.RemoveDevice(hmd);
            UnityEngine.Object.Destroy(probe);
        }
    }
}
