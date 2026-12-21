using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using Object = UnityEngine.Object;
using CQB.Rescue;

namespace CQB.Editor
{
    public static class AuditRescueRendering
    {
        const string Pending = "CQB.AuditRescueRendering.Cpu";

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
                if (mode != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
                SessionState.EraseBool(Pending);
                EditorApplication.delayCall += MeasureCpu;
            };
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
