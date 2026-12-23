using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using Unity.Profiling;
using Object = UnityEngine.Object;
using CQB.Rescue;

namespace CQB.Editor
{
    public static class AuditRescueRendering
    {
        const string Pending = "CQB.AuditRescueRendering.Cpu";
        const string VisualPending = "CQB.AuditRescueRendering.Visual";

        public static void RunVisual()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/RescueEquipment.unity");
            SessionState.SetBool(VisualPending, true);
            EditorApplication.EnterPlaymode();
        }

        public static void RunCpu()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/RescueEquipment.unity");
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Register()
        {
            EditorApplication.playModeStateChanged += mode =>
            {
                if (mode == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(VisualPending, false))
                {
                    SessionState.EraseBool(VisualPending);
                    EditorApplication.delayCall += MeasureVisual;
                    return;
                }
                if (mode != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
                SessionState.EraseBool(Pending);
                EditorApplication.delayCall += MeasureCpu;
            };
        }

        static async void MeasureVisual()
        {
            RenderTexture target = null;
            GameObject probe = null;
            try
            {
                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                    throw new InvalidOperationException("Graphics device required for visual audit.");
                await Task.Delay(1500);
                var actors = Object.FindObjectsByType<EnemyScenarioActor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                var optional = actors.Single(a => !a.gameObject.activeSelf);
                foreach (var actor in actors) actor.SetAutonomousEnabled(false);
                var source = Object.FindFirstObjectByType<Camera>();
                if (!source) throw new InvalidOperationException("No scene camera.");
                probe = new GameObject("Render audit camera");
                var camera = probe.AddComponent<Camera>();
                camera.CopyFrom(source);
                camera.enabled = false;
                camera.stereoTargetEye = StereoTargetEyeMask.None;
                probe.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
                camera.ResetProjectionMatrix();
                target = new RenderTexture(1280, 720, 24);
                target.Create();
                var request = new RenderPipeline.StandardRequest { destination = target };
                if (!RenderPipeline.SupportsRenderRequest(camera, request))
                    throw new InvalidOperationException("Render pipeline request unsupported.");
                Debug.Log($"VISUAL DEVICE {SystemInfo.graphicsDeviceType} {SystemInfo.graphicsDeviceName}, 1280x720 mono fixed camera");
                using var draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
                using var passes = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
                using var triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
                foreach (bool characterPreview in new[] { false, true })
                {
                    if (characterPreview)
                    {
                        // Isolate the character renderers for an editor-only visual cost comparison.
                        // The normal scene view above is unchanged and may exclude both characters.
                        const int previewLayer = 31;
                        optional.gameObject.SetActive(true);
                        var skins = actors.SelectMany(a => a.GetComponentsInChildren<SkinnedMeshRenderer>()).ToArray();
                        var bounds = skins[0].bounds;
                        foreach (var skin in skins)
                        {
                            skin.gameObject.layer = previewLayer;
                            bounds.Encapsulate(skin.bounds);
                        }
                        camera.cullingMask = 1 << previewLayer;
                        camera.clearFlags = CameraClearFlags.SolidColor;
                        camera.backgroundColor = Color.gray;
                        var direction = Vector3.Cross(actors[1].transform.position - actors[0].transform.position, Vector3.up).normalized;
                        if (direction.sqrMagnitude < 0.1f) direction = Vector3.back;
                        float distance = bounds.extents.magnitude / Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) + 1;
                        probe.transform.position = bounds.center + direction * distance;
                        probe.transform.LookAt(bounds.center);
                    }
                    foreach (bool enableSecond in new[] { false, true })
                    {
                        optional.gameObject.SetActive(enableSecond);
                        for (int i = 0; i < 12; i++)
                        {
                            RenderPipeline.SubmitRenderRequest(camera, request);
                            await Awaitable.NextFrameAsync();
                        }
                        long drawSum = 0, passSum = 0, triangleSum = 0;
                        double cpuTotal = 0, cpuPeak = 0;
                        const int samples = 60;
                        for (int i = 0; i < samples; i++)
                        {
                            var start = System.Diagnostics.Stopwatch.GetTimestamp();
                            RenderPipeline.SubmitRenderRequest(camera, request);
                            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                            cpuTotal += ms;
                            cpuPeak = Math.Max(cpuPeak, ms);
                            await Awaitable.NextFrameAsync();
                            if (draws.Valid) drawSum += draws.LastValue;
                            if (passes.Valid) passSum += passes.LastValue;
                            if (triangles.Valid) triangleSum += triangles.LastValue;
                        }
                        var frustum = GeometryUtility.CalculateFrustumPlanes(camera);
                        int visible = actors.Count(a => a.gameObject.activeInHierarchy &&
                            a.GetComponentsInChildren<Renderer>().Any(r => GeometryUtility.TestPlanesAABB(frustum, r.bounds)));
                        Debug.Log($"VISUAL view={(characterPreview ? "character-preview" : "scene")} samples={samples} active={(enableSecond ? 2 : 1)} characterBoundsInFrustum={visible} submitMeanMs={cpuTotal/samples:F3} submitPeakMs={cpuPeak:F3} drawCalls={(draws.Valid ? (drawSum/(double)samples).ToString("F1") : "unavailable")} setPass={(passes.Valid ? (passSum/(double)samples).ToString("F1") : "unavailable")} triangles={(triangles.Valid ? (triangleSum/(double)samples).ToString("F1") : "unavailable")}");
                    }
                }
                EditorApplication.Exit(0);
            }
            catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
            finally
            {
                if (target) { target.Release(); Object.Destroy(target); }
                if (probe) Object.Destroy(probe);
            }
        }

        static async void MeasureCpu()
        {
            var names = new[] { "PreLateUpdate.DirectorUpdateAnimationBegin", "PreLateUpdate.DirectorUpdateAnimationEnd",
                "FixedUpdate.PhysicsFixedUpdate", "PreUpdate.AIUpdate", "PreLateUpdate.AIUpdatePostScript",
                "Camera.Render", "RenderPipelineManager.DoRenderLoop_Internal" };
            var recorders = names.Select(Recorder.Get).ToArray();
            try
            {
                await Task.Delay(1500);
                foreach (var recorder in recorders) if (recorder.isValid) recorder.enabled = true;
                var totals = new long[names.Length];
                var peaks = new long[names.Length];
                var sampled = new int[names.Length];
                int frames = 0;
                var end = EditorApplication.timeSinceStartup + 4;
                while (EditorApplication.timeSinceStartup < end)
                {
                    await Awaitable.NextFrameAsync();
                    frames++;
                    for (int i = 0; i < recorders.Length; i++)
                    {
                        if (!recorders[i].isValid || recorders[i].sampleBlockCount == 0) continue;
                        long ns = recorders[i].elapsedNanoseconds;
                        totals[i] += ns;
                        peaks[i] = Math.Max(peaks[i], ns);
                        sampled[i]++;
                    }
                }
                for (int i = 0; i < names.Length; i++)
                    Debug.Log($"RENDER CPU {names[i]} frames={frames} sampled={sampled[i]} meanMs={totals[i]/1e6/Math.Max(1,sampled[i]):F6} peakMs={peaks[i]/1e6:F6}");
                Debug.Log("RENDER DEVICE " + SystemInfo.graphicsDeviceType);
                EditorApplication.Exit(0);
            }
            catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
            finally { foreach (var recorder in recorders) if (recorder.isValid) recorder.enabled = false; }
        }

        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/RescueEquipment.unity");
            foreach (var actor in Object.FindObjectsByType<EnemyScenarioActor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Report(actor.name, actor.GetComponentsInChildren<Renderer>(true));
            var hostage = Object.FindFirstObjectByType<HostageDecision>();
            Report("Hostage", hostage.GetComponentsInChildren<Renderer>(true));
            var renderers = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r => r.enabled).ToArray();
            Report("Active scene", renderers);
            var cameras = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None);
            var lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            Debug.Log($"RENDER SCENE cameras={cameras.Length} lights={lights.Length} realtimeShadowLights={lights.Count(l => l.shadows != LightShadows.None && l.lightmapBakeType != LightmapBakeType.Baked)}");
            foreach (var actor in Object.FindObjectsByType<EnemyScenarioActor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var animator = actor.GetComponentInChildren<Animator>(true);
                Debug.Log($"RENDER ANIM {actor.name}: culling={animator.cullingMode}, human={animator.isHuman}, rootMotion={animator.applyRootMotion}");
            }
        }

        static void Report(string label, Renderer[] renderers)
        {
            var meshes = new HashSet<Mesh>();
            var mats = new HashSet<Material>();
            var textures = new HashSet<Texture>();
            long triangles = 0;
            foreach (var renderer in renderers)
            {
                Mesh mesh = null;
                if (renderer is SkinnedMeshRenderer skin) mesh = skin.sharedMesh;
                else if (renderer.TryGetComponent<MeshFilter>(out var filter) && filter) mesh = filter.sharedMesh;
                if (mesh)
                {
                    meshes.Add(mesh);
                    for (int i = 0; i < mesh.subMeshCount; i++)
                        if (mesh.GetTopology(i) == MeshTopology.Triangles) triangles += (long)mesh.GetIndexCount(i) / 3;
                }
                foreach (var mat in renderer.sharedMaterials)
                {
                    if (!mat || !mats.Add(mat)) continue;
                    foreach (var property in mat.GetTexturePropertyNames())
                    {
                        var texture = mat.GetTexture(property);
                        if (texture) textures.Add(texture);
                    }
                }
            }
            Debug.Log($"RENDER AUDIT {label}: renderers={renderers.Length} uniqueMeshes={meshes.Count} triangles={triangles} materials={mats.Count} textures={textures.Count} editorTextureBytes={textures.Sum(t => Profiler.GetRuntimeMemorySizeLong(t))}");
            if (label == "Active scene") return;
            foreach (var mat in mats)
                Debug.Log($"RENDER MATERIAL {label}: {mat.name}, shader={mat.shader.name}, path={AssetDatabase.GetAssetPath(mat)}");
            foreach (var texture in textures)
            {
                var path = AssetDatabase.GetAssetPath(texture);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                var android = importer?.GetPlatformTextureSettings("Android");
                Debug.Log($"RENDER TEXTURE {label}: {texture.name}, {texture.width}x{texture.height}, {path}, Android={(android == null ? "embedded" : android.overridden + "/" + android.format + "/" + android.maxTextureSize)}");
            }
            foreach (var renderer in renderers.OfType<SkinnedMeshRenderer>())
                Debug.Log($"RENDER SKIN {label}: {renderer.name}, offscreen={renderer.updateWhenOffscreen}, bones={renderer.bones.Length}");
        }
    }
}
