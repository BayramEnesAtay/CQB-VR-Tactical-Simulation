using System;
using System.Linq;
using FloorPlan3D;
using UnityEditor;
using UnityEngine;

namespace CQB.Editor
{
    public sealed class RescueHouseWindow : EditorWindow
    {
        TextAsset source;
        FloorPlanScene draft;
        string entrance;
        string status;
        Vector2 scroll;

        [MenuItem("Tools/CQB VR/Evi Yenile")]
        internal static void Open() => GetWindow<RescueHouseWindow>("Evi Yenile");

        void OnGUI()
        {
            var input = (TextAsset)EditorGUILayout.ObjectField("Kroki JSON", source, typeof(TextAsset), false);
            if (input != source)
            {
                source = input;
                draft = null;
                status = null;
            }
            if (!source) return;
            if (GUILayout.Button("Kontrol et")) Execute(() =>
            {
                var current = FindFirstObjectByType<FloorPlanGenerator>();
                bool saved = current && current.sceneJson == source && current.lastLoadedScene != null &&
                    current.rescueSourceHash == Hash128.Compute(source.text).ToString();
                var plan = JsonUtility.FromJson<FloorPlanScene>(saved ? JsonUtility.ToJson(current.lastLoadedScene) : source.text);
                RescuePlanRepair.Validate(plan);
                draft = plan;
                entrance = null;
                status = saved ? "Önceki düzeltmeler yüklendi." : "Plan kopyası hazır. Girişi kontrol et.";
            });
            if (draft == null) { ShowStatus(); return; }
            var rooms = RescuePlanRepair.Rooms(draft);
            var doors = draft.openings.Where(o => o.kind == "door").ToArray();
            var entrances = doors.Where(o => Exterior(rooms, o)).ToArray();
            if (entrances.Length == 1) entrance = entrances[0].id;
            var options = new[] { "Giriş seç" }.Concat(entrances.Select(o => o.id)).ToArray();
            int index = EditorGUILayout.Popup("Ana giriş", Mathf.Max(0, Array.IndexOf(options, entrance)), options);
            entrance = index == 0 ? null : options[index];
            if (entrances.Length == 0) EditorGUILayout.HelpBox("Dışarıya açılan kapı bulunamadı. Aşağıdan uygun duvarı kontrol et.", MessageType.Warning);
            if (GUILayout.Button("Otomatik düzelt (en fazla 10 cm)")) Execute(AutoRepair);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (var door in doors)
            {
                if (door.width >= RescuePlanRepair.MinimumWidth - 0.00001f) continue;
                var change = RescuePlanRepair.MinimumWidth - door.width;
                EditorGUILayout.LabelField(door.id, $"{door.width * 100:F1} → 80 cm");
                if (change > RescuePlanRepair.AutomaticLimit + 0.00001f && GUILayout.Button("Genişletmeyi onayla"))
                    Execute(() =>
                    {
                        if (EditorUtility.DisplayDialog("Kapı genişletme", $"{door.id} ({door.center.x:F2}, {door.center.z:F2})\n{door.width * 100:F1} → 80 cm", "Onayla", "İptal"))
                            RescuePlanRepair.Widen(draft, door, RescuePlanRepair.MinimumWidth, true);
                    });
            }
            EditorGUILayout.LabelField("Yeni kapı önerileri", EditorStyles.boldLabel);
            foreach (var wall in draft.walls.Where(w => w.kind == "wall" && w.length >= 1.2f))
            {
                var probe = new Opening { center = wall.center, depth = wall.thickness, rotationY = wall.rotationY };
                var a = RescuePlanRepair.Side(rooms, probe, 1);
                var b = RescuePlanRepair.Side(rooms, probe, -1);
                if (a == b) continue;
                string description = $"{wall.id} · {a?.id ?? "Dışarı"} ↔ {b?.id ?? "Dışarı"}";
                if (GUILayout.Button(description)) Execute(() =>
                {
                    if (EditorUtility.DisplayDialog("Yeni kapı", $"{description}\nMerkez ({wall.center.x:F2}, {wall.center.z:F2}) · 90 cm\nDuvarı bu noktada açalım mı?", "Onayla", "İptal"))
                        RescuePlanRepair.AddDoor(draft, wall, true);
                });
            }
            EditorGUILayout.EndScrollView();
            ShowStatus();
            using (new EditorGUI.DisabledScope(entrance == null))
                if (GUILayout.Button("Evi Yenile", GUILayout.Height(34))) Execute(() =>
                {
                    AutoRepair();
                    RescueHouseBuilder.Apply(source, draft, entrance);
                    status = "Ev ve ışıklar hazır. Sahneyi kaydettiğinde aydınlatma hesaplanacak.";
                });
        }

        static bool Exterior(Room[] rooms, Opening o) =>
            (RescuePlanRepair.Side(rooms, o, 1) == null) != (RescuePlanRepair.Side(rooms, o, -1) == null);

        void AutoRepair()
        {
            var copy = JsonUtility.FromJson<FloorPlanScene>(JsonUtility.ToJson(draft));
            int count = 0;
            foreach (var door in copy.openings.Where(o => o.kind == "door"))
            {
                float delta = RescuePlanRepair.MinimumWidth - door.width;
                if (delta <= 0.00001f || delta > RescuePlanRepair.AutomaticLimit + 0.00001f) continue;
                RescuePlanRepair.Widen(copy, door, RescuePlanRepair.MinimumWidth, false);
                count++;
            }
            draft = copy;
            status = $"{count} kapı düzeltildi. Daha büyük değişiklikler için ayrı onay gerekli.";
        }

        void Execute(Action operation)
        {
            try { operation(); }
            catch (Exception ex) { status = ex.Message; }
            GUIUtility.ExitGUI();
        }

        void ShowStatus()
        {
            if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, MessageType.Info);
        }
    }
}
