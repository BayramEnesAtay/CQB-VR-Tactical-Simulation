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

        public void SetCovered(bool covered)
        {
            if (canvas) canvas.gameObject.SetActive(!covered);
        }

        public void RefreshSummary()
        {
            if (!canvas) return;
            Destroy(canvas.gameObject);
            canvas = null;
            Show(mission.State);
        }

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
            int seconds = Mathf.FloorToInt(report.Duration);
            Caption(root, mission.label.text, 264, 35, accent);
            Caption(root, $"Senaryo {report.Layout.Seed:000000}    /    {seconds / 60:00}:{seconds % 60:00}    /    {report.Hits}/{report.Shots} isabet   %{report.Accuracy * 100f:0.#}", 218, 23, Color.white);
            var points = report.Points(mission.scoring);
            void Row(string factor, int value, float y)
            {
                Caption(root, factor, y, 26, Color.white).alignment = TextAnchor.MiddleLeft;
                Caption(root, value.ToString("+0;-0;0"), y, 26, value < 0 ? new Color32(255, 178, 119, 255) : accent)
                    .alignment = TextAnchor.MiddleRight;
            }
            Row("Başarılı tahliye", points.Evacuation, 161);
            Row($"Rehineyi yaralanmadan kurtarma  ·  {report.HostageInjuries} yara", points.Hostage, 117);
            Row($"Takımı yara almadan çıkarma  ·  {report.PlayerInjuries} yara", points.Team, 73);
            Row($"Düşen takım üyesi  ·  {report.DownedPlayers} kişi", points.Downed, 29);
            Row($"Dost ateşi  ·  {report.FriendlyFireHits} isabet", points.Friendly, -15);
            if (report.Result != MissionState.Success)
                Caption(root, "Görev başarısız olduğu için puan verilmedi.", -65, 24, accent);
            Caption(root, "TOPLAM", -127, 35, Color.white).alignment = TextAnchor.MiddleLeft;
            Caption(root, $"{report.Score} PUAN", -127, 35, accent).alignment = TextAnchor.MiddleRight;
            if (report.Result == MissionState.Abandoned) return;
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
            if (TrainingMenu.Paused || !Visible || Restarting || mission.State <= MissionState.Running) return;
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
