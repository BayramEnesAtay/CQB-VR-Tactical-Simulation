#if UNITY_EDITOR
using System;
using System.IO;
using FloorPlan3D;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public class FloorPlanImporterWindow : EditorWindow
{
    private const string FloorPlansDir = "Assets/_Project/FloorPlans";
    private const string PrimaryXrPrefabPath = "Assets/VRTemplateAssets/Prefabs/Setup/Complete XR Origin Set Up Variant.prefab";
    private const string FallbackXrPrefabPath = "Assets/Samples/XR Interaction Toolkit/3.3.1/Starter Assets/Prefabs/XR Origin (XR Rig).prefab";

    private enum WallStyle
    {
        BetonPanel,
        TaktikselSiva
    }

    private TextAsset _selectedJson;
    private FloorPlanScene _parsedPreview;
    private float _minDoorWidth;
    private string _parseError;

    private WallStyle _wallStyle = WallStyle.BetonPanel;
    private Material _customFloorMaterial;
    private float _wallTileMeters = 2.4f;
    private float _floorTileMeters = 2.0f;
    private bool _combineWallMeshes = true;
    private bool _generateColliders = true;
    private bool _setStaticFlags = true;
    private Vector2 _scroll;

    [MenuItem("CQB/Kat Planı İçe Aktar (JSON -> 3D)")]
    public static void OpenWindow()
    {
        var win = GetWindow<FloorPlanImporterWindow>("Kat Planı İçe Aktar");
        win.minSize = new Vector2(420, 520);
        win.Show();
    }

    private void OnEnable()
    {
        if (_customFloorMaterial == null)
            _customFloorMaterial = AssetDatabase.LoadAssetAtPath<Material>(FloorPlanMaterialSetup.FloorConcreteMatPath);
    }

    private void OnGUI()
    {
        _scroll = EditorGUILayout.BeginScrollView(_scroll);

        EditorGUILayout.LabelField("FloorPlan -> Unity 3D İçe Aktarıcı", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Masaüstü uygulamasından üretilen *_unity.json dosyasını aşağıdaki alana sürükleyip bırakın " +
            "(Windows Explorer'dan veya Unity Project penceresinden). Tek tıkla aktif sahneye veya yeni bir senaryo sahnesine inşa edilir.",
            MessageType.None
        );

        EditorGUILayout.Space(8);
        DrawDropZone();

        EditorGUILayout.Space(6);
        EditorGUILayout.BeginHorizontal();
        TextAsset manualJson = (TextAsset)EditorGUILayout.ObjectField("JSON Varlığı", _selectedJson, typeof(TextAsset), false);
        if (manualJson != _selectedJson)
            SetJsonAsset(manualJson);
        if (GUILayout.Button("Bilgisayardan Seç...", GUILayout.Width(145)))
            PickExternalJson();
        EditorGUILayout.EndHorizontal();

        if (!string.IsNullOrEmpty(_parseError))
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.HelpBox(_parseError, MessageType.Error);
        }
        else if (_parsedPreview != null)
        {
            EditorGUILayout.Space(6);
            DrawPreviewCard();
        }

        EditorGUILayout.Space(12);
        EditorGUILayout.LabelField("Taktiksel Görünüm & Materyal", EditorStyles.boldLabel);
        _wallStyle = (WallStyle)EditorGUILayout.EnumPopup("Duvar Stili", _wallStyle);
        _customFloorMaterial = (Material)EditorGUILayout.ObjectField("Zemin Materyali", _customFloorMaterial, typeof(Material), false);
        _wallTileMeters = EditorGUILayout.Slider("Duvar Doku Ölçeği (m)", _wallTileMeters, 0.5f, 6.0f);
        _floorTileMeters = EditorGUILayout.Slider("Zemin Doku Ölçeği (m)", _floorTileMeters, 0.5f, 6.0f);

        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("VR Optimizasyonu", EditorStyles.boldLabel);
        _combineWallMeshes = EditorGUILayout.Toggle("Duvar Mesh'lerini Birleştir", _combineWallMeshes);
        _generateColliders = EditorGUILayout.Toggle("Collider Oluştur", _generateColliders);
        _setStaticFlags = EditorGUILayout.Toggle("Static Flags Ata", _setStaticFlags);

        EditorGUILayout.Space(14);
        bool canBuild = _selectedJson != null && _parsedPreview != null && string.IsNullOrEmpty(_parseError);

        using (new EditorGUI.DisabledScope(!canBuild))
        {
            GUI.backgroundColor = new Color(0.28f, 0.78f, 0.42f);
            if (GUILayout.Button("🧱 Aktif Sahneye İnşa Et", GUILayout.Height(38)))
                BuildIntoActiveScene();

            EditorGUILayout.Space(4);
            GUI.backgroundColor = new Color(0.32f, 0.62f, 0.90f);
            if (GUILayout.Button("🎯 Yeni Senaryo Sahnesi Oluştur", GUILayout.Height(34)))
                BuildNewScenarioScene();
            GUI.backgroundColor = Color.white;
        }

        EditorGUILayout.EndScrollView();
    }

    private void DrawDropZone()
    {
        Rect dropRect = GUILayoutUtility.GetRect(0f, 88f, GUILayout.ExpandWidth(true));
        GUI.Box(dropRect, GUIContent.none, EditorStyles.helpBox);

        GUIStyle labelStyle = new GUIStyle(EditorStyles.centeredGreyMiniLabel)
        {
            fontSize = 12,
            wordWrap = true,
            alignment = TextAnchor.MiddleCenter
        };

        string label = _selectedJson != null
            ? $"Seçili: {_selectedJson.name}.json\n(Değiştirmek için yeni *_unity.json dosyasını buraya bırakın)"
            : "*_unity.json dosyasını buraya sürükleyip bırakın";
        GUI.Label(dropRect, label, labelStyle);

        Event evt = Event.current;
        if (!dropRect.Contains(evt.mousePosition)) return;

        if (evt.type == EventType.DragUpdated || evt.type == EventType.DragPerform)
        {
            bool hasJson = false;
            foreach (UnityEngine.Object obj in DragAndDrop.objectReferences)
            {
                if (obj is TextAsset) { hasJson = true; break; }
            }
            if (!hasJson)
            {
                foreach (string path in DragAndDrop.paths)
                {
                    if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) { hasJson = true; break; }
                }
            }

            DragAndDrop.visualMode = hasJson ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
            if (hasJson && evt.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                foreach (UnityEngine.Object obj in DragAndDrop.objectReferences)
                {
                    if (obj is TextAsset ta)
                    {
                        SetJsonAsset(ta);
                        evt.Use();
                        return;
                    }
                }
                foreach (string path in DragAndDrop.paths)
                {
                    if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                    {
                        ImportExternalJson(path);
                        evt.Use();
                        return;
                    }
                }
            }
            evt.Use();
        }
    }

    private void DrawPreviewCard()
    {
        float sizeX = _parsedPreview.bounds != null && _parsedPreview.bounds.size != null ? _parsedPreview.bounds.size.x : 0f;
        float sizeZ = _parsedPreview.bounds != null && _parsedPreview.bounds.size != null ? _parsedPreview.bounds.size.z : 0f;
        int walls = _parsedPreview.walls != null ? _parsedPreview.walls.Length : 0;
        int doors = 0;
        int windows = 0;
        if (_parsedPreview.openings != null)
        {
            foreach (Opening op in _parsedPreview.openings)
            {
                if (op == null) continue;
                if (op.kind == "door") doors++;
                else if (op.kind == "window") windows++;
            }
        }
        int rooms = _parsedPreview.rooms != null ? _parsedPreview.rooms.Length : 0;
        string srcName = _parsedPreview.source != null ? _parsedPreview.source.imageName : "Bilinmiyor";

        EditorGUILayout.HelpBox(
            $"Kaynak Plan: {srcName}\n" +
            $"Fiziksel Boyut: {sizeX:F2} m × {sizeZ:F2} m\n" +
            $"Duvar: {walls}  |  Kapı: {doors}  |  Pencere: {windows}  |  Oda: {rooms}\n" +
            $"En Dar Kapı: {(_minDoorWidth > 0f ? _minDoorWidth.ToString("F2") + " m" : "—")}",
            MessageType.Info
        );

        if (_minDoorWidth > 0f && _minDoorWidth < 0.70f)
        {
            EditorGUILayout.HelpBox(
                $"Uyarı: En dar kapı {_minDoorWidth:F2} m. VR yürüyüşü için masaüstü uygulamasında plan uzun kenarını artırıp yeniden dışa aktarmanız önerilir.",
                MessageType.Warning
            );
        }
    }

    private void PickExternalJson()
    {
        string defaultDir = Path.Combine(Directory.GetCurrentDirectory(), "Floorplan-App", "outputs");
        if (!Directory.Exists(defaultDir))
            defaultDir = Directory.GetCurrentDirectory();

        string picked = EditorUtility.OpenFilePanel("Kat Planı JSON Seç (*_unity.json)", defaultDir, "json");
        if (!string.IsNullOrEmpty(picked))
            ImportExternalJson(picked);
    }

    private void ImportExternalJson(string externalPath)
    {
        try
        {
            string fullSrc = Path.GetFullPath(externalPath);
            if (!File.Exists(fullSrc))
            {
                _parseError = "Dosya bulunamadı: " + fullSrc;
                Repaint();
                return;
            }

            string rawJson = File.ReadAllText(fullSrc);
            if (!TryValidateFloorPlanJson(rawJson, out _, out string validationError))
            {
                _parseError = validationError;
                Repaint();
                return;
            }

            string fullDstDir = Path.GetFullPath(FloorPlansDir)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string dstDirWithSep = fullDstDir + Path.DirectorySeparatorChar;
            bool isAlreadyInDestination = fullSrc.StartsWith(dstDirWithSep, StringComparison.OrdinalIgnoreCase);

            string assetPath;
            if (isAlreadyInDestination)
            {
                string relativePath = fullSrc.Substring(dstDirWithSep.Length).Replace('\\', '/');
                assetPath = FloorPlansDir + "/" + relativePath;
            }
            else
            {
                Directory.CreateDirectory(FloorPlansDir);
                string fileName = Path.GetFileName(fullSrc);
                string candidateAssetPath = FloorPlansDir + "/" + fileName;
                assetPath = AssetDatabase.GenerateUniqueAssetPath(candidateAssetPath);
                string fullDst = Path.GetFullPath(assetPath);

                File.Copy(fullSrc, fullDst, false);
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            }

            TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(assetPath);
            if (asset == null && isAlreadyInDestination)
            {
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
                asset = AssetDatabase.LoadAssetAtPath<TextAsset>(assetPath);
            }
            if (asset == null)
            {
                _parseError = "JSON dosyası TextAsset olarak yüklenemedi: " + assetPath;
                Repaint();
                return;
            }
            SetJsonAsset(asset);
        }
        catch (Exception ex)
        {
            _parseError = "JSON içe aktarma hatası: " + ex.Message;
            Repaint();
        }
    }

    private static bool TryValidateFloorPlanJson(string jsonText, out FloorPlanScene scene, out string error)
    {
        scene = null;
        error = null;

        if (string.IsNullOrWhiteSpace(jsonText))
        {
            error = "JSON dosyası boş.";
            return false;
        }

        try
        {
            scene = JsonUtility.FromJson<FloorPlanScene>(jsonText);
        }
        catch (Exception ex)
        {
            error = "JSON ayrıştırılamadı: " + ex.Message;
            return false;
        }

        if (scene == null || scene.walls == null)
        {
            scene = null;
            error = "Bu JSON geçerli bir FloorPlanScene yapısı içermiyor.";
            return false;
        }

        return true;
    }

    private void SetJsonAsset(TextAsset asset)
    {
        _selectedJson = asset;
        _parsedPreview = null;
        _minDoorWidth = 0f;
        _parseError = null;

        if (asset == null) return;
        if (!TryValidateFloorPlanJson(asset.text, out FloorPlanScene scene, out string error))
        {
            _parseError = error;
            Repaint();
            return;
        }

        _parsedPreview = scene;
        float minW = float.MaxValue;
        if (scene.openings != null)
        {
            foreach (Opening op in scene.openings)
            {
                if (op != null && op.kind == "door" && op.width > 0f && op.width < minW)
                    minW = op.width;
            }
        }
        _minDoorWidth = minW < float.MaxValue ? minW : 0f;
        Repaint();
    }

    private void ApplySettingsToGenerator(FloorPlanGenerator gen)
    {
        FloorPlanMaterialSetup.EnsureTacticalMaterials();
        string wallPath = _wallStyle == WallStyle.BetonPanel
            ? FloorPlanMaterialSetup.WallConcreteMatPath
            : FloorPlanMaterialSetup.WallPlasterMatPath;

        gen.sceneJson = _selectedJson;
        gen.wallMaterial = AssetDatabase.LoadAssetAtPath<Material>(wallPath);
        gen.railingMaterial = AssetDatabase.LoadAssetAtPath<Material>(FloorPlanMaterialSetup.RailingSteelMatPath);
        gen.floorMaterial = _customFloorMaterial != null
            ? _customFloorMaterial
            : AssetDatabase.LoadAssetAtPath<Material>(FloorPlanMaterialSetup.FloorConcreteMatPath);
        gen.wallTileSizeMeters = _wallTileMeters;
        gen.floorTileSizeMeters = _floorTileMeters;
        gen.combineWallMeshes = _combineWallMeshes;
        gen.generateColliders = _generateColliders;
        gen.setStaticFlags = _setStaticFlags;
    }

    private void BuildIntoActiveScene()
    {
        GameObject root = GameObject.Find("FloorPlan_Root");
        if (root == null)
        {
            root = new GameObject("FloorPlan_Root");
            Undo.RegisterCreatedObjectUndo(root, "Create FloorPlan_Root");
        }

        FloorPlanGenerator gen = root.GetComponent<FloorPlanGenerator>();
        if (gen == null)
            gen = Undo.AddComponent<FloorPlanGenerator>(root);

        ApplySettingsToGenerator(gen);
        gen.BuildScene();
        Selection.activeGameObject = root;
        if (SceneView.lastActiveSceneView != null)
            SceneView.lastActiveSceneView.FrameSelected();
    }

    private void BuildNewScenarioScene()
    {
        string defaultName = Path.GetFileNameWithoutExtension(_selectedJson.name) + "_Scene";
        string savePath = EditorUtility.SaveFilePanelInProject(
            "Yeni Senaryo Sahnesini Kaydet",
            defaultName,
            "unity",
            "Kaydedilecek sahne konumunu seçin",
            "Assets/_Project/Scenes"
        );
        if (string.IsNullOrEmpty(savePath)) return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        ApplyTacticalLighting();

        GameObject root = new GameObject("FloorPlan_Root");
        FloorPlanGenerator gen = root.AddComponent<FloorPlanGenerator>();
        ApplySettingsToGenerator(gen);
        gen.BuildScene();
        Physics.SyncTransforms();

        Vector3 spawnPos = FindSpawnPoint(gen.lastLoadedScene);
        GameObject xrPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrimaryXrPrefabPath);
        if (xrPrefab == null)
            xrPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FallbackXrPrefabPath);
        if (xrPrefab != null)
        {
            GameObject defaultCam = GameObject.Find("Main Camera");
            GameObject xrInstance = (GameObject)PrefabUtility.InstantiatePrefab(xrPrefab, scene);
            xrInstance.transform.position = spawnPos;
            if (xrInstance.GetComponentsInChildren<Camera>(true).Length > 0 && defaultCam != null)
                UnityEngine.Object.DestroyImmediate(defaultCam);
        }

        EditorSceneManager.SaveScene(scene, savePath);
        Selection.activeGameObject = root;
        if (SceneView.lastActiveSceneView != null)
            SceneView.lastActiveSceneView.FrameSelected();
    }

    private static void ApplyTacticalLighting()
    {
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.58f, 0.62f, 0.68f);
        RenderSettings.ambientEquatorColor = new Color(0.42f, 0.43f, 0.45f);
        RenderSettings.ambientGroundColor = new Color(0.24f, 0.23f, 0.22f);

        Light sun = RenderSettings.sun;
        if (sun == null)
        {
            GameObject lightGo = GameObject.Find("Directional Light");
            if (lightGo != null) sun = lightGo.GetComponent<Light>();
        }
        if (sun != null)
        {
            sun.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
            sun.intensity = 1.15f;
            sun.color = new Color(1.0f, 0.97f, 0.92f);
            sun.shadows = LightShadows.Soft;
        }
    }

    private static Vector3 FindSpawnPoint(FloorPlanScene scene)
    {
        if (scene != null && scene.rooms != null)
        {
            Room best = null;
            foreach (Room r in scene.rooms)
            {
                if (r == null || r.center == null) continue;
                if (r.classId == 1 || string.Equals(r.className, "Outdoor", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (best == null || r.area > best.area)
                    best = r;
            }
            if (best != null)
                return new Vector3(best.center.x, 0.05f, best.center.z);
        }
        return new Vector3(0f, 0.05f, 0f);
    }
}
#endif
