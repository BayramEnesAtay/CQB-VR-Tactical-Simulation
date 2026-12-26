using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CQB.Rescue.Coop
{
    [DisallowMultipleComponent]
    public sealed class RescueCoopLobbyPanel : MonoBehaviour
    {
        const int MaxCodeLength = 6;
        const string InputPrefix = "GİRİŞ: ";

        public RescueSessionManager sessionManager;
        public TextMesh statusLabel;
        public TextMesh codeLabel;
        public TextMesh playersLabel;
        public TextMesh inputCodeLabel;
        public XRSimpleInteractable hostButton;
        public XRSimpleInteractable joinButton;
        public XRSimpleInteractable leaveButton;
        public XRSimpleInteractable backspaceButton;
        public XRSimpleInteractable clearButton;
        public XRSimpleInteractable[] keyButtons;
        public string[] keyChars;

        string enteredCode = string.Empty;
        readonly char[] codeScratch = new char[MaxCodeLength];
        readonly char[] inputLabelChars = (InputPrefix + "______").ToCharArray();
        UnityAction<SelectEnterEventArgs>[] keyListeners;

        public string EnteredCode => enteredCode;

        void Awake()
        {
            EnsureKeyListeners();
        }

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

            if (joinButton != null)
            {
                joinButton.selectEntered.RemoveListener(OnJoinSelected);
                joinButton.selectEntered.AddListener(OnJoinSelected);
            }

            if (leaveButton != null)
            {
                leaveButton.selectEntered.RemoveListener(OnLeaveSelected);
                leaveButton.selectEntered.AddListener(OnLeaveSelected);
            }

            if (backspaceButton != null)
            {
                backspaceButton.selectEntered.RemoveListener(OnBackspaceSelected);
                backspaceButton.selectEntered.AddListener(OnBackspaceSelected);
            }

            if (clearButton != null)
            {
                clearButton.selectEntered.RemoveListener(OnClearSelected);
                clearButton.selectEntered.AddListener(OnClearSelected);
            }

            EnsureKeyListeners();
            if (keyButtons != null)
            {
                for (int i = 0; i < keyButtons.Length; i++)
                {
                    XRSimpleInteractable btn = keyButtons[i];
                    if (btn == null) continue;
                    btn.selectEntered.RemoveListener(keyListeners[i]);
                    btn.selectEntered.AddListener(keyListeners[i]);
                }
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

            if (joinButton != null)
            {
                joinButton.selectEntered.RemoveListener(OnJoinSelected);
            }

            if (leaveButton != null)
            {
                leaveButton.selectEntered.RemoveListener(OnLeaveSelected);
            }

            if (backspaceButton != null)
            {
                backspaceButton.selectEntered.RemoveListener(OnBackspaceSelected);
            }

            if (clearButton != null)
            {
                clearButton.selectEntered.RemoveListener(OnClearSelected);
            }

            if (keyButtons != null && keyListeners != null)
            {
                int count = Mathf.Min(keyButtons.Length, keyListeners.Length);
                for (int i = 0; i < count; i++)
                {
                    if (keyButtons[i] != null && keyListeners[i] != null)
                    {
                        keyButtons[i].selectEntered.RemoveListener(keyListeners[i]);
                    }
                }
            }
        }

        public void AppendChar(char c)
        {
            if (enteredCode.Length >= MaxCodeLength) return;
            if (!TryNormalizeCodeChar(c, out char upper)) return;

            enteredCode += upper;
            RefreshLabels();
        }

        public void Backspace()
        {
            if (enteredCode.Length == 0) return;

            enteredCode = enteredCode.Substring(0, enteredCode.Length - 1);
            RefreshLabels();
        }

        public void ClearCode()
        {
            enteredCode = string.Empty;
            RefreshLabels();
        }

        public void SetCode(string code)
        {
            int count = 0;
            if (!string.IsNullOrEmpty(code))
            {
                for (int i = 0; i < code.Length && count < MaxCodeLength; i++)
                {
                    if (TryNormalizeCodeChar(code[i], out char upper))
                    {
                        codeScratch[count++] = upper;
                    }
                }
            }

            enteredCode = count > 0 ? new string(codeScratch, 0, count) : string.Empty;
            RefreshLabels();
        }

        public void JoinEnteredCode()
        {
            if (sessionManager == null || sessionManager.IsBusy || sessionManager.IsConnected || enteredCode.Length != MaxCodeLength)
            {
                return;
            }

            _ = sessionManager.JoinByCodeAsync(enteredCode);
        }

        void EnsureKeyListeners()
        {
            int count = keyButtons != null ? keyButtons.Length : 0;
            if (keyListeners != null && keyListeners.Length == count) return;

            keyListeners = count > 0
                ? new UnityAction<SelectEnterEventArgs>[count]
                : Array.Empty<UnityAction<SelectEnterEventArgs>>();

            for (int i = 0; i < count; i++)
            {
                int index = i;
                keyListeners[i] = _ => OnKeySelected(index);
            }
        }

        void OnHostSelected(SelectEnterEventArgs args)
        {
            if (sessionManager == null || sessionManager.IsBusy || sessionManager.IsConnected) return;
            _ = sessionManager.HostByCodeAsync();
        }

        void OnJoinSelected(SelectEnterEventArgs args)
        {
            JoinEnteredCode();
        }

        void OnLeaveSelected(SelectEnterEventArgs args)
        {
            if (sessionManager == null || sessionManager.IsBusy) return;
            _ = sessionManager.LeaveAsync();
        }

        void OnBackspaceSelected(SelectEnterEventArgs args)
        {
            Backspace();
        }

        void OnClearSelected(SelectEnterEventArgs args)
        {
            ClearCode();
        }

        void OnKeySelected(int index)
        {
            if (keyChars == null || index < 0 || index >= keyChars.Length) return;
            string token = keyChars[index];
            if (string.IsNullOrEmpty(token)) return;
            AppendChar(token[0]);
        }

        void OnJoinCodeChanged(string _)
        {
            RefreshLabels();
        }

        void OnErrorOccurred(string _)
        {
            RefreshLabels();
        }

        static bool TryNormalizeCodeChar(char c, out char upper)
        {
            upper = '\0';
            if (!char.IsLetterOrDigit(c)) return false;

            char candidate = char.ToUpperInvariant(c);
            if ((candidate >= '0' && candidate <= '9') || (candidate >= 'A' && candidate <= 'Z'))
            {
                upper = candidate;
                return true;
            }

            return false;
        }

        void RefreshLabels()
        {
            if (inputCodeLabel != null)
            {
                int prefixLength = InputPrefix.Length;
                for (int i = 0; i < MaxCodeLength; i++)
                {
                    inputLabelChars[prefixLength + i] = i < enteredCode.Length ? enteredCode[i] : '_';
                }

                inputCodeLabel.text = new string(inputLabelChars);
            }

            if (sessionManager == null)
            {
                if (statusLabel != null) statusLabel.text = "DURUM: Hazır Değil";
                if (codeLabel != null) codeLabel.text = "KOD: ------";
                if (playersLabel != null) playersLabel.text = "OYUNCULAR: 0/4";
                return;
            }

            if (statusLabel != null)
            {
                bool showError = !string.IsNullOrEmpty(sessionManager.LastError) &&
                                 (sessionManager.StatusText == "Hata" || sessionManager.StatusText == "Bağlantı koptu");
                if (showError)
                {
                    string err = sessionManager.LastError;
                    if (err.Length > 28) err = err.Substring(0, 28) + "...";
                    statusLabel.text = $"DURUM: {sessionManager.StatusText}\n{err}";
                }
                else
                {
                    statusLabel.text = $"DURUM: {sessionManager.StatusText}";
                }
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
