#if UNITY_EDITOR
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.UI;
using CQB.Training;

/// <summary>
/// Poligon kabinleri için ray hedef mesafelerini yöneten sabit VR kontrol panelini
/// Editor aşamasında oluşturan ve yapılandıran builder sınıfı.
/// Panel kabinlerin önünde sabit ve hareketsiz durur (dinamik takip yapmaz).
/// </summary>
public static class BoothTargetPanelBuilder
{
    public const string FontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";
    public static readonly Vector3 DefaultPanelPosition = new Vector3(-12.318f, 1.583f, -2.285f);
    public static readonly Quaternion DefaultPanelRotation = Quaternion.Euler(0f, 180f, 0f);

    [MenuItem("Tools/CQB VR/Build Booth Target Control Panel", priority = 110)]
    public static void BuildPanelFromMenu()
    {
        GameObject railsRoot = GameObject.Find("--- RAIL_TARGETS ---");
        if (railsRoot == null)
        {
            EditorUtility.DisplayDialog("Hata", "Sahnede '--- RAIL_TARGETS ---' objesi bulunamadı!", "Tamam");
            return;
        }

        BoothTargetManager manager = railsRoot.GetComponent<BoothTargetManager>();
        if (manager == null)
            manager = railsRoot.AddComponent<BoothTargetManager>();

        manager.RefreshTargets();
        CreateOrUpdatePanel(railsRoot.transform, manager);

        var activeScene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(activeScene);
        EditorSceneManager.SaveScene(activeScene);

        Debug.Log("[BoothTargetPanelBuilder] Booth Target Control Panel başarıyla oluşturuldu ve sahne kaydedildi!");
        EditorUtility.DisplayDialog("CQB VR", "Poligon Ray Hedef Kontrol Paneli başarıyla kabinlerin önüne yerleştirildi!", "Harika");
    }

    /// <summary>
    /// Batchmode ve otomasyonlar için diyalog göstermeden sahnedeki paneli temiz şekilde yeniden kurup kaydeder.
    /// </summary>
    public static void RebuildPanelInRangeSceneBatch()
    {
        const string scenePath = "Assets/_Project/Scenes/TirShootingRange_Scene.unity";
        Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

        GameObject railsRoot = GameObject.Find("--- RAIL_TARGETS ---");
        if (railsRoot == null)
            throw new System.InvalidOperationException("Sahnede '--- RAIL_TARGETS ---' objesi bulunamadi.");

        BoothTargetManager manager = railsRoot.GetComponent<BoothTargetManager>();
        if (manager == null)
            manager = railsRoot.AddComponent<BoothTargetManager>();

        manager.RefreshTargets();
        CreateOrUpdatePanel(railsRoot.transform, manager);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[BoothTargetPanelBuilder] Batch panel rebuild completed and scene saved.");
    }

    public static GameObject CreateOrUpdatePanel(Transform parent, BoothTargetManager manager)
    {
        // Panel konumu: Kabin 2 arka bölgesi (atış hattının arkasında, XR Origin'e dönük +Z yönü).
        // Sahnede daha önce konumlandırılmış bir panel varsa mevcut pozisyon/rotasyonu korunur;
        // yoksa varsayılan sabit pozisyon kullanılır (dinamik takip yapmaz).
        Vector3 panelPos = DefaultPanelPosition;
        Quaternion panelRot = DefaultPanelRotation;

        Transform existing = parent.Find("Booth_Target_Control_Panel");
        if (existing != null)
        {
            panelPos = existing.position;
            panelRot = existing.rotation;
            Object.DestroyImmediate(existing.gameObject);
        }

        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);

        // 1. Root Canvas (1.06m x 0.86m Dünya Boyutu - CQB_TrainingPanel ile uyumlu okunabilirlik)
        GameObject root = new GameObject("Booth_Target_Control_Panel", typeof(RectTransform));
        root.transform.SetParent(parent, false);
        root.transform.position = panelPos;
        root.transform.rotation = panelRot;
        root.transform.localScale = Vector3.one * 0.001f;

        RectTransform rootRect = root.GetComponent<RectTransform>();
        rootRect.anchorMin = new Vector2(0.5f, 0.5f);
        rootRect.anchorMax = new Vector2(0.5f, 0.5f);
        rootRect.pivot = new Vector2(0.5f, 0.5f);
        rootRect.sizeDelta = new Vector2(1060f, 860f);

        Canvas canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = ResolveEventCamera(parent.gameObject.scene);

        CanvasScaler scaler = root.AddComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 10f;

        // VR Kontrolcü (Ray & Poke) etkileşimi için gerçek TrackedDeviceGraphicRaycaster
        TrackedDeviceGraphicRaycaster xrRaycaster = root.AddComponent<TrackedDeviceGraphicRaycaster>();
        xrRaycaster.ignoreReversedGraphics = false;
        xrRaycaster.checkFor2DOcclusion = false;
        xrRaycaster.checkFor3DOcclusion = false;
        xrRaycaster.blockingMask = -1;
        xrRaycaster.raycastTriggerInteraction = QueryTriggerInteraction.Collide;

        // Editor Play Mode'da VR başlıksız fare tıklama testi için GraphicRaycaster
        // (XRI UIInputModule, TrackedDeviceEventData pozisyonunu (-1,-1) yaparak çakışmayı otomatik engeller)
        GraphicRaycaster mouseRaycaster = root.AddComponent<GraphicRaycaster>();
        mouseRaycaster.ignoreReversedGraphics = false;
        mouseRaycaster.blockingObjects = GraphicRaycaster.BlockingObjects.None;

        // Arka plan paneli (raycastTarget = false -> butonları asla engellemez; BoxCollider eklenmez)
        Image bg = root.AddComponent<Image>();
        bg.color = new Color(0.035f, 0.055f, 0.08f, 0.96f);
        bg.raycastTarget = false;

        // 2. Content Container
        GameObject content = new GameObject("Content", typeof(RectTransform));
        content.transform.SetParent(root.transform, false);
        RectTransform contentRect = content.GetComponent<RectTransform>();
        contentRect.anchorMin = Vector2.zero;
        contentRect.anchorMax = Vector2.one;
        contentRect.offsetMin = new Vector2(24f, 24f);
        contentRect.offsetMax = new Vector2(-24f, -24f);

        VerticalLayoutGroup vLayout = content.AddComponent<VerticalLayoutGroup>();
        vLayout.spacing = 12f;
        vLayout.childAlignment = TextAnchor.UpperCenter;
        vLayout.childControlWidth = true;
        vLayout.childControlHeight = true;
        vLayout.childForceExpandWidth = true;
        vLayout.childForceExpandHeight = false;
        vLayout.padding = new RectOffset(16, 16, 16, 16);

        // Başlık
        TMP_Text title = CreateText("Title", content.transform, "POLIGON / RAY HEDEF KONTROLU", 32f, 46f, new Color(0.3f, 0.85f, 0.95f), font, allowWrap: false);
        title.alignment = TextAlignmentOptions.Center;
        title.fontStyle = FontStyles.Bold;

        // Durum Metni
        TMP_Text status = CreateText("Status", content.transform, "HAZIR", 24f, 40f, Color.white, font, allowWrap: false);
        status.alignment = TextAlignmentOptions.Center;

        // Detay Ekranı (1 başlık + 5 kabin satırı = 6 satır, taşma ve çakışma olmaması için 190px yükseklik)
        TMP_Text details = CreateText("Details", content.transform, "", 19f, 190f, new Color(0.85f, 0.90f, 0.95f), font, allowWrap: true);
        details.alignment = TextAlignmentOptions.TopLeft;

        // --- Kabin Seçim Satırı ---
        TMP_Text boothsHeader = CreateText("Booths_Header", content.transform, "KABIN SECIMI:", 18f, 26f, new Color(0.6f, 0.72f, 0.82f), font, allowWrap: false);
        boothsHeader.alignment = TextAlignmentOptions.BottomLeft;

        GameObject boothRow = CreateButtonRow("Booth_Buttons_Row", content.transform, 68f, 10f);
        Button[] boothBtns = new Button[5];
        for (int i = 0; i < 5; i++)
        {
            boothBtns[i] = CreateButton($"Btn_KABIN_{i + 1}", boothRow.transform, $"KABIN {i + 1}", new Color(0.12f, 0.18f, 0.25f), font, 20f);
        }
        Button allBtn = CreateButton("Btn_TUMU", boothRow.transform, "TUMU", new Color(0.20f, 0.25f, 0.35f), font, 20f);

        // --- Mesafe Seçim Satırı (5m, 10m, 15m, 20m, 25m) ---
        TMP_Text distHeader = CreateText("Distances_Header", content.transform, "MESAFE SEVIYESI (3 m/s HIZLA HAREKET):", 18f, 26f, new Color(0.6f, 0.72f, 0.82f), font, allowWrap: false);
        distHeader.alignment = TextAlignmentOptions.BottomLeft;

        GameObject distRow = CreateButtonRow("Distance_Buttons_Row", content.transform, 76f, 10f);
        Button[] distBtns = new Button[5];
        float[] distances = new float[] { 5f, 10f, 15f, 20f, 25f };
        for (int i = 0; i < 5; i++)
        {
            distBtns[i] = CreateButton($"Btn_{distances[i]:0}m", distRow.transform, $"{distances[i]:0}m", new Color(0.06f, 0.35f, 0.40f), font, 26f);
        }

        // --- Hızlı Presetler ---
        GameObject presetRow = CreateButtonRow("Preset_Buttons_Row", content.transform, 58f, 12f);
        Button nearBtn = CreateButton("Btn_EN_YAKIN_(5m)", presetRow.transform, "EN YAKIN (5m)", new Color(0.15f, 0.28f, 0.38f), font, 19f);
        Button defBtn = CreateButton("Btn_STANDART_(10m)", presetRow.transform, "STANDART (10m)", new Color(0.15f, 0.28f, 0.38f), font, 19f);
        Button farBtn = CreateButton("Btn_EN_UZAK_(25m)", presetRow.transform, "EN UZAK (25m)", new Color(0.15f, 0.28f, 0.38f), font, 19f);

        // 3. Panel Scriptini Bağla
        BoothTargetControlPanel panelComp = root.AddComponent<BoothTargetControlPanel>();
        panelComp.targetManager = manager;
        panelComp.titleText = title;
        panelComp.statusText = status;
        panelComp.detailText = details;
        panelComp.boothButtons = boothBtns;
        panelComp.allBoothsButton = allBtn;
        panelComp.distanceButtons = distBtns;
        panelComp.nearestPresetButton = nearBtn;
        panelComp.defaultPresetButton = defBtn;
        panelComp.furthestPresetButton = farBtn;

        panelComp.selectedBoothIndex = 2; // Kabin 3 varsayılan
        panelComp.RefreshUI();

        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
        LayoutRebuilder.ForceRebuildLayoutImmediate(rootRect);

        return root;
    }

    private static Camera ResolveEventCamera(Scene scene)
    {
        if (Camera.main != null)
            return Camera.main;

        foreach (Camera cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (cam.gameObject.scene == scene && cam.CompareTag("MainCamera"))
                return cam;
        }

        return Object.FindFirstObjectByType<Camera>();
    }

    private static GameObject CreateButtonRow(string name, Transform parent, float height, float spacing)
    {
        GameObject row = new GameObject(name, typeof(RectTransform));
        row.transform.SetParent(parent, false);

        RectTransform rowRect = row.GetComponent<RectTransform>();
        rowRect.sizeDelta = new Vector2(980f, height);

        LayoutElement le = row.AddComponent<LayoutElement>();
        le.minHeight = height;
        le.preferredHeight = height;
        le.flexibleHeight = 0f;

        HorizontalLayoutGroup hLayout = row.AddComponent<HorizontalLayoutGroup>();
        hLayout.spacing = spacing;
        hLayout.childAlignment = TextAnchor.MiddleCenter;
        hLayout.childControlWidth = true;
        hLayout.childControlHeight = true;
        hLayout.childForceExpandWidth = true;
        hLayout.childForceExpandHeight = true;

        return row;
    }

    private static TMP_Text CreateText(string name, Transform parent, string content, float fontSize, float height, Color color, TMP_FontAsset font, bool allowWrap)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(980f, height);

        LayoutElement le = go.AddComponent<LayoutElement>();
        le.minHeight = height;
        le.preferredHeight = height;
        le.flexibleHeight = 0f;

        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.font = font;
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = Mathf.Max(12f, fontSize * 0.6f);
        tmp.fontSizeMax = fontSize;
        tmp.textWrappingMode = allowWrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Ellipsis;
        tmp.color = color;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static Button CreateButton(string name, Transform parent, string label, Color color, TMP_FontAsset font, float fontSize = 20f)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);

        LayoutElement le = go.AddComponent<LayoutElement>();
        le.minWidth = 80f;
        le.flexibleWidth = 1f;
        le.flexibleHeight = 1f;

        Image img = go.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = true;

        Button btn = go.AddComponent<Button>();
        btn.interactable = true;
        btn.targetGraphic = img;

        ColorBlock cb = btn.colors;
        cb.highlightedColor = new Color(0.18f, 0.65f, 0.78f, 1f);
        cb.pressedColor = new Color(0.04f, 0.40f, 0.48f, 1f);
        cb.selectedColor = new Color(0.18f, 0.65f, 0.78f, 1f);
        cb.disabledColor = new Color(0.25f, 0.28f, 0.32f, 1f);
        btn.colors = cb;

        GameObject labelGo = new GameObject("Label", typeof(RectTransform));
        labelGo.transform.SetParent(go.transform, false);
        RectTransform labelRect = labelGo.GetComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(6f, 4f);
        labelRect.offsetMax = new Vector2(-6f, -4f);

        TextMeshProUGUI tmp = labelGo.AddComponent<TextMeshProUGUI>();
        tmp.font = font;
        tmp.text = label;
        tmp.fontSize = fontSize;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 12f;
        tmp.fontSizeMax = fontSize;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Ellipsis;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;

        return btn;
    }
}
#endif
