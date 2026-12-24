#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;

[CustomEditor(typeof(FloorPlanGenerator))]
public class FloorPlanGeneratorEditor : Editor
{
    public override void OnInspectorGUI()
    {
        // 1. Standart Inspector alanları
        DrawDefaultInspector();

        FloorPlanGenerator generator = (FloorPlanGenerator)target;
        if (generator.gameObject.scene.path == "Assets/_Project/Scenes/RescueEquipment.unity")
        {
            if (GUILayout.Button("Evi Yenile", GUILayout.Height(34))) CQB.Editor.RescueHouseWindow.Open();
            return;
        }

        EditorGUILayout.Space(15);
        EditorGUILayout.LabelField("2D Kat Planı -> 3D İnşaat Araçları", EditorStyles.boldLabel);

        if (GUILayout.Button("📥 Sürükle-Bırak İçe Aktarıcıyı Aç (JSON -> 3D)", GUILayout.Height(28)))
        {
            FloorPlanImporterWindow.OpenWindow();
        }
        EditorGUILayout.Space(4);

        // 2. İnşa Et Butonu (Büyük Yeşil Buton)
        GUI.backgroundColor = new Color(0.3f, 0.85f, 0.45f);
        if (GUILayout.Button("🧱 Haritayı İnşa Et (Build 3D Scene)", GUILayout.Height(38)))
        {
            generator.BuildScene();
        }

        // 3. Temizle Butonu (Kırmızı Buton)
        EditorGUILayout.Space(4);
        GUI.backgroundColor = new Color(0.95f, 0.35f, 0.35f);
        if (GUILayout.Button("🧹 Sahneyi Temizle (Clear Scene)", GUILayout.Height(28)))
        {
            if (EditorUtility.DisplayDialog(
                "Haritayı Temizle",
                "Mevcut oluşturulmuş duvar ve zemin nesneleri sahneden silinecektir. Devam etmek istiyor musunuz?",
                "Evet, Temizle",
                "İptal"))
            {
                generator.ClearScene();
            }
        }

        GUI.backgroundColor = Color.white;

        // 4. İstatistik Paneli
        if (generator.lastLoadedScene != null && generator.lastLoadedScene.stats != null)
        {
            EditorGUILayout.Space(10);
            EditorGUILayout.HelpBox(
                $"Yüklenen Plan: {generator.lastLoadedScene.source?.imageName ?? "Bilinmiyor"}\n" +
                $"Duvar Sayısı: {generator.lastLoadedScene.stats.wallCount}\n" +
                $"Kapı Sayısı: {generator.lastLoadedScene.stats.doorCount}\n" +
                $"Pencere Sayısı: {generator.lastLoadedScene.stats.windowCount}\n" +
                $"Oda Sayısı: {generator.lastLoadedScene.stats.roomCount}\n" +
                $"Toplam Zemin Alanı: {generator.lastLoadedScene.stats.totalFloorArea:F1} m²",
                MessageType.Info
            );
        }
    }
}
#endif
