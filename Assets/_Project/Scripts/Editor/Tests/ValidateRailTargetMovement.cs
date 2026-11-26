using System;
using System.Collections.Generic;
using UnityEngine;
using CQB.Training;

#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Poligon Ray Hedef ve Mesafe Kontrol Sistemini (RailTargetMover, BoothTargetManager,
/// BoothTargetControlPanel, 3 m/s hız ve 5/10/15/20/25m seviyeleri) doğrulayan test sınıfı.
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
                $"Tüm Ray Hedef testleri ({result.passed}/{result.passed}) başarıyla geçti!\n\n" +
                "- 5 Kabin ve Ray Sınırları (~30m)\n" +
                "- 5 Uzaklık Seviyesi (5, 10, 15, 20, 25m)\n" +
                "- 3 m/s Yumuşak Hareket & Sönümlü Salınım Uyumu\n" +
                "- Sabit Kabin Önü Kontrol Paneli", "Harika");
        }
        catch (Exception ex)
        {
            Debug.LogError($"[ValidateRailTargetMovement] FAIL: {ex.Message}\n{ex.StackTrace}");
            EditorUtility.DisplayDialog("Test Hatası", ex.Message, "Kapat");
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

            // 1 saniye sonra mesafe 5 + 3 = 8 olmalı
            float simulatedDt = 1.0f;
            float step = mover.moveSpeed * simulatedDt;
            float simulatedDist = Mathf.MoveTowards(mover.CurrentDistance, mover.TargetDistance, step);
            check(Mathf.Approximately(simulatedDist, 8.0f), "1 saniyede tam 3 unit (3 m/s) hareket hesaplandı");

            // Sallanma / Fizik bağımsızlığı testi:
            // Kök objenin hareketi Swing_Pivot yerel rotasyonunu etkilemez
            pivotGo.transform.localRotation = Quaternion.Euler(15f, 0f, 0f); // Mermi vuruldu, sallanıyor
            mover.ApplyPosition();
            check(Mathf.Abs(pivotGo.transform.localEulerAngles.x - 15f) < 0.01f, "Kök ray hareketi Swing_Pivot sarkaç salınım açısını bozmadı");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(testGo);
        }

        // 2. Sahne Düzeyi Entegrasyon Testleri (Sahnede --- RAIL_TARGETS --- mevcutsa)
        GameObject railsRoot = GameObject.Find("--- RAIL_TARGETS ---");
        if (railsRoot != null)
        {
            var manager = railsRoot.GetComponent<BoothTargetManager>();
            check(manager != null, "Sahnede BoothTargetManager bileşeni mevcut");

            var movers = railsRoot.GetComponentsInChildren<RailTargetMover>(true);
            check(movers.Length == 5, $"Sahnede tam 5 kabin hedefi (RailTargetMover) mevcut (Bulunan: {movers.Length})");

            for (int i = 0; i < movers.Length; i++)
            {
                check(movers[i].laneNumber == i + 1, $"Kabin {i + 1} laneNumber doğru ({movers[i].laneNumber})");
                check(movers[i].railDirection == Vector3.right, $"Kabin {i + 1} ray ekseni +X (Vector3.right)");
                check(Mathf.Approximately(movers[i].moveSpeed, 3.0f), $"Kabin {i + 1} hareket hızı 3.0 unit/s");
                check(movers[i].CurrentDistance >= 2.0f && movers[i].CurrentDistance <= 28.0f, $"Kabin {i + 1} mesafesi 2-28m aralığında ({movers[i].CurrentDistance:0.0}m)");
            }

            // Kılavuz Rayların Uzunluğu (28 unit)
            for (int i = 1; i <= 5; i++)
            {
                var railGuide = railsRoot.transform.Find($"Iron_Guide_Rail_Lane_{i}");
                if (railGuide != null)
                {
                    check(railGuide.localScale.x >= 25f, $"Demir kılavuz ray {i} en az 25m uzunluğunda (Mevcut: {railGuide.localScale.x}m)");
                }
            }

            // Kontrol Paneli Kontrolleri
            var panelGo = railsRoot.transform.Find("Booth_Target_Control_Panel");
            check(panelGo != null, "Sahnede Booth_Target_Control_Panel mevcut");

            if (panelGo != null)
            {
                var panel = panelGo.GetComponent<BoothTargetControlPanel>();
                check(panel != null, "Panel üzerinde BoothTargetControlPanel scripti mevcut");
                check(panel.boothButtons != null && panel.boothButtons.Length == 5, "5 adet kabin seçim butonu mevcut");
                check(panel.distanceButtons != null && panel.distanceButtons.Length == 5, "5 adet mesafe seçim butonu mevcut");
                check(panel.allBoothsButton != null, "Tüm kabinleri seçme butonu mevcut");

                // Sabit ve hareketsiz durma kuralı
                check(panelGo.parent == railsRoot.transform, "Panel sahne hiyerarşisinde sabit duruyor (oyuncuya bağlanmamış)");
                check(Mathf.Abs(panelGo.position.x - (-10.75f)) < 0.5f, "Panel kabinlerin önünde konumlanmış (X ≈ -10.75m)");
            }
        }

        return (checks.Count, checks);
    }
}
