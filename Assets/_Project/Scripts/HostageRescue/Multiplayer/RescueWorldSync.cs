using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CQB.Rescue.Coop
{
    [DisallowMultipleComponent]
    public sealed class RescueWorldSync : NetworkBehaviour
    {
        const int MaxSyncedDoors = 32;

        public static RescueWorldSync Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
        }

        public NetworkVariable<int> SharedSeed = new(
            -1,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        // Declared before SyncedMissionState so NGO deserializes the updated
        // final duration before firing SyncedMissionState.OnValueChanged.
        public NetworkVariable<float> SyncedMissionDuration = new(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<byte> SyncedMissionState = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<uint> DoorOpenMask = new(
            0u,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        // Shared menu phase and deadline on the server's unscaled clock.
        public NetworkVariable<Vector2> MenuState = new(Vector2.zero,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public NetworkVariable<int> ConnectedPlayerCount = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public int DoorCount => doors.Count;
        public RescueDoor GetDoor(int index) => (index >= 0 && index < doors.Count) ? doors[index] : null;

        readonly List<RescueDoor> doors = new(MaxSyncedDoors);
        readonly Dictionary<RescueDoor, byte> doorIndices = new(MaxSyncedDoors);
        readonly List<DoorSubscription> doorSubscriptions = new(MaxSyncedDoors);
        readonly List<GameObject> sceneRootsBuffer = new(64);
        readonly List<RescueDoor> tempDoorsBuffer = new(MaxSyncedDoors);

        ScenarioLayout layout;
        MissionController mission;
        NetworkSceneManager hookedSceneManager;
        Coroutine layoutPublishCoroutine;
        int pendingReloadSeed = -1;

        Func<RescueDoor, bool> cachedDoorToggleInterceptor;
        Func<MissionController, bool> cachedMissionBeginInterceptor;
        Func<MissionReportPanel, bool, bool> cachedReloadInterceptor;

        sealed class DoorSubscription
        {
            readonly RescueWorldSync owner;
            readonly RescueDoor door;
            readonly byte index;
            readonly Action<bool> onStarted;
            readonly Action<bool> onCompleted;
            readonly Action<bool> onBlocked;

            public DoorSubscription(RescueWorldSync owner, RescueDoor door, byte index)
            {
                this.owner = owner;
                this.door = door;
                this.index = index;
                onStarted = HandleStarted;
                onCompleted = HandleCompleted;
                onBlocked = HandleBlocked;
                this.door.SwingStarted += onStarted;
                this.door.SwingCompleted += onCompleted;
                this.door.SwingBlocked += onBlocked;
            }

            public void Dispose()
            {
                if (door == null) return;
                door.SwingStarted -= onStarted;
                door.SwingCompleted -= onCompleted;
                door.SwingBlocked -= onBlocked;
            }

            void HandleStarted(bool opening) => owner.OnHostDoorSwingStarted(index, opening);
            void HandleCompleted(bool opening) => owner.OnHostDoorSwingCompleted(index, opening);
            void HandleBlocked(bool opening) => owner.OnHostDoorSwingBlocked(index, opening);
        }

        void Awake()
        {
            EnsureInterceptorsInitialized();
            if (Instance == null)
            {
                Instance = this;
            }
        }

        void EnsureInterceptorsInitialized()
        {
            cachedDoorToggleInterceptor ??= HandleClientDoorToggle;
            cachedMissionBeginInterceptor ??= HandleClientMissionBegin;
            cachedReloadInterceptor ??= HandleReloadIntercept;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            EnsureInterceptorsInitialized();
            Instance = this;

            SharedSeed.OnValueChanged -= OnSharedSeedChanged;
            SharedSeed.OnValueChanged += OnSharedSeedChanged;
            SyncedMissionState.OnValueChanged -= OnMissionStateChanged;
            SyncedMissionState.OnValueChanged += OnMissionStateChanged;
            DoorOpenMask.OnValueChanged -= OnDoorOpenMaskChanged;
            DoorOpenMask.OnValueChanged += OnDoorOpenMaskChanged;
            ConnectedPlayerCount.OnValueChanged -= OnConnectedPlayerCountChanged;
            ConnectedPlayerCount.OnValueChanged += OnConnectedPlayerCountChanged;

            if (IsServer && NetworkManager != null)
            {
                NetworkManager.OnClientConnectedCallback -= OnServerClientRosterChanged;
                NetworkManager.OnClientConnectedCallback += OnServerClientRosterChanged;
                NetworkManager.OnClientDisconnectCallback -= OnServerClientRosterChanged;
                NetworkManager.OnClientDisconnectCallback += OnServerClientRosterChanged;
                UpdateConnectedPlayerCount();
            }

            HookNetworkSceneEvents();
            RefreshSceneBindings();
        }

        public override void OnNetworkDespawn()
        {
            StopLayoutPublishWait();
            SharedSeed.OnValueChanged -= OnSharedSeedChanged;
            SyncedMissionState.OnValueChanged -= OnMissionStateChanged;
            DoorOpenMask.OnValueChanged -= OnDoorOpenMaskChanged;
            ConnectedPlayerCount.OnValueChanged -= OnConnectedPlayerCountChanged;
            if (NetworkManager != null)
            {
                NetworkManager.OnClientConnectedCallback -= OnServerClientRosterChanged;
                NetworkManager.OnClientDisconnectCallback -= OnServerClientRosterChanged;
            }
            UnhookNetworkSceneEvents();
            UnhookSceneBindings();

            if (Instance == this)
            {
                Instance = null;
            }

            base.OnNetworkDespawn();
        }

        public override void OnDestroy()
        {
            StopLayoutPublishWait();
            SharedSeed.OnValueChanged -= OnSharedSeedChanged;
            SyncedMissionState.OnValueChanged -= OnMissionStateChanged;
            DoorOpenMask.OnValueChanged -= OnDoorOpenMaskChanged;
            ConnectedPlayerCount.OnValueChanged -= OnConnectedPlayerCountChanged;
            if (NetworkManager != null)
            {
                NetworkManager.OnClientConnectedCallback -= OnServerClientRosterChanged;
                NetworkManager.OnClientDisconnectCallback -= OnServerClientRosterChanged;
            }
            UnhookNetworkSceneEvents();
            UnhookSceneBindings();

            if (Instance == this)
            {
                Instance = null;
            }

            base.OnDestroy();
        }

        public void RefreshSceneBindings()
        {
            EnsureInterceptorsInitialized();
            StopLayoutPublishWait();
            UnhookSceneBindings();

            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid() || !activeScene.isLoaded) return;

            sceneRootsBuffer.Clear();
            activeScene.GetRootGameObjects(sceneRootsBuffer);

            for (int r = 0; r < sceneRootsBuffer.Count; r++)
            {
                GameObject root = sceneRootsBuffer[r];
                if (layout == null) layout = root.GetComponentInChildren<ScenarioLayout>(true);
                if (mission == null) mission = root.GetComponentInChildren<MissionController>(true);

                tempDoorsBuffer.Clear();
                root.GetComponentsInChildren(true, tempDoorsBuffer);
                for (int d = 0; d < tempDoorsBuffer.Count; d++)
                {
                    RescueDoor door = tempDoorsBuffer[d];
                    if (door != null) doors.Add(door);
                }
            }

            doors.Sort(CompareDoors);
            if (doors.Count > MaxSyncedDoors)
            {
                Debug.LogWarning($"[RescueWorldSync] Scene has {doors.Count} RescueDoors; clamping sync to {MaxSyncedDoors}.", this);
                doors.RemoveRange(MaxSyncedDoors, doors.Count - MaxSyncedDoors);
            }

            for (int i = 0; i < doors.Count; i++)
            {
                doorIndices[doors[i]] = (byte)i;
            }

            if (!IsSpawned) return;

            if (IsServer)
            {
                BindAsServer();
            }
            else
            {
                BindAsClient();
            }
        }

        void BindAsServer()
        {
            if (layout != null)
            {
                if (layout.Ready)
                {
                    pendingReloadSeed = -1;
                    SharedSeed.Value = layout.Current.Seed;
                }
                else if (pendingReloadSeed >= 0)
                {
                    int targetSeed = pendingReloadSeed;
                    pendingReloadSeed = -1;
                    layout.ApplySeed(targetSeed);
                    SharedSeed.Value = layout.Current.Seed;
                }
                else
                {
                    if (SharedSeed.Value < 0) SharedSeed.Value = 0;
                    if (isActiveAndEnabled)
                    {
                        layoutPublishCoroutine = StartCoroutine(PublishSeedWhenLayoutReady());
                    }
                }
            }
            else
            {
                pendingReloadSeed = -1;
            }

            if (mission != null)
            {
                SyncedMissionDuration.Value = mission.Elapsed;
                SyncedMissionState.Value = (byte)mission.State;
                mission.Started += OnHostMissionStarted;
                mission.Finished += OnHostMissionFinished;
            }
            else
            {
                SyncedMissionDuration.Value = 0f;
                SyncedMissionState.Value = (byte)MissionState.Ready;
            }

            DoorOpenMask.Value = ComputeDoorOpenMask();
            for (int i = 0; i < doors.Count; i++)
            {
                doorSubscriptions.Add(new DoorSubscription(this, doors[i], (byte)i));
            }

            MissionReportPanel.ReloadInterceptor = cachedReloadInterceptor;
        }

        void BindAsClient()
        {
            RescueDoor.ToggleInterceptor = cachedDoorToggleInterceptor;
            MissionController.BeginInterceptor = cachedMissionBeginInterceptor;
            MissionReportPanel.ReloadInterceptor = cachedReloadInterceptor;

            if (mission != null)
            {
                mission.SuppressLocalCompletion = true;
            }

            if (layout != null && SharedSeed.Value >= 0 && (!layout.Ready || layout.Current.Seed != SharedSeed.Value))
            {
                layout.ApplySeed(SharedSeed.Value);
            }

            ApplyDoorOpenMask(DoorOpenMask.Value, instant: true);

            if (mission != null && SyncedMissionState.Value > 0)
            {
                mission.ApplyNetworkMissionState((MissionState)SyncedMissionState.Value, SyncedMissionDuration.Value);
            }
        }

        void UnhookSceneBindings()
        {
            for (int i = 0; i < doorSubscriptions.Count; i++)
            {
                doorSubscriptions[i].Dispose();
            }
            doorSubscriptions.Clear();

            if (mission != null)
            {
                mission.Started -= OnHostMissionStarted;
                mission.Finished -= OnHostMissionFinished;
                mission.SuppressLocalCompletion = false;
            }

            if (RescueDoor.ToggleInterceptor == cachedDoorToggleInterceptor)
                RescueDoor.ToggleInterceptor = null;
            if (MissionController.BeginInterceptor == cachedMissionBeginInterceptor)
                MissionController.BeginInterceptor = null;
            if (MissionReportPanel.ReloadInterceptor == cachedReloadInterceptor)
                MissionReportPanel.ReloadInterceptor = null;

            doors.Clear();
            doorIndices.Clear();
            layout = null;
            mission = null;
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

        IEnumerator PublishSeedWhenLayoutReady()
        {
            yield return null;
            layoutPublishCoroutine = null;
            if (IsSpawned && IsServer && layout != null && layout.Ready)
            {
                SharedSeed.Value = layout.Current.Seed;
            }
        }

        void StopLayoutPublishWait()
        {
            if (layoutPublishCoroutine != null)
            {
                StopCoroutine(layoutPublishCoroutine);
                layoutPublishCoroutine = null;
            }
        }

        static int CompareDoors(RescueDoor a, RescueDoor b)
        {
            Vector3 pa = a.transform.position;
            Vector3 pb = b.transform.position;

            int cmp = Mathf.RoundToInt(pa.x * 100f).CompareTo(Mathf.RoundToInt(pb.x * 100f));
            if (cmp != 0) return cmp;

            cmp = Mathf.RoundToInt(pa.z * 100f).CompareTo(Mathf.RoundToInt(pb.z * 100f));
            if (cmp != 0) return cmp;

            cmp = Mathf.RoundToInt(pa.y * 100f).CompareTo(Mathf.RoundToInt(pb.y * 100f));
            if (cmp != 0) return cmp;

            return string.CompareOrdinal(a.name, b.name);
        }

        uint ComputeDoorOpenMask()
        {
            uint mask = 0u;
            int count = Mathf.Min(doors.Count, MaxSyncedDoors);
            for (int i = 0; i < count; i++)
            {
                if (doors[i] != null && doors[i].IsOpen)
                {
                    mask |= 1u << i;
                }
            }
            return mask;
        }

        void ApplyDoorOpenMask(uint mask, bool instant)
        {
            int count = Mathf.Min(doors.Count, MaxSyncedDoors);
            for (int i = 0; i < count; i++)
            {
                RescueDoor door = doors[i];
                if (door == null) continue;
                bool targetOpen = (mask & (1u << i)) != 0u;
                door.ApplyNetworkOpen(targetOpen, instant);
            }
        }

        bool HandleClientDoorToggle(RescueDoor door)
        {
            if (!IsSpawned || IsServer || door == null) return false;
            if (!doorIndices.TryGetValue(door, out byte doorIndex)) return false;
            RequestDoorToggleServerRpc(doorIndex);
            return true;
        }

        bool HandleClientMissionBegin(MissionController controller)
        {
            if (!IsSpawned || IsServer || controller == null || controller != mission) return false;
            RequestBeginMissionServerRpc();
            return true;
        }

        bool HandleReloadIntercept(MissionReportPanel panel, bool different)
        {
            if (!IsSpawned) return false;
            if (IsServer)
            {
                return ReloadSharedMission(different);
            }

            RequestReloadMissionServerRpc(different);
            return true;
        }

        bool ReloadSharedMission(bool different)
        {
            if (!IsSpawned || !IsServer || NetworkManager == null || NetworkManager.SceneManager == null)
                return false;

            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || string.IsNullOrEmpty(scene.name))
                return false;

            int nextSeed = 0;
            if (layout != null)
            {
                nextSeed = different ? layout.NextSeed() : layout.Current.Seed;
            }

            pendingReloadSeed = nextSeed;
            PrepareReloadClientRpc(nextSeed);
            ScenarioLayout.RequestReload(scene.path, nextSeed);

            SceneEventProgressStatus status = NetworkManager.SceneManager.LoadScene(scene.name, LoadSceneMode.Single);
            if (status != SceneEventProgressStatus.Started)
            {
                pendingReloadSeed = -1;
                ScenarioLayout.RequestReload(null, 0);
                Debug.LogWarning($"[RescueWorldSync] Network scene reload failed with status {status}.", this);
                ReloadFailedClientRpc();
                return false;
            }

            return true;
        }

        void OnServerClientRosterChanged(ulong _)
        {
            UpdateConnectedPlayerCount();
        }

        void UpdateConnectedPlayerCount()
        {
            if (!IsSpawned || !IsServer || NetworkManager == null) return;
            ConnectedPlayerCount.Value = NetworkManager.ConnectedClientsIds.Count;
        }

        void OnConnectedPlayerCountChanged(int previousValue, int newValue)
        {
            if (!IsSpawned || IsServer) return;
            RescueSessionManager.Instance?.NotifyStateChanged();
        }

        void OnDoorOpenMaskChanged(uint previousValue, uint newValue)
        {
            if (!IsSpawned || IsServer) return;
            int count = Mathf.Min(doors.Count, MaxSyncedDoors);
            for (int i = 0; i < count; i++)
            {
                RescueDoor door = doors[i];
                if (door == null || door.IsSwinging) continue;
                bool targetOpen = (newValue & (1u << i)) != 0u;
                if (door.IsOpen != targetOpen)
                {
                    door.ApplyNetworkOpen(targetOpen, instant: false);
                }
            }
        }

        void OnHostDoorSwingStarted(byte doorIndex, bool opening)
        {
            if (!IsSpawned || !IsServer) return;
            DoorSwingClientRpc(doorIndex, opening);
        }

        void OnHostDoorSwingCompleted(byte doorIndex, bool opening)
        {
            if (!IsSpawned || !IsServer || doorIndex >= MaxSyncedDoors) return;
            uint mask = DoorOpenMask.Value;
            uint bit = 1u << doorIndex;
            uint updated = opening ? (mask | bit) : (mask & ~bit);
            if (updated != mask)
            {
                DoorOpenMask.Value = updated;
            }
        }

        void OnHostDoorSwingBlocked(byte doorIndex, bool opening)
        {
            if (!IsSpawned || !IsServer) return;
            DoorBlockedClientRpc(doorIndex, !opening);
        }

        void OnHostMissionStarted()
        {
            if (!IsSpawned || !IsServer) return;
            SyncedMissionDuration.Value = 0f;
            SyncedMissionState.Value = (byte)MissionState.Running;
        }

        void OnHostMissionFinished(MissionState state)
        {
            if (!IsSpawned || !IsServer) return;
            float finalDuration = mission != null ? mission.Elapsed : 0f;
            if (mission != null)
            {
                MissionReport r = mission.Report;
                BroadcastMissionReportClientRpc(
                    (byte)state,
                    finalDuration,
                    r.Score,
                    r.Shots,
                    r.Hits,
                    r.PlayerInjuries,
                    r.HostageInjuries,
                    r.DownedPlayers,
                    r.ActivePlayerCount,
                    r.FriendlyFireHits);
            }
            SyncedMissionDuration.Value = finalDuration;
            SyncedMissionState.Value = (byte)state;
        }

        void OnSharedSeedChanged(int previousValue, int newValue)
        {
            if (!IsSpawned || IsServer || newValue < 0 || layout == null) return;
            if (!layout.Ready || layout.Current.Seed != newValue)
            {
                layout.ApplySeed(newValue);
            }
        }

        void OnMissionStateChanged(byte previousValue, byte newValue)
        {
            if (!IsSpawned || IsServer || mission == null) return;
            mission.ApplyNetworkMissionState((MissionState)newValue, SyncedMissionDuration.Value);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestDoorToggleServerRpc(byte doorIndex, RpcParams rpcParams = default)
        {
            if (!RescueCoopPlayer.CanAct(rpcParams.Receive.SenderClientId)) return;
            if (TrainingMenu.Paused) return;
            if (!IsServer) return;
            RescueDoor door = GetDoor(doorIndex);
            if (door == null) return;
            door.Toggle();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestBeginMissionServerRpc()
        {
            if (TrainingMenu.Paused) return;
            if (!IsServer || mission == null) return;
            mission.BeginAuthoritative();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestSetSeedServerRpc(int seed)
        {
            if (TrainingMenu.Paused) return;
            if (!IsServer || layout == null) return;
            if (mission != null && mission.State == MissionState.Running) return;
            int clamped = Mathf.Clamp(seed, 0, ScenarioLayout.MaxSeed);
            layout.ApplySeed(clamped);
            SharedSeed.Value = layout.Current.Seed;
            DoorOpenMask.Value = ComputeDoorOpenMask();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestReloadMissionServerRpc(bool different)
        {
            if (TrainingMenu.Paused) return;
            if (!IsServer) return;
            ReloadSharedMission(different);
        }

        [Rpc(SendTo.NotServer, InvokePermission = RpcInvokePermission.Server)]
        void DoorSwingClientRpc(byte doorIndex, bool opening)
        {
            if (IsServer) return;
            RescueDoor door = GetDoor(doorIndex);
            if (door == null) return;
            door.ApplyNetworkOpen(opening, instant: false);
        }

        [Rpc(SendTo.NotServer, InvokePermission = RpcInvokePermission.Server)]
        void DoorBlockedClientRpc(byte doorIndex, bool revertToOpen)
        {
            if (IsServer) return;
            RescueDoor door = GetDoor(doorIndex);
            if (door == null) return;
            door.ApplyNetworkBlocked(revertToOpen);
        }

        [Rpc(SendTo.NotServer, InvokePermission = RpcInvokePermission.Server)]
        void PrepareReloadClientRpc(int nextSeed)
        {
            if (IsServer) return;
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.IsValid() && !string.IsNullOrEmpty(activeScene.path))
            {
                ScenarioLayout.RequestReload(activeScene.path, nextSeed);
            }
        }

        [Rpc(SendTo.NotServer, InvokePermission = RpcInvokePermission.Server)]
        void BroadcastMissionReportClientRpc(
            byte result,
            float duration,
            int score,
            int shots,
            int hits,
            int playerInjuries,
            int hostageInjuries,
            int downedPlayers,
            int activePlayerCount,
            int friendlyFireHits)
        {
            if (IsServer || mission == null) return;
            mission.Report.ApplyNetworkSummary(
                (MissionState)result,
                duration,
                score,
                shots,
                hits,
                playerInjuries,
                hostageInjuries,
                downedPlayers,
                activePlayerCount,
                friendlyFireHits);
            if (mission.State > MissionState.Running)
                mission.GetComponent<MissionReportPanel>()?.RefreshSummary();
        }

        [Rpc(SendTo.NotServer, InvokePermission = RpcInvokePermission.Server)]
        void ReloadFailedClientRpc()
        {
            if (IsServer) return;
            ScenarioLayout.RequestReload(null, 0);
            MissionReportPanel panel = FindFirstObjectByType<MissionReportPanel>();
            if (panel != null)
            {
                panel.UnlockReloadButtons();
            }
        }
    }
}
