using CQB.Rescue.Coop;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using CQB.Rescue;
using Object = UnityEngine.Object;

public static class ValidateTrainingMenu
{
    const string Key = "TrainingMenu.Smoke";

    public static void Run()
    {
        EditorSceneManager.OpenScene(EditorBuildSettings.scenes[0].path);
        SessionState.SetBool(Key,true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Register()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key,false)) return;
            SessionState.EraseBool(Key);
            EditorApplication.delayCall += Check;
        };
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Debug.Log("MENU PASS " + message);
    }

    static async Awaitable Ready(int index)
    {
        double limit = EditorApplication.timeSinceStartup + 80;
        while (SceneManager.GetActiveScene().buildIndex != index)
        {
            if (EditorApplication.timeSinceStartup > limit) throw new TimeoutException("Scene " + index);
            await Awaitable.NextFrameAsync();
        }
        await Awaitable.NextFrameAsync();
        await Awaitable.NextFrameAsync();
        Require(Time.timeScale == 1f && !TrainingMenu.Paused, "Scene " + index + " running");
    }

    static void Click(string name)
    {
        var menu = Object.FindFirstObjectByType<TrainingMenu>();
        var button = menu.GetComponentsInChildren<Button>().Single(b=>b.name==name);
        button.onClick.Invoke();
    }

    static async Awaitable Pause()
    {
        var navigation = Object.FindFirstObjectByType<TrainingMenu>();
        Require(navigation && navigation.enabled, "Scene navigation enabled");
        const string layout = "TrainingMenuController";
        InputSystem.RegisterLayout(@"{""name"":""TrainingMenuController"",""extend"":""XRController"",""controls"":[{""name"":""menuButton"",""layout"":""Button"",""format"":""FLT"",""sizeInBits"":32,""offset"":0}]}");
        var device = InputSystem.AddDevice(layout);
        try
        {
            InputSystem.SetDeviceUsage(device, UnityEngine.InputSystem.CommonUsages.LeftHand);
            await System.Threading.Tasks.Task.Delay(100);
            var button = device.GetChildControl<ButtonControl>("menuButton");
            InputSystem.QueueDeltaStateEvent(button, 1f);
            InputSystem.Update();
            double timeout = EditorApplication.timeSinceStartup + 3;
            while (!TrainingMenu.Paused && EditorApplication.timeSinceStartup < timeout)
                await Awaitable.NextFrameAsync();
            InputSystem.QueueDeltaStateEvent(button, 0f);
            InputSystem.Update();
        }
        finally
        {
            InputSystem.RemoveDevice(device);
            InputSystem.RemoveLayout(layout);
        }
        Require(TrainingMenu.Paused && Time.timeScale == 0, "Pause");
        Click("Senaryo Değiştir");
    }

    static async void Check()
    {
        try
        {
            await Ready(0);
            Require(Object.FindObjectsByType<RawImage>(FindObjectsSortMode.None).Count(x=>x.texture)==2,"Two previews");
            Click("POLİGON");
            await Ready(1);
            await Pause();
            Click("Rehine Kurtarmaya Geç");
            Click("Rehine Kurtarmaya Geç");
            await Ready(2);
            var mission = Object.FindFirstObjectByType<MissionController>();
            var session = RescueSessionManager.Instance;
            Require(session && session.StartDirectHost(), "Local host");
            double readyBy = EditorApplication.timeSinceStartup + 15;
            while ((!RescueWorldSync.Instance || !RescueWorldSync.Instance.IsSpawned) && EditorApplication.timeSinceStartup < readyBy)
                await Awaitable.NextFrameAsync();
            Require(RescueWorldSync.Instance && RescueWorldSync.Instance.IsServer, "Server menu authority");
            Require(mission.Begin(),"Mission started");
            await Pause();
            Require(RescueWorldSync.Instance.MenuState.Value.x > 0, "Host published pause");
            float elapsed = mission.Elapsed;
            Click("Poligona Geç");
            Click("Kal");
            double limit = EditorApplication.timeSinceStartup + 8;
            while (TrainingMenu.Paused && EditorApplication.timeSinceStartup < limit)
                await Awaitable.NextFrameAsync();
            Require(mission.Elapsed - elapsed < 0.5f && !TrainingMenu.Paused, "Countdown preserves mission time");
            await Pause();
            Click("Poligona Geç");
            Click("Poligona Geç");
            Require(mission.State == MissionState.Abandoned && mission.Report.Score == 0 &&
                mission.GetComponent<MissionReportPanel>().Visible,"Abandonment report");
            await Ready(1);
            Require(!RescueSessionManager.Instance || !RescueSessionManager.Instance.IsConnected, "Host left session");
            Debug.Log("MENU PASS complete");
            EditorApplication.Exit(0);
        }
        catch(Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
    }
}
