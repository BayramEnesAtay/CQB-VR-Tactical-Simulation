using System;
using System.Linq;
using System.Threading.Tasks;
using CQB.Training;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class ValidateProjectileFlight
{
    private const string BatchPending = "CQB.ValidateProjectileFlight";

    public static void RunBatch()
    {
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/_Project/Scenes/TirShootingRange_Scene.unity");
        SessionState.SetBool(BatchPending, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    private static void RegisterBatch()
    {
        EditorApplication.playModeStateChanged += change =>
        {
            if (change != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(BatchPending, false)) return;
            SessionState.EraseBool(BatchPending);
            EditorApplication.delayCall += RunBatchCheck;
        };
    }

    private static async void RunBatchCheck()
    {
        try { Debug.Log(await Run()); EditorApplication.Exit(0); }
        catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
    }

    [MenuItem("Tools/CQB VR/Validate Projectile Flight")]
    private static async void ValidateFromMenu()
    {
        try { Debug.Log(await Run()); }
        catch (Exception exception) { Debug.LogException(exception); }
    }

    public static async Task<string> Run()
    {
        if (!EditorApplication.isPlaying)
            throw new InvalidOperationException("Run in Play Mode.");

        var fixture = new GameObject("Projectile Flight Validation");
        var muzzle = new GameObject("Muzzle").transform;
        muzzle.SetParent(fixture.transform);
        muzzle.SetPositionAndRotation(new Vector3(1000f, 100f, 1000f), Quaternion.LookRotation(Vector3.right));
        var target = Cube(fixture.transform, "Moving Target", muzzle.position + new Vector3(6f, 0f, 3f),
            new Vector3(0.08f, 2f, 1f)).AddComponent<TrainingTarget>();
        var blocker = Cube(fixture.transform, "Thin Blocker", muzzle.position + Vector3.right * 3f,
            new Vector3(0.015f, 2f, 1f));
        blocker.SetActive(false);
        var session = fixture.AddComponent<TrainingSessionController>();
        session.areaCenter = muzzle.position;
        session.areaSize = Vector3.one * 25f;
        session.countdownSeconds = 0;
        session.targets = new[] { target };
        var reporter = fixture.AddComponent<TrainingShotReporter>();
        reporter.session = session;

        void Fire(float range = 10f, float speed = 24f)
        {
            Require(WeaponProjectileFlight.Launch(muzzle, muzzle, range, speed, reporter), "Launch failed.");
        }

        Vector3 inPath = muzzle.position + Vector3.right * 6f;
        Vector3 outOfPath = inPath + Vector3.forward * 3f;
        try
        {
            session.BeginSession();
            Fire();
            Require(session.Data.Shots == 0, "The shot resolved immediately.");
            await WaitForPhysics(0.08f);
            target.transform.position = inPath;
            await WaitForPhysics(0.38f);
            Require(session.Data.Shots == 1 && session.Data.Hits == 1, "A target entering the flight path was not hit once.");

            session.BeginSession();
            Fire();
            await WaitForPhysics(0.08f);
            target.transform.position = outOfPath;
            await WaitForPhysics(0.40f);
            Require(session.Data.Shots == 1 && session.Data.Hits == 0, "A target leaving the flight path was hit, or the miss was miscounted.");

            target.transform.position = inPath;
            blocker.SetActive(true);
            var body = blocker.AddComponent<Rigidbody>();
            body.useGravity = false;
            Fire(speed: 200f);
            await WaitForPhysics(0.16f);
            Require(session.Data.Shots == 2 && session.Data.Hits == 0 && body.linearVelocity.x > 0f,
                "The thin blocker did not stop the shot and receive an impulse.");
            blocker.SetActive(false);

            Fire();
            await WaitForPhysics(0.08f);
            session.ResetSession();
            session.BeginSession();
            await WaitForPhysics(0.40f);
            Require(session.Data.Shots == 0 && target.isActiveAndEnabled, "An old projectile affected a new session's score.");
            session.EndSession();
            target.gameObject.SetActive(false);

            // Warm the shared renderer pool at the current rifle cadence before sampling.
            await Burst();
            var flight = Object.FindFirstObjectByType<WeaponProjectileFlight>(FindObjectsInactive.Include);
            int warmedVisuals = flight.transform.childCount;
            using var recorder = ProfilerRecorder.StartNew(ProfilerCategory.Scripts,
                "CQB.ProjectileFlight.FixedStep", 256);
            await Burst();
            Require(flight.transform.childCount == warmedVisuals, "Sustained fire grew the warmed renderer pool.");
            var samples = recorder.Valid ? recorder.ToArray() : Array.Empty<ProfilerRecorderSample>();
            return samples.Length == 0
                ? $"Projectile checks passed. Renderer pool stable at {warmedVisuals} objects."
                : $"Projectile checks passed. Renderer pool stable at {warmedVisuals} objects. " +
                  $"Editor fixed-step average {samples.Average(value => value.Value) / 1e6:F3} ms, " +
                  $"peak {samples.Max(value => value.Value) / 1e6:F3} ms ({samples.Length} samples).";
        }
        finally { Object.Destroy(fixture); }

        async Task Burst()
        {
            for (int i = 0; i < 14; i++)
            {
                Fire(24f, 60f);
                await WaitForPhysics(0.10f);
            }
            await WaitForPhysics(0.5f);
        }
    }

    private static GameObject Cube(Transform parent, string name, Vector3 position, Vector3 scale)
    {
        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = name;
        cube.transform.SetParent(parent);
        cube.transform.position = position;
        cube.transform.localScale = scale;
        return cube;
    }

    private static async Task WaitForPhysics(float seconds)
    {
        double until = Time.fixedTimeAsDouble + seconds;
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (Time.fixedTimeAsDouble < until)
        {
            if (DateTime.UtcNow >= deadline)
                throw new TimeoutException("Physics did not advance.");
            await Task.Delay(10);
        }
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
