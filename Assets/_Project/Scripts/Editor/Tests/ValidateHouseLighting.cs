using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.AI;
using CQB.Rescue;
using Object = UnityEngine.Object;

namespace CQB.Editor
{
    public static class ValidateHouseLighting
    {
        static string directory;
        static string scenePath;
        static double deadline;
        const string Pending = "CQB.ValidateHouseLighting";
        const string Current = "Assets/_Project/Scenes/RescueEquipment.unity";

        [InitializeOnLoadMethod]
        static void Resume()
        {
            directory = SessionState.GetString(Pending, "");
            if (string.IsNullOrEmpty(directory)) return;
            scenePath = directory == Current ? Current : directory + "/LightingTest.unity";
            Register();
        }

        public static void BakeCurrent()
        {
            try
            {
                directory = scenePath = Current;
                var scene = EditorSceneManager.OpenScene(Current);
                RescueHouseLighting.Configure(Object.FindFirstObjectByType<FloorPlanGenerator>());
                RescueHouseLighting.SetLightingSettings();
                SessionState.SetString(Pending, directory);
                Register();
                if (!Lightmapping.BakeAsync()) throw new Exception("BakeAsync rejected");
                Debug.Log("LIGHTING current scene bake started");
            }
            catch (Exception error) { Finish(error); }
        }

        static void Register()
        {
            deadline = EditorApplication.timeSinceStartup + 300;
            Lightmapping.bakeCompleted += Complete;
            EditorApplication.update += Watch;
        }

        public static void Run()
        {
            try
            {
                var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/RescueEquipment.unity");
                directory = "Assets/_Project/Scenes/LightTest_" + Guid.NewGuid().ToString("N");
                AssetDatabase.CreateFolder("Assets/_Project/Scenes", System.IO.Path.GetFileName(directory));
                scenePath = directory + "/LightingTest.unity";
                if (!EditorSceneManager.SaveScene(scene, scenePath, true)) throw new Exception("Test scene copy failed");
                scene = EditorSceneManager.OpenScene(scenePath);
                var generator = Object.FindFirstObjectByType<FloorPlanGenerator>();
                Capture("before");
                RescueHouseLighting.Configure(generator);
                RescueHouseLighting.SetLightingSettings();
                if (!EditorSceneManager.SaveScene(scene)) throw new Exception("Lighting scene save failed");
                SessionState.SetString(Pending, directory);
                Register();
                if (!Lightmapping.BakeAsync()) throw new Exception("BakeAsync rejected");
                Debug.Log("LIGHTING bake started");
            }
            catch (Exception error) { Finish(error); }
        }

        static void Watch()
        {
            if (!Lightmapping.isRunning && Lightmapping.lightingDataAsset && LightmapSettings.lightmaps.Length > 0)
            {
                Complete();
                return;
            }
            if (EditorApplication.timeSinceStartup > deadline)
            {
                Lightmapping.Cancel();
                Finish(new TimeoutException("Lighting bake"));
            }
        }

        static void Complete()
        {
            EditorApplication.update -= Watch;
            Lightmapping.bakeCompleted -= Complete;
            EditorApplication.delayCall += () =>
            {
                try
                {
                    EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
                    EditorSceneManager.OpenScene(scenePath);
                    var maps = LightmapSettings.lightmaps;
                    var probes = LightmapSettings.lightProbes;
                    var floor = Object.FindFirstObjectByType<FloorPlanGenerator>();
                    if (maps.Length == 0 || !probes || probes.count == 0)
                        throw new Exception("Missing saved baked lighting");
                    foreach (var renderer in floor.GetComponentsInChildren<MeshRenderer>())
                        if (renderer.lightmapIndex < 0 || renderer.lightmapIndex >= maps.Length)
                            throw new Exception("Missing renderer lightmap " + renderer.name);
                    Debug.Log($"LIGHTING PASS saved and reopened maps={maps.Length} probes={probes.count} size={maps[0].lightmapColor.width}");
                    Capture("after");
                    Finish(null);
                }
                catch (Exception error) { Finish(error); }
            };
        }

        static void Finish(Exception error)
        {
            SessionState.EraseString(Pending);
            Lightmapping.bakeCompleted -= Complete;
            EditorApplication.update -= Watch;
            if (error != null) Debug.LogException(error);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (!string.IsNullOrEmpty(directory) && directory != Current && AssetDatabase.IsValidFolder(directory))
                AssetDatabase.DeleteAsset(directory);
            EditorApplication.Exit(error == null ? 0 : 1);
        }

        static void Capture(string label)
        {
            var actor = Object.FindFirstObjectByType<EnemyScenarioActor>();
            var camera = new GameObject("Lighting comparison").AddComponent<Camera>();
            camera.enabled = false;
            camera.fieldOfView = 65f;
            var target = new RenderTexture(960, 540, 24);
            var request = new RenderPipeline.StandardRequest { destination = target };
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                Vector3 eye = actor.transform.position + Vector3.up * 1.45f;
                var direction = Vector3.ProjectOnPlane(actor.marker.position - actor.transform.position, Vector3.up).normalized;
                camera.transform.position = actor.transform.position + direction * 1.6f + Vector3.up * 1.55f;
                camera.transform.LookAt(eye);
                RenderPipeline.SubmitRenderRequest(camera, request);
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();
                System.IO.File.WriteAllBytes("Logs/room-lighting-" + label + ".png", image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(image);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(camera.gameObject);
            }
        }
    }
}
