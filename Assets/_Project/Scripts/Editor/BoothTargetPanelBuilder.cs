#if UNITY_EDITOR
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using CQB.Training;

/// <summary>
/// Poligon kabinleri için ray hedef mesafelerini yöneten sabit VR kontrol panelini
/// Editor aşamasında oluşturan ve yapılandıran builder sınıfı.
/// Panel kabinlerin önünde sabit ve hareketsiz durur (dinamik takip yapmaz).
/// </summary>
public static class BoothTargetPanelBuilder
{
    public const string FontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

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

        var activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(activeScene);
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(activeScene);

        Debug.Log("[BoothTargetPanelBuilder] Booth Target Control Panel başarıyla oluşturuldu ve sahne kaydedildi!");
        EditorUtility.DisplayDialog("CQB VR", "Poligon Ray Hedef Kontrol Paneli başarıyla kabinlerin önüne yerleştirildi!", "Harika");
    }

    public static GameObject CreateOrUpdatePanel(Transform parent, BoothTargetManager manager)
    {
        // Panel konumu: Kabin 3 ve 4 arasındaki bölmenin önünde, oyuncunun kol mesafesinde ve tam karşısında
        // Oyuncu konumu: X ≈ -11.77, Z ≈ -0.96. Panel konumu: X = -10.75, Y = 1.35, Z = -0.40
        // Kabinlerin önünde sabit ve hareketsiz (dinamik takip yok)
        Vector3 panelPos = new Vector3(-10.75f, 1.35f, -0.40f);
        Quaternion panelRot = Quaternion.Euler(0f, -90f, 0f); // +X'e bakan oyuncunun tam yüzüne dönük

        Transform existing = parent.Find("Booth_Target_Control_Panel");
        if (existing != null)
            Object.DestroyImmediate(existing.gameObject);

        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);

        // 1. Root Canvas
        GameObject root = new GameObject("Booth_Target_Control_Panel", typeof(RectTransform));
        root.transform.SetParent(parent, false);
        root.transform.position = panelPos;
        root.transform.rotation = panelRot;
        root.transform.localScale = Vector3.one * 0.00085f; // ~0.85m genişlik, 0.66m yükseklik

        RectTransform rootRect = root.GetComponent<RectTransform>();
        rootRect.sizeDelta = new Vector2(1000, 780);

        Canvas canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = Camera.main;

        root.AddComponent<CanvasScaler>();
        root.AddComponent<UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster>();

        // Arka plan paneli
        Image bg = root.AddComponent<Image>();
        bg.color = new Color(0.035f, 0.055f, 0.08f, 0.96f);
        bg.raycastTarget = false;

        // BoxCollider (VR Ray interactor ve fizik teması için)
        BoxCollider boxCol = root.AddComponent<BoxCollider>();
        boxCol.size = new Vector3(1000, 780, 20f);

        // 2. Content Container
        GameObject content = new GameObject("Content", typeof(RectTransform));
        content.transform.SetParent(root.transform, false);
        RectTransform contentRect = content.GetComponent<RectTransform>();
        contentRect.anchorMin = Vector2.zero;
        contentRect.anchorMax = Vector2.one;
        contentRect.sizeDelta = new Vector2(-40, -40); // 20px padding

        VerticalLayoutGroup vLayout = content.AddComponent<VerticalLayoutGroup>();
        vLayout.spacing = 14;
        vLayout.childControlWidth = true;
        vLayout.childControlHeight = false;
        vLayout.childForceExpandWidth = true;
        vLayout.childForceExpandHeight = false;
        vLayout.padding = new RectOffset(20, 20, 20, 20);

        // Başlık
        TMP_Text title = CreateText("Title", content.transform, "POLIGON / RAY HEDEF KONTROLU", 34, new Color(0.3f, 0.85f, 0.95f), font);
        title.alignment = TextAlignmentOptions.Center;

        // Durum Metni
        TMP_Text status = CreateText("Status", content.transform, "HAZIR", 26, Color.white, font);
        status.alignment = TextAlignmentOptions.Center;

        // Detay Ekranı
        TMP_Text details = CreateText("Details", content.transform, "", 20, new Color(0.85f, 0.90f, 0.95f), font);
        details.alignment = TextAlignmentOptions.Left;
        details.rectTransform.sizeDelta = new Vector2(920, 150);

        // --- Kabin Seçim Satırı ---
        CreateText("Booths_Header", content.transform, "KABIN SECIMI:", 18, new Color(0.6f, 0.72f, 0.82f), font);

        GameObject boothRow = new GameObject("Booth_Buttons_Row", typeof(RectTransform));
        boothRow.transform.SetParent(content.transform, false);
        RectTransform boothRowRect = boothRow.GetComponent<RectTransform>();
        boothRowRect.sizeDelta = new Vector2(920, 65);
        HorizontalLayoutGroup boothHLayout = boothRow.AddComponent<HorizontalLayoutGroup>();
        boothHLayout.spacing = 10;
        boothHLayout.childControlWidth = true;
        boothHLayout.childControlHeight = true;
        boothHLayout.childForceExpandWidth = true;

        Button[] boothBtns = new Button[5];
        for (int i = 0; i < 5; i++)
        {
            boothBtns[i] = CreateButton($"Booth_{i + 1}_Btn", boothRow.transform, $"KABIN {i + 1}", new Color(0.12f, 0.18f, 0.25f), font);
        }
        Button allBtn = CreateButton("Booth_All_Btn", boothRow.transform, "TUMU", new Color(0.20f, 0.25f, 0.35f), font);

        // --- Mesafe Seçim Satırı (5m, 10m, 15m, 20m, 25m) ---
        CreateText("Distances_Header", content.transform, "MESAFE SEVIYESI (3 m/s HIZLA HAREKET):", 18, new Color(0.6f, 0.72f, 0.82f), font);

        GameObject distRow = new GameObject("Distance_Buttons_Row", typeof(RectTransform));
        distRow.transform.SetParent(content.transform, false);
        RectTransform distRowRect = distRow.GetComponent<RectTransform>();
        distRowRect.sizeDelta = new Vector2(920, 75);
        HorizontalLayoutGroup distHLayout = distRow.AddComponent<HorizontalLayoutGroup>();
        distHLayout.spacing = 10;
        distHLayout.childControlWidth = true;
        distHLayout.childControlHeight = true;
        distHLayout.childForceExpandWidth = true;

        Button[] distBtns = new Button[5];
        float[] distances = new float[] { 5f, 10f, 15f, 20f, 25f };
        for (int i = 0; i < 5; i++)
        {
            distBtns[i] = CreateButton($"Dist_{distances[i]:0}m_Btn", distRow.transform, $"{distances[i]:0}m", new Color(0.06f, 0.35f, 0.40f), font, 28);
        }

        // --- Hızlı Presetler ---
        GameObject presetRow = new GameObject("Preset_Buttons_Row", typeof(RectTransform));
        presetRow.transform.SetParent(content.transform, false);
        RectTransform presetRowRect = presetRow.GetComponent<RectTransform>();
        presetRowRect.sizeDelta = new Vector2(920, 50);
        HorizontalLayoutGroup presetHLayout = presetRow.AddComponent<HorizontalLayoutGroup>();
        presetHLayout.spacing = 10;
        presetHLayout.childControlWidth = true;
        presetHLayout.childControlHeight = true;
        presetHLayout.childForceExpandWidth = true;

        Button nearBtn = CreateButton("Preset_Near_Btn", presetRow.transform, "EN YAKIN (5m)", new Color(0.15f, 0.28f, 0.38f), font, 18);
        Button defBtn = CreateButton("Preset_Def_Btn", presetRow.transform, "STANDART (10m)", new Color(0.15f, 0.28f, 0.38f), font, 18);
        Button farBtn = CreateButton("Preset_Far_Btn", presetRow.transform, "EN UZAK (25m)", new Color(0.15f, 0.28f, 0.38f), font, 18);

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

        return root;
    }

    private static TMP_Text CreateText(string name, Transform parent, string content, float size, Color color, TMP_FontAsset font)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(920, size + 10);

        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.font = font;
        tmp.text = content;
        tmp.fontSize = size;
        tmp.color = color;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static Button CreateButton(string name, Transform parent, string label, Color color, TMP_FontAsset font, float fontSize = 22)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);

        Image img = go.AddComponent<Image>();
        img.color = color;

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = img;

        ColorBlock cb = btn.colors;
        cb.highlightedColor = new Color(0.18f, 0.65f, 0.78f, 1f);
        cb.pressedColor = new Color(0.04f, 0.40f, 0.48f, 1f);
        cb.disabledColor = new Color(0.25f, 0.28f, 0.32f, 1f);
        btn.colors = cb;

        GameObject labelGo = new GameObject("Label", typeof(RectTransform));
        labelGo.transform.SetParent(go.transform, false);
        RectTransform labelRect = labelGo.GetComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.sizeDelta = Vector2.zero;

        TextMeshProUGUI tmp = labelGo.AddComponent<TextMeshProUGUI>();
        tmp.font = font;
        tmp.text = label;
        tmp.fontSize = fontSize;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;

        return btn;
    }
}
#endif
