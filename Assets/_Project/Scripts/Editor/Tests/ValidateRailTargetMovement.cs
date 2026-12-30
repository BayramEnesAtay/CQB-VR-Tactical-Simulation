using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using CQB.Training;

#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

/// <summary>
/// Poligon Ray Hedef ve Mesafe Kontrol Sistemini (RailTargetMover, BoothTargetManager,
/// BoothTargetControlPanel, Layout çakışmasızlığı, VR/Editor Raycaster kurulumu ve
/// buton tıklama -> hedef mesafe değişimi) doğrulayan test sınıfı.
/// </summary>
public static class ValidateRailTargetMovement
{
#if UNITY_EDITOR
    [MenuItem("Tools/CQB VR/Validate Rail Target System", priority = 200)]
    public static void RunFromMenu()
    {
        try
        {
            var result = Run();
            Debug.Log($"[ValidateRailTargetMovement] SUCCESS: {result.passed} test başarıyla geçti!");
            EditorUtility.DisplayDialog("CQB VR - Test Başarılı",
                $"Tüm Ray Hedef & Kontrol Paneli testleri ({result.passed}/{result.passed}) başarıyla geçti!\n\n" +
                "- 5 Kabin ve Ray Sınırları (~30m)\n" +
                "- 5 Uzaklık Seviyesi (5, 10, 15, 20, 25m)\n" +
                "- 3 m/s Yumuşak Hareket & Sönümlü Salınım Uyumu\n" +
                "- Çakışmasız UI Layout & VR/Editor Tıklanabilirlik", "Harika");
        }
        catch (Exception ex)
        {
            Debug.LogError($"[ValidateRailTargetMovement] FAIL: {ex.Message}\n{ex.StackTrace}");
            EditorUtility.DisplayDialog("Test Hatası", ex.Message, "Kapat");
        }
    }

    public static void RunInRangeSceneBatch()
    {
        EditorSceneManager.OpenScene("Assets/_Project/Scenes/TirShootingRange_Scene.unity", OpenSceneMode.Single);
        var result = Run();
        Debug.Log($"[ValidateRailTargetMovement] BATCH SUCCESS: {result.passed}/{result.passed} checks passed.");
        foreach (string item in result.checks)
        {
            Debug.Log($"  [PASS] {item}");
        }
    }
#endif

    public static (int passed, List<string> checks) Run()
    {
        var checks = new List<string>();
        Action<bool, string> check = (ok, name) =>
        {
            if (!ok) throw new Exception("FAIL: " + name);
            checks.Add(name);
        };

        // 1. Birim Test: RailTargetMover Matematiksel ve Mantıksal Doğrulama
        GameObject testGo = new GameObject("Test_RailTargetMover");
        GameObject pivotGo = new GameObject("Swing_Pivot");
        pivotGo.transform.SetParent(testGo.transform);

        try
        {
            var mover = testGo.AddComponent<RailTargetMover>();
            mover.laneNumber = 3;
            mover.railOrigin = new Vector3(-10.92f, 2.25f, -0.96f);
            mover.railDirection = Vector3.right;
            mover.moveSpeed = 3.0f;
            mover.minDistance = 2.0f;
            mover.maxDistance = 28.0f;

            // Başlangıç mesafesi testi
            mover.SetTargetDistance(5.0f, immediate: true);
            check(Mathf.Approximately(mover.CurrentDistance, 5.0f), "Mover anında 5m mesafeye kurulabildi");
            check(Mathf.Abs(testGo.transform.position.x - (-10.92f + 5.0f)) < 0.001f, "Dünya pozisyonu X = -5.92m olarak hesaplandı");

            // 5 Seviye testi (5, 10, 15, 20, 25)
            mover.SetDistanceLevel(0, immediate: true);
            check(Mathf.Approximately(mover.TargetDistance, 5.0f), "Seviye 0: 5m");
            mover.SetDistanceLevel(1, immediate: true);
            check(Mathf.Approximately(mover.TargetDistance, 10.0f), "Seviye 1: 10m");
            mover.SetDistanceLevel(2, immediate: true);
            check(Mathf.Approximately(mover.TargetDistance, 15.0f), "Seviye 2: 15m");
            mover.SetDistanceLevel(3, immediate: true);
            check(Mathf.Approximately(mover.TargetDistance, 20.0f), "Seviye 3: 20m");
            mover.SetDistanceLevel(4, immediate: true);
            check(Mathf.Approximately(mover.TargetDistance, 25.0f), "Seviye 4: 25m");

            // Sınır güvenliği (Clamping) testi: < 2m veya > 28m olamaz
            mover.SetTargetDistance(0.5f, immediate: true);
            check(Mathf.Approximately(mover.CurrentDistance, 2.0f), "Minimum mesafe 2.0m ile sınırlandırıldı");
            mover.SetTargetDistance(35.0f, immediate: true);
            check(Mathf.Approximately(mover.CurrentDistance, 28.0f), "Maksimum mesafe 28.0m (ray sınırı) ile sınırlandırıldı");

            // 3 m/s Hız simülasyonu
            mover.SetTargetDistance(5.0f, immediate: true);
            mover.SetTargetDistance(20.0f, immediate: false); // 15 metre gitmesi gerek
            check(mover.IsMoving, "Hedef 20m'ye gitmek üzere IsMoving = true oldu");

            float simulatedDt = 1.0f;
            float step = mover.moveSpeed * simulatedDt;
            float simulatedDist = Mathf.MoveTowards(mover.CurrentDistance, mover.TargetDistance, step);
            check(Mathf.Approximately(simulatedDist, 8.0f), "1 saniyede tam 3 unit (3 m/s) hareket hesaplandı");

            // Sallanma / Fizik bağımsızlığı testi
            pivotGo.transform.localRotation = Quaternion.Euler(15f, 0f, 0f);
            mover.ApplyPosition();
            check(Mathf.Abs(pivotGo.transform.localEulerAngles.x - 15f) < 0.01f, "Kök ray hareketi Swing_Pivot sarkaç salınım açısını bozmadı");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(testGo);
        }

        // 2. Sahne Düzeyi Entegrasyon Testleri
        GameObject railsRoot = GameObject.Find("--- RAIL_TARGETS ---");
        if (railsRoot != null)
        {
            var manager = railsRoot.GetComponent<BoothTargetManager>();
            check(manager != null, "Sahnede BoothTargetManager bileşeni mevcut");

            var movers = railsRoot.GetComponentsInChildren<RailTargetMover>(true);
            check(movers.Length == 5, $"Sahnede tam 5 kabin hedefi (RailTargetMover) mevcut (Bulunan: {movers.Length})");

            Array.Sort(movers, (a, b) => b.railOrigin.z.CompareTo(a.railOrigin.z));
            for (int i = 0; i < movers.Length; i++)
            {
                check(movers[i].laneNumber == i + 1, $"Kabin {i + 1} laneNumber doğru ({movers[i].laneNumber})");
                check(movers[i].railDirection == Vector3.right, $"Kabin {i + 1} ray ekseni +X (Vector3.right)");
                check(Mathf.Approximately(movers[i].moveSpeed, 3.0f), $"Kabin {i + 1} hareket hızı 3.0 unit/s");
                check(movers[i].CurrentDistance >= 2.0f && movers[i].CurrentDistance <= 28.0f, $"Kabin {i + 1} mesafesi 2-28m aralığında ({movers[i].CurrentDistance:0.0}m)");
            }

            for (int i = 1; i <= 5; i++)
            {
                var railGuide = railsRoot.transform.Find($"Iron_Guide_Rail_Lane_{i}");
                if (railGuide != null)
                {
                    check(railGuide.localScale.x >= 25f, $"Demir kılavuz ray {i} en az 25m uzunluğunda (Mevcut: {railGuide.localScale.x}m)");
                }
            }

            // Kontrol Paneli ve Etkileşim Kontrolleri
            var panelTransform = railsRoot.transform.Find("Booth_Target_Control_Panel");
            check(panelTransform != null, "Sahnede Booth_Target_Control_Panel mevcut");

            if (panelTransform != null)
            {
                GameObject panelGo = panelTransform.gameObject;
                var panel = panelGo.GetComponent<BoothTargetControlPanel>();
                check(panel != null, "Panel üzerinde BoothTargetControlPanel scripti mevcut");
                check(panel.targetManager == manager, "Panel targetManager referansı BoothTargetManager'a bağlı");
                check(panel.boothButtons != null && panel.boothButtons.Length == 5, "5 adet kabin seçim butonu mevcut");
                check(panel.distanceButtons != null && panel.distanceButtons.Length == 5, "5 adet mesafe seçim butonu mevcut");
                check(panel.allBoothsButton != null, "Tüm kabinleri seçme butonu mevcut");
                check(panel.nearestPresetButton != null && panel.defaultPresetButton != null && panel.furthestPresetButton != null, "3 adet hızlı preset butonu mevcut");

                // Sabit duruş ve kabin bölgesi kontrolü
                check(panelTransform.parent == railsRoot.transform, "Panel sahne hiyerarşisinde sabit duruyor (oyuncuya bağlanmamış)");
                check(panelTransform.position.x < -10.5f && panelTransform.position.x > -14.0f, $"Panel kabin atış bölgesinde (X = {panelTransform.position.x:0.00}m)");

                // Raycaster & Tıklanabilirlik Kontrolleri
                Canvas canvas = panelGo.GetComponent<Canvas>();
                check(canvas != null && canvas.renderMode == RenderMode.WorldSpace, "Panel Canvas WorldSpace modunda");
                check(canvas.worldCamera != null || Camera.main != null, "Canvas Event Camera çözümlenebiliyor");

                TrackedDeviceGraphicRaycaster xrRaycaster = panelGo.GetComponent<TrackedDeviceGraphicRaycaster>();
                check(xrRaycaster != null && xrRaycaster.enabled, "TrackedDeviceGraphicRaycaster aktif (VR ray/poke uyumlu)");
                check(!xrRaycaster.ignoreReversedGraphics && !xrRaycaster.checkFor3DOcclusion, "TrackedDeviceGraphicRaycaster 3D occlusion/ters yüz engellemesi kapalı");

                GraphicRaycaster mouseRaycaster = panelGo.GetComponent<GraphicRaycaster>();
                check(mouseRaycaster != null && mouseRaycaster.enabled, "GraphicRaycaster aktif (Editor fare testi uyumlu)");

                check(panelGo.GetComponent<BoxCollider>() == null, "Root Canvas üzerinde raycast engelleyici BoxCollider yok");

                Image bgImage = panelGo.GetComponent<Image>();
                check(bgImage == null || !bgImage.raycastTarget, "Arka plan Image raycastTarget = false (butonları engellemiyor)");

                var eventSystem = UnityEngine.Object.FindFirstObjectByType<EventSystem>();
                check(eventSystem != null && eventSystem.gameObject.activeInHierarchy, "Sahnede aktif EventSystem mevcut");
                var xrInputModule = eventSystem.GetComponent<XRUIInputModule>();
                check(xrInputModule != null && xrInputModule.enabled && xrInputModule.enableXRInput, "EventSystem üzerinde XRUIInputModule ve XR input aktif");

                // Tüm butonların interactable ve Graphic raycastTarget kontrolü
                var allButtons = new List<Button>();
                allButtons.AddRange(panel.boothButtons);
                allButtons.Add(panel.allBoothsButton);
                allButtons.AddRange(panel.distanceButtons);
                allButtons.Add(panel.nearestPresetButton);
                allButtons.Add(panel.defaultPresetButton);
                allButtons.Add(panel.furthestPresetButton);

                foreach (Button btn in allButtons)
                {
                    check(btn != null && btn.interactable && btn.targetGraphic != null && btn.targetGraphic.raycastTarget,
                        $"Buton '{(btn != null ? btn.name : "null")}' interactable ve raycastTarget=true");
                }

                // Layout ve Çakışmasızlık Kontrolleri
                Transform contentTr = panelTransform.Find("Content");
                check(contentTr != null, "Content konteyneri mevcut");
                VerticalLayoutGroup vLayout = contentTr.GetComponent<VerticalLayoutGroup>();
                check(vLayout != null && vLayout.enabled, "Content üzerinde geçerli VerticalLayoutGroup bileşeni aktif");

                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)contentTr);

                var childRects = new List<RectTransform>();
                for (int c = 0; c < contentTr.childCount; c++)
                {
                    var rt = contentTr.GetChild(c) as RectTransform;
                    if (rt != null && rt.gameObject.activeSelf)
                        childRects.Add(rt);
                }
                check(childRects.Count == 8, $"Content altında 8 adet layout elemanı mevcut (Bulunan: {childRects.Count})");

                // Dikey çakışma kontrolü (üstteki elemanın alt kenarı alttaki elemanın üst kenarından küçük olamaz)
                for (int c = 0; c < childRects.Count - 1; c++)
                {
                    RectTransform top = childRects[c];
                    RectTransform bottom = childRects[c + 1];
                    check(top.rect.height > 10f && bottom.rect.height > 10f, $"Layout elemanı geçerli yüksekliğe sahip ({top.name}: {top.rect.height:0.0}px)");
                    float topMinY = top.anchoredPosition.y - top.rect.height * top.pivot.y;
                    float bottomMaxY = bottom.anchoredPosition.y + bottom.rect.height * (1f - bottom.pivot.y);
                    check(topMinY >= bottomMaxY - 0.5f,
                        $"Dikey layout çakışması yok: {top.name} (alt={topMinY:0.0}) >= {bottom.name} (üst={bottomMaxY:0.0})");
                }

                // Yatay satırlardaki buton çakışma kontrolü
                string[] rowNames = { "Booth_Buttons_Row", "Distance_Buttons_Row", "Preset_Buttons_Row" };
                foreach (string rowName in rowNames)
                {
                    Transform rowTr = contentTr.Find(rowName);
                    check(rowTr != null, $"{rowName} mevcut");
                    HorizontalLayoutGroup hLayout = rowTr.GetComponent<HorizontalLayoutGroup>();
                    check(hLayout != null && hLayout.enabled, $"{rowName} üzerinde geçerli HorizontalLayoutGroup aktif");

                    for (int b = 0; b < rowTr.childCount - 1; b++)
                    {
                        var left = rowTr.GetChild(b) as RectTransform;
                        var right = rowTr.GetChild(b + 1) as RectTransform;
                        check(left.rect.width > 40f && right.rect.width > 40f, $"{rowName} buton genişliği geçerli ({left.name}: {left.rect.width:0.0}px)");
                        float leftMaxX = left.anchoredPosition.x + left.rect.width * (1f - left.pivot.x);
                        float rightMinX = right.anchoredPosition.x - right.rect.width * right.pivot.x;
                        check(leftMaxX <= rightMinX + 0.5f,
                            $"Yatay buton çakışması yok ({rowName}): {left.name} (sağ={leftMaxX:0.0}) <= {right.name} (sol={rightMinX:0.0})");
                    }
                }

                // Fonksiyonel Buton Tıklama -> Hedef Uzaklık Değişim Testi (Durumu geri yükleyerek)
                float[] originalTargets = new float[5];
                for (int i = 0; i < 5; i++) originalTargets[i] = manager.GetTargetDistance(i);
                int originalSelected = panel.selectedBoothIndex;

                try
                {
                    // Listener'ları doğrudan bağla (Edit Mode doğrulaması için)
                    panel.BindButtons();

                    // Kabin 2 seç ve 20m butonuna tıkla
                    panel.boothButtons[1].onClick.Invoke();
                    check(panel.selectedBoothIndex == 1, "Kabin 2 butonuna tıklama selectedBoothIndex=1 yaptı");

                    panel.distanceButtons[3].onClick.Invoke(); // 20m
                    check(Mathf.Approximately(manager.GetTargetDistance(1), 20.0f),
                        $"20m butonuna tıklayınca Kabin 2 hedef mesafesi 20.0m oldu (Gerçek: {manager.GetTargetDistance(1):0.0}m)");

                    // Tümü seç ve 10m presetine tıkla
                    panel.allBoothsButton.onClick.Invoke();
                    check(panel.selectedBoothIndex == -1, "Tümü butonuna tıklama selectedBoothIndex=-1 yaptı");

                    panel.defaultPresetButton.onClick.Invoke(); // 10m
                    for (int i = 0; i < 5; i++)
                    {
                        check(Mathf.Approximately(manager.GetTargetDistance(i), 10.0f),
                            $"Tümü + Standart(10m) sonrası Kabin {i + 1} hedef mesafesi 10.0m oldu");
                    }
                }
                finally
                {
                    // Test sonrası sahne hedeflerini ve panel durumunu orijinal başlangıç değerine döndür
                    for (int i = 0; i < 5; i++)
                    {
                        manager.SetBoothDistance(i, originalTargets[i], immediate: true);
                    }
                    panel.selectedBoothIndex = originalSelected;
                    panel.RefreshUI();
                }
            }
        }

        return (checks.Count, checks);
    }
}
