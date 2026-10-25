#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;

[CustomEditor(typeof(MapGenerator))]
public class MapGeneratorEditor : Editor
{
    public override void OnInspectorGUI()
    {
        // Varsayılan inspector alanlarını çiz
        DrawDefaultInspector();

        MapGenerator generator = (MapGenerator)target;

        EditorGUILayout.Space(15);
        EditorGUILayout.LabelField("Harita Üretim Araçları (Editör / Scene View)", EditorStyles.boldLabel);

        GUI.backgroundColor = new Color(0.3f, 0.85f, 0.45f);
        if (GUILayout.Button("🧱 Haritayı Oluştur (Generate Map)", GUILayout.Height(36)))
        {
            generator.GenerateMultiStoryBuilding();
        }

        EditorGUILayout.Space(4);
        GUI.backgroundColor = new Color(0.95f, 0.35f, 0.35f);
        if (GUILayout.Button("🧹 Haritayı Temizle (Clear Map)", GUILayout.Height(28)))
        {
            if (EditorUtility.DisplayDialog("Haritayı Temizle", "Oluşturulan tüm harita nesneleri sahneden silinecektir. Devam etmek istiyor musunuz?", "Evet, Temizle", "İptal"))
            {
                generator.ClearGeneratedMap();
            }
        }
        GUI.backgroundColor = Color.white;
    }
}
#endif
