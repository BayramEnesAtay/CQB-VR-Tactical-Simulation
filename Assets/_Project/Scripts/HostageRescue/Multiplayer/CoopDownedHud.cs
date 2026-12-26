using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CQB.Rescue.Coop
{
    /// <summary>
    /// Displays a non-interactive World Space VR banner when the local player is
    /// downed while teammates continue the mission. Disables itself when hidden
    /// so alive gameplay incurs zero Update() overhead.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopDownedHud : NetworkBehaviour
    {
        const float BannerDistance = 1.35f;
        const float RecenterYawThreshold = 35f;

        MissionController mission;
        Health localPlayerHealth;
        Camera eyeCamera;
        Canvas bannerCanvas;
        NetworkSceneManager hookedSceneManager;
        bool localDowned;

        void Awake()
        {
            enabled = false;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            RescueCoopPlayer.DownedStateChanged -= OnDownedStateChanged;
            RescueCoopPlayer.DownedStateChanged += OnDownedStateChanged;
            HookNetworkSceneEvents();
            RefreshSceneBindings();
        }

        public override void OnNetworkDespawn()
        {
            RescueCoopPlayer.DownedStateChanged -= OnDownedStateChanged;
            UnhookNetworkSceneEvents();
            UnhookSceneBindings();
            HideBanner();
            localDowned = false;
            base.OnNetworkDespawn();
        }

        public override void OnDestroy()
        {
            RescueCoopPlayer.DownedStateChanged -= OnDownedStateChanged;
            UnhookNetworkSceneEvents();
            UnhookSceneBindings();
            if (bannerCanvas != null)
            {
                Destroy(bannerCanvas.gameObject);
                bannerCanvas = null;
            }
            base.OnDestroy();
        }

        void RefreshSceneBindings()
        {
            UnhookSceneBindings();
            HideBanner();
            localDowned = false;

            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid() || !activeScene.isLoaded) return;

            mission = FindComponentInScene<MissionController>(activeScene);
            if (mission != null)
            {
                mission.Finished += OnMissionFinished;
                localPlayerHealth = mission.player;
                if (localPlayerHealth != null)
                {
                    localPlayerHealth.Depleted += OnLocalPlayerDepleted;
                    eyeCamera = localPlayerHealth.GetComponentInChildren<Camera>(true);
                    if (!localPlayerHealth.IsAlive)
                    {
                        localDowned = true;
                        EvaluateVisibility();
                    }
                }
            }

            if (eyeCamera == null)
            {
                eyeCamera = Camera.main;
            }
        }

        void UnhookSceneBindings()
        {
            if (mission != null)
            {
                mission.Finished -= OnMissionFinished;
                mission = null;
            }
            if (localPlayerHealth != null)
            {
                localPlayerHealth.Depleted -= OnLocalPlayerDepleted;
                localPlayerHealth = null;
            }
            eyeCamera = null;
        }

        void OnDownedStateChanged(RescueCoopPlayer player, bool downed)
        {
            if (player == null || !player.IsOwner) return;
            localDowned = downed;
            EvaluateVisibility();
        }

        void OnLocalPlayerDepleted()
        {
            localDowned = true;
            EvaluateVisibility();
        }

        void OnMissionFinished(MissionState _)
        {
            HideBanner();
        }

        void EvaluateVisibility()
        {
            if (IsSpawned && localDowned && mission != null && mission.State == MissionState.Running)
            {
                ShowBanner();
            }
            else
            {
                HideBanner();
            }
        }

        void ShowBanner()
        {
            if (eyeCamera == null)
            {
                eyeCamera = localPlayerHealth != null
                    ? localPlayerHealth.GetComponentInChildren<Camera>(true)
                    : Camera.main;
            }
            if (eyeCamera == null) return;

            if (bannerCanvas == null)
            {
                CreateBanner();
            }

            bannerCanvas.worldCamera = eyeCamera;
            bannerCanvas.gameObject.SetActive(true);
            PlaceInFrontOfCamera();
            enabled = true;
        }

        void HideBanner()
        {
            enabled = false;
            if (bannerCanvas != null)
            {
                bannerCanvas.gameObject.SetActive(false);
            }
        }

        void LateUpdate()
        {
            if (!IsSpawned || !localDowned || mission == null || mission.State != MissionState.Running)
            {
                HideBanner();
                return;
            }

            if (eyeCamera == null || bannerCanvas == null) return;

            Vector3 camFlat = Vector3.ProjectOnPlane(eyeCamera.transform.forward, Vector3.up);
            Vector3 bannerFlat = Vector3.ProjectOnPlane(bannerCanvas.transform.position - eyeCamera.transform.position, Vector3.up);
            if (camFlat.sqrMagnitude > 0.001f && bannerFlat.sqrMagnitude > 0.001f)
            {
                if (Vector3.Angle(camFlat, bannerFlat) > RecenterYawThreshold)
                {
                    PlaceInFrontOfCamera();
                }
            }
        }

        void PlaceInFrontOfCamera()
        {
            if (eyeCamera == null || bannerCanvas == null) return;
            Vector3 forward = Vector3.ProjectOnPlane(eyeCamera.transform.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
            forward.Normalize();
            bannerCanvas.transform.SetPositionAndRotation(
                eyeCamera.transform.position + forward * BannerDistance + Vector3.up * 0.08f,
                Quaternion.LookRotation(forward));
        }

        void CreateBanner()
        {
            GameObject rootGo = new("CoopDownedBanner", typeof(RectTransform));
            rootGo.transform.SetParent(transform, false);
            RectTransform rootRect = rootGo.GetComponent<RectTransform>();
            rootRect.sizeDelta = new Vector2(760f, 190f);
            rootRect.localScale = Vector3.one * 0.00125f;

            bannerCanvas = rootGo.AddComponent<Canvas>();
            bannerCanvas.renderMode = RenderMode.WorldSpace;
            bannerCanvas.sortingOrder = 110;

            Image bg = rootGo.AddComponent<Image>();
            bg.color = new Color32(35, 14, 14, 225);
            bg.raycastTarget = false;

            GameObject textGo = new("BannerText", typeof(RectTransform));
            textGo.transform.SetParent(rootGo.transform, false);
            RectTransform textRect = textGo.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(24f, 16f);
            textRect.offsetMax = new Vector2(-24f, -16f);

            Text label = textGo.AddComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.text = "ETKİSİZLEŞTİRİLDİN\nTAKIM GÖREVE DEVAM EDİYOR";
            label.fontSize = 36;
            label.lineSpacing = 1.25f;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = new Color32(255, 180, 140, 255);
            label.raycastTarget = false;
        }

        void HookNetworkSceneEvents()
        {
            UnhookNetworkSceneEvents();
            if (NetworkManager == null || NetworkManager.SceneManager == null) return;
            hookedSceneManager = NetworkManager.SceneManager;
            hookedSceneManager.OnLoadEventCompleted -= OnNetworkLoadEventCompleted;
            hookedSceneManager.OnLoadEventCompleted += OnNetworkLoadEventCompleted;
        }

        void UnhookNetworkSceneEvents()
        {
            if (hookedSceneManager == null) return;
            hookedSceneManager.OnLoadEventCompleted -= OnNetworkLoadEventCompleted;
            hookedSceneManager = null;
        }

        void OnNetworkLoadEventCompleted(
            string sceneName,
            LoadSceneMode loadSceneMode,
            List<ulong> clientsCompleted,
            List<ulong> clientsTimedOut)
        {
            if (!IsSpawned) return;
            RefreshSceneBindings();
        }

        static T FindComponentInScene<T>(Scene scene) where T : Component
        {
            T first = FindFirstObjectByType<T>();
            if (first != null && (!scene.IsValid() || first.gameObject.scene == scene))
                return first;

            T[] all = FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && (!scene.IsValid() || all[i].gameObject.scene == scene))
                    return all[i];
            }

            return first;
        }
    }
}
