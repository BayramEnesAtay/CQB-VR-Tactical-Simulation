using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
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
            int gameplayShots = 0;
            void CountShot(ShotEvent shot) => gameplayShots++;
            WeaponProjectileFlight.GameplayShotLaunched += CountShot;
            try
            {
                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                    throw new InvalidOperationException("Graphics device required for visual audit.");
                await Task.Delay(1500);
                var actors = Object.FindObjectsByType<EnemyScenarioActor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                ReportCharacterCandidates();
                Report("Armed NPC", actors.First(a => a.gameObject.activeSelf).GetComponentsInChildren<Renderer>(true));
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
                var primary = actors.Single(a => a != optional);
                foreach (string view in new[] { "scene", "interior-combat", "character-preview" })
                {
                    if (view == "interior-combat")
                    {
                        Vector3 focus = primary.transform.position + Vector3.up * 1.35f;
                        probe.transform.position = InteriorCameraPosition(primary);
                        probe.transform.LookAt(focus);
                        var targetRoot = new GameObject("Render audit combat target");
                        targetRoot.transform.position = probe.transform.position;
                        targetRoot.AddComponent<Health>().Protect();
                        var aim = new GameObject("Aim point").transform;
                        aim.SetParent(targetRoot.transform, false);
                        var provider = targetRoot.AddComponent<SceneTargetProvider>();
                        provider.Configure(targetRoot.transform, aim);
                        foreach (var actor in actors)
                        {
                            Vector3 direction = Vector3.ProjectOnPlane(probe.transform.position - actor.transform.position, Vector3.up);
                            if (direction.sqrMagnitude > 0.01f) actor.transform.rotation = Quaternion.LookRotation(direction);
                            actor.GetComponent<EnemyPerception>().SetTargetProvider(provider);
                            actor.SetAutonomousEnabled(true);
                        }
                    }
                    if (view == "character-preview")
                    {
                        // Include the weapon renderers and stop gameplay while isolating both models.
                        const int previewLayer = 31;
                        optional.gameObject.SetActive(true);
                        foreach (var actor in actors)
                        {
                            actor.enabled = false;
                            actor.GetComponentInChildren<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
                            actor.GetComponent<EnemyAnimation>().Show("Aim");
                        }
                        var renderers = actors.SelectMany(a => a.GetComponentsInChildren<Renderer>()).ToArray();
                        var bounds = renderers[0].bounds;
                        foreach (var renderer in renderers)
                        {
                            renderer.gameObject.layer = previewLayer;
                            bounds.Encapsulate(renderer.bounds);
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
                        int shotsBefore = gameplayShots;
                        optional.gameObject.SetActive(enableSecond);
                        if (view == "interior-combat") await Task.Delay(1300);
                        if (view == "character-preview")
                        {
                            foreach (var actor in actors.Where(a => a.gameObject.activeInHierarchy))
                            {
                                var poses = actor.GetComponent<EnemyAnimation>();
                                poses.ResetPose();
                                poses.Show("Aim");
                            }
                        }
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
                        int engaging = actors.Count(a => a.gameObject.activeInHierarchy && a.CurrentAction == EnemyAction.Engage);
                        Debug.Log($"VISUAL view={view} samples={samples} active={(enableSecond ? 2 : 1)} characterBoundsInFrustum={visible} engaging={engaging} shots={gameplayShots - shotsBefore} submitMeanMs={cpuTotal/samples:F3} submitPeakMs={cpuPeak:F3} drawCalls={(draws.Valid ? (drawSum/(double)samples).ToString("F1") : "unavailable")} setPass={(passes.Valid ? (passSum/(double)samples).ToString("F1") : "unavailable")} triangles={(triangles.Valid ? (triangleSum/(double)samples).ToString("F1") : "unavailable")}");
                        RenderPipeline.SubmitRenderRequest(camera, request);
                        SavePreview(target, $"Logs/rescue-combat-{view}-{(enableSecond ? 2 : 1)}.png");
                    }
                }
                EditorApplication.Exit(0);
            }
            catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
            finally
            {
                WeaponProjectileFlight.GameplayShotLaunched -= CountShot;
                if (target) { target.Release(); Object.Destroy(target); }
                if (probe) Object.Destroy(probe);
            }
        }

        static Vector3 InteriorCameraPosition(EnemyScenarioActor actor)
        {
            Vector3 eye = actor.transform.position + Vector3.up * 1.6f;
            Vector3 markerDirection = Vector3.ProjectOnPlane(actor.marker.position - actor.transform.position, Vector3.up).normalized;
            var directions = new[] { markerDirection, Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
            foreach (float distance in new[] { 2.8f, 2f, 1.4f })
            foreach (var direction in directions)
            {
                if (!NavMesh.SamplePosition(actor.transform.position + direction * distance, out var floor, 0.4f, NavMesh.AllAreas)) continue;
                Vector3 candidate = floor.position + Vector3.up * 1.55f;
                if (Physics.CheckSphere(candidate, 0.12f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                if (!Physics.Linecast(candidate, eye, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    hit.collider.transform.IsChildOf(actor.transform)) return candidate;
            }
            return actor.marker.position + Vector3.up * 1.55f;
        }

        static void SavePreview(RenderTexture target, string path)
        {
            var previous = RenderTexture.active;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                Object.Destroy(image);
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
            ReportCharacterCandidates();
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

        static void ReportCharacterCandidates()
        {
            foreach (string name in new[] { "Dusman_TPose", "Bot_TPose" })
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Characters/Mixamo/{name}.fbx");
                if (!model) continue;
                Report("Candidate " + name, model.GetComponentsInChildren<Renderer>(true));
                var animator = model.GetComponentInChildren<Animator>(true);
                Debug.Log($"RENDER CANDIDATE {name} validHumanoid={(animator && animator.avatar && animator.avatar.isValid && animator.avatar.isHuman)}");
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
