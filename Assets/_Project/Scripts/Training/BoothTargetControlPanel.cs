using System;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CQB.Training
{
    /// <summary>
    /// Poligon kabinlerindeki 5 ray hedefinin mesafesini (5, 10, 15, 20, 25m)
    /// VR kontrolcü ışınıyla veya butonlarla kontrol eden sabit UI paneli.
    /// CQB_TrainingPanel görsel standartlarına tam uyumludur.
    /// </summary>
    [DisallowMultipleComponent]
    public class BoothTargetControlPanel : MonoBehaviour
    {
        [Header("Menajer Referansı")]
        public BoothTargetManager targetManager;

        [Header("Seçili Kabin")]
        [Tooltip("-1: Tüm kabinler seçili, 0..4: Kabin 1..5 seçili")]
        public int selectedBoothIndex = 2; // Varsayılan: Kabin 3 (Orta kabin)

        [Header("Metin Alanları")]
        public TMP_Text titleText;
        public TMP_Text statusText;
        public TMP_Text detailText;

        [Header("Kabin Seçim Butonları (1 - 5 ve Tümü)")]
        public Button[] boothButtons; // 5 adet
        public Button allBoothsButton;

        [Header("Mesafe Butonları (5m, 10m, 15m, 20m, 25m)")]
        public Button[] distanceButtons; // 5 adet (5, 10, 15, 20, 25)

        [Header("Hızlı Eylem Butonları")]
        public Button nearestPresetButton; // 5m
        public Button defaultPresetButton; // 10m
        public Button furthestPresetButton; // 25m

        [Header("Renk Teması")]
        public Color normalButtonColor = new Color(0.12f, 0.18f, 0.25f, 1f);
        public Color selectedButtonColor = new Color(0.05f, 0.50f, 0.60f, 1f);
        public Color allButtonSelectedColor = new Color(0.60f, 0.35f, 0.05f, 1f);
        public Color movingHighlightColor = new Color(0.70f, 0.45f, 0.10f, 1f);

        private readonly StringBuilder sb = new StringBuilder(256);

        private void Awake()
        {
            if (targetManager == null)
                targetManager = FindFirstObjectByType<BoothTargetManager>();

            EnsureCanvasCamera();
        }

        private void OnEnable()
        {
            if (targetManager == null)
                targetManager = FindFirstObjectByType<BoothTargetManager>();

            EnsureCanvasCamera();

            if (targetManager != null)
            {
                targetManager.BoothDistanceChanged += OnDistanceChanged;
                targetManager.BoothTargetReached += OnTargetReached;
                targetManager.StateChanged += RefreshUI;
            }

            BindButtons();
            RefreshUI();
        }

        private void EnsureCanvasCamera()
        {
            Canvas canvas = GetComponent<Canvas>();
            if (canvas != null && canvas.worldCamera == null)
            {
                canvas.worldCamera = Camera.main;
            }
        }

        private void OnDisable()
        {
            if (targetManager != null)
            {
                targetManager.BoothDistanceChanged -= OnDistanceChanged;
                targetManager.BoothTargetReached -= OnTargetReached;
                targetManager.StateChanged -= RefreshUI;
            }

            UnbindButtons();
        }

        private void Update()
        {
            // Hedefler hareket halindeyken metinleri akıcı güncelle
            if (targetManager != null && targetManager.IsAnyMoving())
            {
                UpdateStatusTexts();
            }
        }

        public void BindButtons()
        {
            // Kabin butonları
            if (boothButtons != null)
            {
                for (int i = 0; i < boothButtons.Length; i++)
                {
                    int index = i;
                    if (boothButtons[i] != null)
                    {
                        boothButtons[i].onClick.RemoveAllListeners();
                        boothButtons[i].onClick.AddListener(() => SelectBooth(index));
                    }
                }
            }

            if (allBoothsButton != null)
            {
                allBoothsButton.onClick.RemoveAllListeners();
                allBoothsButton.onClick.AddListener(SelectAllBooths);
            }

            // Mesafe butonları (5, 10, 15, 20, 25m)
            if (distanceButtons != null)
            {
                for (int i = 0; i < distanceButtons.Length; i++)
                {
                    int level = i;
                    if (distanceButtons[i] != null)
                    {
                        distanceButtons[i].onClick.RemoveAllListeners();
                        distanceButtons[i].onClick.AddListener(() => SetDistanceLevel(level));
                    }
                }
            }

            if (nearestPresetButton != null)
            {
                nearestPresetButton.onClick.RemoveAllListeners();
                nearestPresetButton.onClick.AddListener(() => SetDistance(5f));
            }

            if (defaultPresetButton != null)
            {
                defaultPresetButton.onClick.RemoveAllListeners();
                defaultPresetButton.onClick.AddListener(() => SetDistance(10f));
            }

            if (furthestPresetButton != null)
            {
                furthestPresetButton.onClick.RemoveAllListeners();
                furthestPresetButton.onClick.AddListener(() => SetDistance(25f));
            }
        }

        private void UnbindButtons()
        {
            if (boothButtons != null)
            {
                foreach (var b in boothButtons)
                    if (b != null) b.onClick.RemoveAllListeners();
            }

            if (allBoothsButton != null) allBoothsButton.onClick.RemoveAllListeners();

            if (distanceButtons != null)
            {
                foreach (var d in distanceButtons)
                    if (d != null) d.onClick.RemoveAllListeners();
            }

            if (nearestPresetButton != null) nearestPresetButton.onClick.RemoveAllListeners();
            if (defaultPresetButton != null) defaultPresetButton.onClick.RemoveAllListeners();
            if (furthestPresetButton != null) furthestPresetButton.onClick.RemoveAllListeners();
        }

        public void SelectBooth(int boothIndex)
        {
            selectedBoothIndex = Mathf.Clamp(boothIndex, 0, 4);
            RefreshUI();
        }

        public void SelectAllBooths()
        {
            selectedBoothIndex = -1; // -1: Tüm kabinler
            RefreshUI();
        }

        public void SetDistanceLevel(int levelIndex)
        {
            if (targetManager == null) return;

            if (selectedBoothIndex == -1)
            {
                targetManager.SetAllBoothsDistanceLevel(levelIndex);
            }
            else
            {
                targetManager.SetBoothDistanceLevel(selectedBoothIndex, levelIndex);
            }

            RefreshUI();
        }

        public void SetDistance(float distance)
        {
            if (targetManager == null) return;

            if (selectedBoothIndex == -1)
            {
                targetManager.SetAllBoothsDistance(distance);
            }
            else
            {
                targetManager.SetBoothDistance(selectedBoothIndex, distance);
            }

            RefreshUI();
        }

        private void OnDistanceChanged(int lane, float dist)
        {
            UpdateStatusTexts();
        }

        private void OnTargetReached(int lane)
        {
            RefreshUI();
        }

        public void RefreshUI()
        {
            UpdateStatusTexts();
            UpdateButtonColors();
        }

        private void UpdateStatusTexts()
        {
            if (targetManager == null) return;

            if (titleText != null)
                titleText.text = "POLIGON / RAY HEDEF KONTROLU";

            if (statusText != null)
            {
                if (selectedBoothIndex == -1)
                {
                    bool anyMoving = targetManager.IsAnyMoving();
                    statusText.text = anyMoving
                        ? "<color=#FFB03A>TUM KABINLER / HAREKET EDIYOR (3 m/s)...</color>"
                        : "<color=#50E3C2>TUM KABINLER / SABIT KONUMDA</color>";
                }
                else
                {
                    int lane = selectedBoothIndex + 1;
                    float curr = targetManager.GetCurrentDistance(selectedBoothIndex);
                    float target = targetManager.GetTargetDistance(selectedBoothIndex);
                    bool moving = targetManager.IsBoothMoving(selectedBoothIndex);

                    if (moving)
                    {
                        statusText.text = $"<color=#FFB03A>KABIN {lane} / HAREKET EDIYOR: {curr:0.0}m -> {target:0}m (3 m/s)</color>";
                    }
                    else
                    {
                        statusText.text = $"<color=#50E3C2>KABIN {lane} / KONUM: {curr:0.0}m (SABIT)</color>";
                    }
                }
            }

            if (detailText != null)
            {
                sb.Clear();
                sb.AppendLine("<b>KABIN DURUMLARI (RAY ~30m):</b>");
                for (int i = 0; i < 5; i++)
                {
                    int lane = i + 1;
                    float c = targetManager.GetCurrentDistance(i);
                    float tg = targetManager.GetTargetDistance(i);
                    bool m = targetManager.IsBoothMoving(i);

                    string marker = (selectedBoothIndex == i) ? ">" : " ";
                    string moveTag = m ? $" -> <color=#FFB03A>{tg:0}m [HAREKET]</color>" : " [DURDU]";
                    sb.AppendFormat("{0} Kabin {1}: {2,4:0.0}m{3}", marker, lane, c, moveTag);
                    if (i < 4) sb.AppendLine();
                }
                detailText.text = sb.ToString();
            }
        }

        private void UpdateButtonColors()
        {
            // Kabin butonları vurgulama
            if (boothButtons != null)
            {
                for (int i = 0; i < boothButtons.Length; i++)
                {
                    if (boothButtons[i] == null) continue;
                    var img = boothButtons[i].GetComponent<Image>();
                    if (img != null)
                    {
                        img.color = (selectedBoothIndex == i) ? selectedButtonColor : normalButtonColor;
                    }
                }
            }

            if (allBoothsButton != null)
            {
                var img = allBoothsButton.GetComponent<Image>();
                if (img != null)
                {
                    img.color = (selectedBoothIndex == -1) ? allButtonSelectedColor : normalButtonColor;
                }
            }

            // Mesafe butonları vurgulama
            if (distanceButtons != null)
            {
                float activeTargetDist = -1f;
                if (selectedBoothIndex >= 0 && selectedBoothIndex < 5 && targetManager != null)
                {
                    activeTargetDist = targetManager.GetTargetDistance(selectedBoothIndex);
                }

                for (int i = 0; i < distanceButtons.Length; i++)
                {
                    if (distanceButtons[i] == null) continue;
                    var img = distanceButtons[i].GetComponent<Image>();
                    if (img != null)
                    {
                        float distVal = (i + 1) * 5f; // 5, 10, 15, 20, 25
                        bool isMatching = Mathf.Abs(activeTargetDist - distVal) < 0.2f;
                        img.color = isMatching ? selectedButtonColor : normalButtonColor;
                    }
                }
            }
        }
    }
}
