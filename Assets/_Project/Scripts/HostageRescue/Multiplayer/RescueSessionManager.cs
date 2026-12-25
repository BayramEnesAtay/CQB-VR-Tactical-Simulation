using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace CQB.Rescue.Coop
{
    [DisallowMultipleComponent]
    public sealed class RescueSessionManager : MonoBehaviour
    {
        public static RescueSessionManager Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
        }

        public RescueMultiplayerConfig config;
        public NetworkManager networkManager;

        ISession activeSession;
        bool callbacksHooked;
        bool isBusy;
        bool isLeaving;
        bool isDuplicate;

        public string StatusText { get; private set; } = "Tek Oyunculu";
        public string JoinCode { get; private set; } = string.Empty;
        public string LastError { get; private set; } = string.Empty;
        public bool IsHost => networkManager != null && networkManager.IsHost;
        public bool IsClient => networkManager != null && networkManager.IsClient;
        public bool IsConnected => networkManager != null && (networkManager.IsHost || networkManager.IsConnectedClient);
        public bool IsBusy => isBusy || isLeaving;
        public int MaxPlayers => config != null ? Mathf.Clamp(config.maxPlayers, 2, 4) : 4;

        public int PlayerCount => networkManager != null && networkManager.IsListening
            ? (networkManager.IsServer
                ? networkManager.ConnectedClientsIds.Count
                : (activeSession != null
                    ? activeSession.PlayerCount
                    : (networkManager.IsConnectedClient ? 1 : 0)))
            : 0;

        public string ActiveTransportName { get; private set; } = "None";

        public event Action StateChanged;
        public event Action<string> JoinCodeChanged;
        public event Action<string> ErrorOccurred;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                isDuplicate = true;
                Destroy(gameObject);
                return;
            }

            Instance = this;
            ResolveNetworkManager();
        }

        void OnEnable()
        {
            if (isDuplicate) return;
            ResolveNetworkManager();
            HookNetworkCallbacks();
        }

        void OnDisable()
        {
            if (isDuplicate) return;
            UnhookNetworkCallbacks();
        }

        void OnDestroy()
        {
            if (isDuplicate) return;

            if (Instance == this)
            {
                Instance = null;
            }

            UnhookNetworkCallbacks();
            UnhookSessionCallbacks(activeSession);
            activeSession = null;

            if (networkManager != null && networkManager.IsListening)
            {
                networkManager.Shutdown();
            }
        }

        void OnApplicationQuit()
        {
            if (isDuplicate) return;

            UnhookNetworkCallbacks();
            UnhookSessionCallbacks(activeSession);
            activeSession = null;

            if (networkManager != null && networkManager.IsListening)
            {
                networkManager.Shutdown();
            }
        }

        public async Task EnsureServicesSignedInAsync()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                await UnityServices.InitializeAsync();
            }

            if (!AuthenticationService.Instance.IsSignedIn)
            {
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
            }
        }

        public async Task<bool> HostByCodeAsync(int maxPlayers = 0)
        {
            if (IsBusy) return false;
            if (!ResolveNetworkManager())
            {
                ReportError("NetworkManager bulunamadı.");
                return false;
            }

            HookNetworkCallbacks();

            if (activeSession != null || networkManager.IsListening)
            {
                await LeaveAsync();
            }

            isBusy = true;
            LastError = string.Empty;
            StatusText = "Bağlanıyor...";
            NotifyStateChanged();

            try
            {
                await EnsureServicesSignedInAsync();

                int requestedMax = maxPlayers > 0 ? Mathf.Clamp(maxPlayers, 2, 4) : MaxPlayers;

                // In com.unity.services.multiplayer 2.6.0, SessionOptions.WithRelayNetwork()
                // uses the default GameObjectsNetcodeNetworkHandler (via NetworkModule), which
                // configures UnityTransport with RelayServerData and automatically starts
                // NetworkManager.Singleton.StartHost() on create and StartClient() on join.
                // Never call NetworkManager.StartHost()/StartClient() manually after this.
                var options = new SessionOptions
                {
                    MaxPlayers = requestedMax
                }.WithRelayNetwork();

                IHostSession created = await MultiplayerService.Instance.CreateSessionAsync(options);
                AttachSession(created);

                ActiveTransportName = "Relay";
                StatusText = "Oda Hazır";
                SetJoinCode(created.Code ?? string.Empty);
                return true;
            }
            catch (Exception ex)
            {
                ReportError(ex.Message);
                return false;
            }
            finally
            {
                isBusy = false;
                NotifyStateChanged();
            }
        }

        public async Task<bool> JoinByCodeAsync(string joinCode)
        {
            if (IsBusy) return false;
            if (string.IsNullOrWhiteSpace(joinCode))
            {
                ReportError("Oda kodu boş olamaz.");
                return false;
            }

            if (!ResolveNetworkManager())
            {
                ReportError("NetworkManager bulunamadı.");
                return false;
            }

            HookNetworkCallbacks();

            if (activeSession != null || networkManager.IsListening)
            {
                await LeaveAsync();
            }

            string normalizedCode = joinCode.Trim().ToUpperInvariant();
            isBusy = true;
            LastError = string.Empty;
            StatusText = "Bağlanıyor...";
            NotifyStateChanged();

            try
            {
                await EnsureServicesSignedInAsync();

                // JoinSessionByCodeAsync reads the Relay metadata from the session and
                // automatically invokes NetworkManager.Singleton.StartClient() through
                // GameObjectsNetcodeNetworkHandler.
                ISession joined = await MultiplayerService.Instance.JoinSessionByCodeAsync(normalizedCode);
                AttachSession(joined);

                ActiveTransportName = "Relay";
                StatusText = "Bağlandı";
                SetJoinCode(!string.IsNullOrEmpty(joined.Code) ? joined.Code : normalizedCode);
                return true;
            }
            catch (Exception ex)
            {
                ReportError(ex.Message);
                return false;
            }
            finally
            {
                isBusy = false;
                NotifyStateChanged();
            }
        }

        public bool StartDirectHost(ushort port = 0)
        {
            if (IsBusy) return false;
            if (!TryGetUnityTransport(out UnityTransport transport))
            {
                ReportError("UnityTransport bulunamadı.");
                return false;
            }

            HookNetworkCallbacks();

            if (activeSession != null)
            {
                UnhookSessionCallbacks(activeSession);
                activeSession = null;
            }

            if (networkManager.IsListening)
            {
                networkManager.Shutdown();
            }

            ushort listenPort = port != 0 ? port : (config != null ? config.defaultDirectPort : (ushort)7777);
            transport.SetConnectionData("127.0.0.1", listenPort, "0.0.0.0");

            LastError = string.Empty;
            if (!networkManager.StartHost())
            {
                ReportError("Direct host başlatılamadı.");
                return false;
            }

            ActiveTransportName = "Direct";
            StatusText = "Oda Hazır";
            SetJoinCode($"LAN:{listenPort}");
            NotifyStateChanged();
            return true;
        }

        public bool StartDirectClient(string address, ushort port = 0)
        {
            if (IsBusy) return false;
            if (!TryGetUnityTransport(out UnityTransport transport))
            {
                ReportError("UnityTransport bulunamadı.");
                return false;
            }

            HookNetworkCallbacks();

            if (activeSession != null)
            {
                UnhookSessionCallbacks(activeSession);
                activeSession = null;
            }

            if (networkManager.IsListening)
            {
                networkManager.Shutdown();
            }

            string targetAddress = string.IsNullOrWhiteSpace(address) ? "127.0.0.1" : address.Trim();
            ushort targetPort = port != 0 ? port : (config != null ? config.defaultDirectPort : (ushort)7777);
            transport.SetConnectionData(targetAddress, targetPort);

            LastError = string.Empty;
            if (!networkManager.StartClient())
            {
                ReportError("Direct istemci başlatılamadı.");
                return false;
            }

            ActiveTransportName = "Direct";
            StatusText = networkManager.IsConnectedClient ? "Bağlandı" : "Bağlanıyor...";
            SetJoinCode($"{targetAddress}:{targetPort}");
            NotifyStateChanged();
            return true;
        }

        public async Task LeaveAsync()
        {
            if (isLeaving) return;
            isLeaving = true;

            try
            {
                ISession sessionToLeave = activeSession;
                activeSession = null;
                UnhookSessionCallbacks(sessionToLeave);

                if (sessionToLeave != null)
                {
                    try
                    {
                        if (sessionToLeave.IsHost)
                        {
                            await sessionToLeave.AsHost().DeleteAsync();
                        }
                        else
                        {
                            await sessionToLeave.LeaveAsync();
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[RescueSessionManager] Session leave warning: {ex.Message}", this);
                    }
                }

                if (networkManager != null && networkManager.IsListening)
                {
                    networkManager.Shutdown();
                }

                ActiveTransportName = "None";
                LastError = string.Empty;
                StatusText = "Tek Oyunculu";
                SetJoinCode(string.Empty);
                NotifyStateChanged();
            }
            finally
            {
                isLeaving = false;
            }
        }

        bool ResolveNetworkManager()
        {
            if (networkManager == null)
            {
                networkManager = GetComponent<NetworkManager>();
            }

            if (networkManager == null)
            {
                networkManager = NetworkManager.Singleton;
            }

            return networkManager != null;
        }

        bool TryGetUnityTransport(out UnityTransport transport)
        {
            transport = null;
            if (!ResolveNetworkManager()) return false;

            if (networkManager.NetworkConfig != null)
            {
                transport = networkManager.NetworkConfig.NetworkTransport as UnityTransport;
            }

            if (transport == null)
            {
                transport = networkManager.GetComponent<UnityTransport>();
            }

            return transport != null;
        }

        void HookNetworkCallbacks()
        {
            if (networkManager == null) return;

            networkManager.OnClientConnectedCallback -= OnClientConnected;
            networkManager.OnClientConnectedCallback += OnClientConnected;
            networkManager.OnClientDisconnectCallback -= OnClientDisconnected;
            networkManager.OnClientDisconnectCallback += OnClientDisconnected;
            callbacksHooked = true;
        }

        void UnhookNetworkCallbacks()
        {
            if (!callbacksHooked || networkManager == null) return;

            networkManager.OnClientConnectedCallback -= OnClientConnected;
            networkManager.OnClientDisconnectCallback -= OnClientDisconnected;
            callbacksHooked = false;
        }

        void AttachSession(ISession session)
        {
            UnhookSessionCallbacks(activeSession);
            activeSession = session;
            if (activeSession == null) return;

            activeSession.Changed -= OnSessionChanged;
            activeSession.Changed += OnSessionChanged;
            activeSession.RemovedFromSession -= OnRemovedFromSession;
            activeSession.RemovedFromSession += OnRemovedFromSession;
            activeSession.Deleted -= OnRemovedFromSession;
            activeSession.Deleted += OnRemovedFromSession;
        }

        void UnhookSessionCallbacks(ISession session)
        {
            if (session == null) return;

            session.Changed -= OnSessionChanged;
            session.RemovedFromSession -= OnRemovedFromSession;
            session.Deleted -= OnRemovedFromSession;
        }

        void OnClientConnected(ulong clientId)
        {
            if (networkManager != null && clientId == networkManager.LocalClientId && !networkManager.IsHost)
            {
                StatusText = "Bağlandı";
            }

            NotifyStateChanged();
        }

        void OnClientDisconnected(ulong clientId)
        {
            if (networkManager != null && clientId == networkManager.LocalClientId && !isLeaving)
            {
                if (!networkManager.IsListening)
                {
                    ActiveTransportName = "None";
                    StatusText = "Tek Oyunculu";
                    SetJoinCode(string.Empty);
                }
            }

            NotifyStateChanged();
        }

        void OnSessionChanged()
        {
            if (activeSession != null && !string.IsNullOrEmpty(activeSession.Code) && activeSession.Code != JoinCode)
            {
                SetJoinCode(activeSession.Code);
            }

            NotifyStateChanged();
        }

        void OnRemovedFromSession()
        {
            if (isLeaving) return;

            UnhookSessionCallbacks(activeSession);
            activeSession = null;

            if (networkManager != null && networkManager.IsListening)
            {
                networkManager.Shutdown();
            }

            ActiveTransportName = "None";
            StatusText = "Tek Oyunculu";
            SetJoinCode(string.Empty);
            NotifyStateChanged();
        }

        void SetJoinCode(string value)
        {
            string normalized = value ?? string.Empty;
            if (JoinCode == normalized) return;

            JoinCode = normalized;
            JoinCodeChanged?.Invoke(JoinCode);
        }

        void ReportError(string message)
        {
            LastError = string.IsNullOrEmpty(message) ? "Bilinmeyen ağ hatası." : message;
            StatusText = "Hata";
            ActiveTransportName = "None";
            ErrorOccurred?.Invoke(LastError);
            NotifyStateChanged();
        }

        void NotifyStateChanged()
        {
            StateChanged?.Invoke();
        }
    }
}
