using CQB.Rescue.Coop;
using UnityEditor;
using UnityEngine;

namespace CQB.Editor
{
    [CustomEditor(typeof(RescueSessionManager))]
    public sealed class RescueSessionManagerEditor : UnityEditor.Editor
    {
        const int MaxCodeLength = 6;

        RescueSessionManager subscribedManager;
        string joinCodeInput = string.Empty;
        bool showDirectLanFoldout;
        string directIp = "127.0.0.1";
        int directPort = 7777;

        void OnEnable()
        {
            subscribedManager = target as RescueSessionManager;
            if (subscribedManager != null)
            {
                subscribedManager.StateChanged += HandleManagerChanged;
                subscribedManager.JoinCodeChanged += HandleStringEvent;
                subscribedManager.ErrorOccurred += HandleStringEvent;

                if (subscribedManager.config != null && subscribedManager.config.defaultDirectPort > 0)
                {
                    directPort = subscribedManager.config.defaultDirectPort;
                }
            }
        }

        void OnDisable()
        {
            if (subscribedManager != null)
            {
                subscribedManager.StateChanged -= HandleManagerChanged;
                subscribedManager.JoinCodeChanged -= HandleStringEvent;
                subscribedManager.ErrorOccurred -= HandleStringEvent;
                subscribedManager = null;
            }
        }

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            RescueSessionManager mgr = (RescueSessionManager)target;
            if (mgr == null) return;

            EditorGUILayout.Space(10f);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Canlı Co-op Kontrolleri (Play Mode)", EditorStyles.boldLabel);

            EditorGUILayout.LabelField("Durum", mgr.StatusText);

            EditorGUILayout.BeginHorizontal();
            string displayCode = string.IsNullOrEmpty(mgr.JoinCode) ? "------" : mgr.JoinCode;
            EditorGUILayout.LabelField("Oda Kodu", displayCode);
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(mgr.JoinCode)))
            {
                if (GUILayout.Button("Kodu Kopyala", GUILayout.Width(110f)))
                {
                    GUIUtility.systemCopyBuffer = mgr.JoinCode;
                }
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.LabelField("Oyuncular", $"{mgr.PlayerCount}/{mgr.MaxPlayers}");
            EditorGUILayout.LabelField("Taşıma", mgr.ActiveTransportName);

            if (!string.IsNullOrEmpty(mgr.LastError))
            {
                EditorGUILayout.HelpBox(mgr.LastError, MessageType.Error);
            }

            EditorGUILayout.Space(6f);

            string rawCode = EditorGUILayout.TextField("Oda Kodu", joinCodeInput);
            if (rawCode != joinCodeInput)
            {
                joinCodeInput = SanitizeJoinCode(rawCode);
            }

            EditorGUILayout.Space(4f);

            bool actionsDisabled = !Application.isPlaying || mgr.IsBusy;
            EditorGUI.BeginDisabledGroup(actionsDisabled);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Oda Kur (Relay)"))
            {
                _ = mgr.HostByCodeAsync();
            }

            EditorGUI.BeginDisabledGroup(joinCodeInput.Length != MaxCodeLength);
            if (GUILayout.Button("Koda Katıl (Relay)"))
            {
                _ = mgr.JoinByCodeAsync(joinCodeInput);
            }
            EditorGUI.EndDisabledGroup();

            if (GUILayout.Button("Odadan Ayrıl"))
            {
                _ = mgr.LeaveAsync();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUI.EndDisabledGroup();

            EditorGUILayout.Space(6f);

            showDirectLanFoldout = EditorGUILayout.Foldout(showDirectLanFoldout, "LAN Yedek (Direct IP)", true);
            if (showDirectLanFoldout)
            {
                EditorGUI.indentLevel++;
                directIp = EditorGUILayout.TextField("IP Adresi", directIp);
                directPort = Mathf.Clamp(EditorGUILayout.IntField("Port", directPort), 1, 65535);

                EditorGUI.BeginDisabledGroup(actionsDisabled);
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("LAN Host"))
                {
                    mgr.StartDirectHost((ushort)directPort);
                }

                if (GUILayout.Button("LAN Client"))
                {
                    mgr.StartDirectClient(directIp, (ushort)directPort);
                }
                EditorGUILayout.EndHorizontal();
                EditorGUI.EndDisabledGroup();

                EditorGUI.indentLevel--;
            }

            EditorGUILayout.EndVertical();
        }

        void HandleManagerChanged()
        {
            Repaint();
        }

        void HandleStringEvent(string _)
        {
            Repaint();
        }

        static string SanitizeJoinCode(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;

            char[] buffer = new char[MaxCodeLength];
            int count = 0;
            for (int i = 0; i < value.Length && count < MaxCodeLength; i++)
            {
                char c = value[i];
                if (!char.IsLetterOrDigit(c)) continue;

                char upper = char.ToUpperInvariant(c);
                if ((upper >= '0' && upper <= '9') || (upper >= 'A' && upper <= 'Z'))
                {
                    buffer[count++] = upper;
                }
            }

            return count > 0 ? new string(buffer, 0, count) : string.Empty;
        }
    }
}
