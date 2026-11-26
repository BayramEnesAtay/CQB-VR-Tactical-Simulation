using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

/// <summary>Editor-only fallback; real headset input always takes priority.</summary>
[InitializeOnLoad]
public static class EditorXRSimulation
{
    private const string PrefabPath = "Assets/Samples/XR Interaction Toolkit/3.3.1/XR Interaction Simulator/XR Interaction Simulator.prefab";
    private static GameObject ownedSimulator;
    private static double startAfter;
    private static bool realHeadsetSeen;

    static EditorXRSimulation()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        EditorApplication.update += Update;
        InputSystem.onDeviceChange += OnDeviceChanged;
        startAfter = EditorApplication.timeSinceStartup + 2;
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            realHeadsetSeen = false;
            startAfter = EditorApplication.timeSinceStartup + 2;
        }
        else if (state == PlayModeStateChange.ExitingPlayMode)
        {
            RemoveSimulator();
            realHeadsetSeen = false;
        }
    }

    private static bool HasRealHeadset()
    {
        foreach (var device in InputSystem.devices)
            if (device is XRHMD && !(device is XRSimulatedHMD))
                return true;
        return false;
    }

    private static void OnDeviceChanged(InputDevice device, InputDeviceChange change)
    {
        if (!EditorApplication.isPlaying || !(device is XRHMD) || device is XRSimulatedHMD)
            return;
        if (change == InputDeviceChange.Added || change == InputDeviceChange.Reconnected || change == InputDeviceChange.Enabled)
        {
            realHeadsetSeen = true;
            RemoveSimulator();
        }
    }

    private static void Update()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isPaused || EditorApplication.isCompiling)
            return;
        if (HasRealHeadset())
        {
            realHeadsetSeen = true;
            RemoveSimulator();
            return;
        }
        // Do not switch to synthetic input after a headset disconnect during a VR session.
        if (realHeadsetSeen || ownedSimulator != null || EditorApplication.timeSinceStartup < startAfter)
            return;
        if (XRInteractionSimulator.instance != null || XRDeviceSimulator.instance != null ||
            Object.FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>() == null)
            return;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null) return;
        // Configure before OnEnable: the sample otherwise removes native HMDs
        // and stops real hand subsystems when it creates its synthetic devices.
        var staging = new GameObject("Editor XR Simulation Setup");
        staging.SetActive(false);
        ownedSimulator = Object.Instantiate(prefab, staging.transform);
        ownedSimulator.GetComponent<SimulatedDeviceLifecycleManager>().removeOtherHMDDevices = false;
        ownedSimulator.transform.SetParent(null, false);
        Object.DestroyImmediate(staging);
        ownedSimulator.name = "Editor XR Interaction Simulator";
        // Keep normal visibility: XRI's component locators skip DontSave objects
        // and would create duplicate device managers during Start.
        Object.DontDestroyOnLoad(ownedSimulator);
    }

    private static void RemoveSimulator()
    {
        if (ownedSimulator == null) return;
        var instance = ownedSimulator;
        ownedSimulator = null;
        Object.DestroyImmediate(instance);
    }
}
