using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CQB.Rescue.Coop
{
    [DisallowMultipleComponent]
    public sealed class RescueCoopLobbyPanel : MonoBehaviour
    {
        public RescueSessionManager sessionManager;
        public TextMesh statusLabel;
        public TextMesh codeLabel;
        public TextMesh playersLabel;
        public XRSimpleInteractable hostButton;
        public XRSimpleInteractable leaveButton;

        void OnEnable()
        {
            if (RescueSessionManager.Instance != null)
            {
                sessionManager = RescueSessionManager.Instance;
            }
            else if (sessionManager == null)
            {
                sessionManager = FindFirstObjectByType<RescueSessionManager>();
            }

            if (sessionManager != null)
            {
                sessionManager.StateChanged -= RefreshLabels;
                sessionManager.StateChanged += RefreshLabels;
                sessionManager.JoinCodeChanged -= OnJoinCodeChanged;
                sessionManager.JoinCodeChanged += OnJoinCodeChanged;
                sessionManager.ErrorOccurred -= OnErrorOccurred;
                sessionManager.ErrorOccurred += OnErrorOccurred;
            }

            if (hostButton != null)
            {
                hostButton.selectEntered.RemoveListener(OnHostSelected);
                hostButton.selectEntered.AddListener(OnHostSelected);
            }

            if (leaveButton != null)
            {
                leaveButton.selectEntered.RemoveListener(OnLeaveSelected);
                leaveButton.selectEntered.AddListener(OnLeaveSelected);
            }

            RefreshLabels();
        }

        void OnDisable()
        {
            if (sessionManager != null)
            {
                sessionManager.StateChanged -= RefreshLabels;
                sessionManager.JoinCodeChanged -= OnJoinCodeChanged;
                sessionManager.ErrorOccurred -= OnErrorOccurred;
            }

            if (hostButton != null)
            {
                hostButton.selectEntered.RemoveListener(OnHostSelected);
            }

            if (leaveButton != null)
            {
                leaveButton.selectEntered.RemoveListener(OnLeaveSelected);
            }
        }

        void OnHostSelected(SelectEnterEventArgs args)
        {
            if (sessionManager == null || sessionManager.IsBusy || sessionManager.IsConnected) return;
            _ = sessionManager.HostByCodeAsync();
        }

        void OnLeaveSelected(SelectEnterEventArgs args)
        {
            if (sessionManager == null || sessionManager.IsBusy) return;
            _ = sessionManager.LeaveAsync();
        }

        void OnJoinCodeChanged(string _)
        {
            RefreshLabels();
        }

        void OnErrorOccurred(string _)
        {
            RefreshLabels();
        }

        void RefreshLabels()
        {
            if (sessionManager == null)
            {
                if (statusLabel != null) statusLabel.text = "DURUM: Hazır Değil";
                if (codeLabel != null) codeLabel.text = "KOD: ------";
                if (playersLabel != null) playersLabel.text = "OYUNCULAR: 0/4";
                return;
            }

            if (statusLabel != null)
            {
                statusLabel.text = $"DURUM: {sessionManager.StatusText}";
            }

            if (codeLabel != null)
            {
                codeLabel.text = string.IsNullOrEmpty(sessionManager.JoinCode)
                    ? "KOD: ------"
                    : $"KOD: {sessionManager.JoinCode}";
            }

            if (playersLabel != null)
            {
                playersLabel.text = $"OYUNCULAR: {sessionManager.PlayerCount}/{sessionManager.MaxPlayers}";
            }
        }
    }
}
