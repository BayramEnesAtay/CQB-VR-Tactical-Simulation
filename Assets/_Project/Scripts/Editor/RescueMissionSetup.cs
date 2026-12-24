using CQB.Rescue;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CQB.Editor
{
    public static class RescueMissionSetup
    {
        public static void Build()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/RescueEquipment.unity");
            var station = GameObject.Find("Police Equipment Station").transform;
            if (station.GetComponent<MissionController>()) return;
            var button = GameObject.CreatePrimitive(PrimitiveType.Cube);
            button.name = "Mission Start";
            button.transform.SetParent(station, false);
            button.transform.localPosition = new Vector3(0.95f, 1.35f, 0.4f);
            button.transform.localScale = new Vector3(0.65f, 0.18f, 0.05f);
            var label = new GameObject("Mission status").AddComponent<TextMesh>();
            label.transform.SetParent(station, false);
            label.transform.localPosition = button.transform.localPosition + Vector3.forward * 0.03f;
            label.transform.localRotation = Quaternion.Euler(0, 180, 0);
            label.anchor = TextAnchor.MiddleCenter;
            label.fontSize = 64;
            label.characterSize = 0.004f;
            label.color = Color.black;
            label.text = "GÖREVE BAŞLA";
            var mission = station.gameObject.AddComponent<MissionController>();
            mission.player = Object.FindFirstObjectByType<SceneTargetProvider>().GetComponent<Health>();
            mission.zone = Object.FindFirstObjectByType<RescueZone>();
            mission.startButton = button.AddComponent<XRSimpleInteractable>();
            mission.label = label;
            if (!mission.player || !mission.zone || !EditorSceneManager.SaveScene(scene))
                throw new System.InvalidOperationException("Mission bindings failed");
            Debug.Log("MISSION SETUP PASS");
        }
    }
}
