using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace CQB.Rescue
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MissionController))]
    public sealed class MissionReportPanel : MonoBehaviour
    {
        public static Func<MissionReportPanel, bool, bool> ReloadInterceptor;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            ReloadInterceptor = null;
        }

        [SerializeField, Min(0.5f)] float distance = 1.45f;
        MissionController mission;
        Canvas canvas;
        Font font;
        public Button RestartButton { get; private set; }
        public Button NewScenarioButton { get; private set; }
        public bool Visible => canvas && canvas.gameObject.activeInHierarchy;
        public bool Restarting { get; private set; }

        void Awake() => mission = GetComponent<MissionController>();

        void OnEnable()
        {
            mission.Finished += Show;
            if (mission.Report.Result > MissionState.Running) Show(mission.Report.Result);
        }

        void OnDisable()
        {
            mission.Finished -= Show;
            if (canvas) canvas.gameObject.SetActive(false);
        }

        static RectTransform Rect(Transform parent, string name, float x, float y, float width, float height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        Text Caption(Transform parent, string value, float y, int size, Color color)
        {
            var text = Rect(parent, value, 0, y, 820, size * 1.5f).gameObject.AddComponent<Text>();
            text.font = font;
            text.text = value;
            text.fontSize = size;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = color;
            text.raycastTarget = false;
            return text;
        }

        void Show(MissionState outcome)
        {
            var eye = mission.player.GetComponentInChildren<Camera>();
            if (!eye) { Debug.LogError("Mission report requires an XR camera.", this); return; }
            if (!canvas) CreatePanel(eye);
            canvas.gameObject.SetActive(true);
            // Anchor once in the world. Head tracking remains independent of the report.
            var forward = Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.001f) forward = mission.player.transform.forward;
            forward.Normalize();
            canvas.transform.SetPositionAndRotation(eye.transform.position + forward * distance, Quaternion.LookRotation(forward));
        }

        void CreatePanel(Camera eye)
        {
            var report = mission.Report;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var root = Rect(transform, "Görev raporu", 0, 0, 900, 620);
            root.localScale = Vector3.one * 0.00125f;
            canvas = root.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = eye;
            canvas.sortingOrder = 100;
            root.gameObject.AddComponent<TrackedDeviceGraphicRaycaster>();
            root.gameObject.AddComponent<GraphicRaycaster>();
            var background = root.gameObject.AddComponent<Image>();
            background.color = new Color32(13, 26, 37, 255);
            var accent = report.Result == MissionState.Success ? new Color32(99, 230, 186, 255) : new Color32(255, 159, 119, 255);
            Caption(root, $"GÖREV RAPORU     /     SENARYO {report.Layout.Seed:000000}", 252, 26, new Color32(190, 206, 215, 255));
            Caption(root, mission.label.text, 190, 45, accent);
            int seconds = Mathf.FloorToInt(report.Duration);
            Caption(root, $"{report.Score} PUAN     /     {seconds / 60:00}:{seconds % 60:00}", 110, 40, Color.white);
            string accuracy = report.Shots == 0 ? "Atış yapılmadı" : $"{report.Shots} atış     {report.Hits} isabet     %{report.Accuracy * 100f:0.#} isabet oranı";
            Caption(root, accuracy, 30, 31, Color.white);
            string injuryLine = (report.ActivePlayerCount > 1 || report.DownedPlayers > 0)
                ? $"Takım yaralanmaları: {report.PlayerInjuries} (Düşen: {report.DownedPlayers}/{report.ActivePlayerCount})     Rehine: {report.HostageInjuries}"
                : $"Oyuncu yaralanmaları: {report.PlayerInjuries}     Rehine yaralanmaları: {report.HostageInjuries}";
            Caption(root, injuryLine, -36, 26, Color.white);
            if (report.FriendlyFireHits > 0)
            {
                Caption(root, mission.zone.hostage.State == HostageState.Rescued ? "Rehine tahliye edildi" : "Tahliye tamamlanamadı", -88, 26, accent);
                int penalty = report.FriendlyFireHits * mission.scoring.friendlyFirePenalty;
                Caption(root, $"Dost ateşi: {report.FriendlyFireHits} isabet (-{penalty} puan)", -134, 24, new Color32(255, 195, 105, 255));
            }
            else
            {
                Caption(root, mission.zone.hostage.State == HostageState.Rescued ? "Rehine tahliye edildi" : "Tahliye tamamlanamadı", -103, 28, accent);
            }
            var control = Rect(root, "Restart", -210, -213, 396, 96);
            var image = control.gameObject.AddComponent<Image>();
            image.color = new Color32(128, 219, 241, 255);
            RestartButton = control.gameObject.AddComponent<Button>();
            RestartButton.targetGraphic = image;
            RestartButton.onClick.AddListener(Restart);
            Caption(control, "AYNI SENARYOYU TEKRARLA", 0, 23, Color.black);
            var next = Rect(root, "New Scenario", 210, -213, 396, 96);
            var nextImage = next.gameObject.AddComponent<Image>();
            nextImage.color = new Color32(99, 230, 186, 255);
            NewScenarioButton = next.gameObject.AddComponent<Button>();
            NewScenarioButton.targetGraphic = nextImage;
            NewScenarioButton.onClick.AddListener(() => Reload(true));
            Caption(next, "YENİ SENARYO", 0, 26, Color.black);
        }

        public void Restart() => Reload(false);

        public void UnlockReloadButtons()
        {
            Restarting = false;
            if (RestartButton) RestartButton.interactable = true;
            if (NewScenarioButton) NewScenarioButton.interactable = true;
        }

        void Reload(bool different)
        {
            if (!Visible || Restarting || mission.State <= MissionState.Running) return;
            Restarting = true;
            RestartButton.interactable = NewScenarioButton.interactable = false;
            if (ReloadInterceptor != null && ReloadInterceptor(this, different)) return;
            try
            {
                var scene = gameObject.scene;
                var layout = mission.GetComponent<ScenarioLayout>();
                if (layout) ScenarioLayout.RequestReload(scene.path, different ? layout.NextSeed() : layout.Current.Seed);
                var options = new LoadSceneParameters(LoadSceneMode.Single);
#if UNITY_EDITOR
                var operation = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(scene.path, options);
#else
                var operation = SceneManager.LoadSceneAsync(scene.path, options);
#endif
                if (operation == null) throw new System.InvalidOperationException("Mission reload failed.");
            }
            catch (System.Exception error)
            {
                Restarting = false;
                ScenarioLayout.RequestReload(null, 0);
                RestartButton.interactable = NewScenarioButton.interactable = true;
                Debug.LogException(error, this);
            }
        }
    }
}
