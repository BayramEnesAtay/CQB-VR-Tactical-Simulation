using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace CQB.Rescue.Coop
{
    public struct EnemySnapshot : INetworkSerializable, IEquatable<EnemySnapshot>
    {
        public bool Valid;
        public Vector3 Position;
        public float Yaw;
        public byte Action;
        public float Speed;
        public bool HasAim;
        public Vector3 AimPoint;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Valid);
            if (!Valid) return;
            serializer.SerializeValue(ref Position);
            serializer.SerializeValue(ref Yaw);
            serializer.SerializeValue(ref Action);
            serializer.SerializeValue(ref Speed);
            serializer.SerializeValue(ref HasAim);
            if (HasAim) serializer.SerializeValue(ref AimPoint);
        }

        public bool Equals(EnemySnapshot other)
        {
            if (Valid != other.Valid) return false;
            if (!Valid) return true;
            return Action == other.Action &&
                   HasAim == other.HasAim &&
                   (Position - other.Position).sqrMagnitude <= 0.0004f &&
                   Mathf.Abs(Mathf.DeltaAngle(Yaw, other.Yaw)) <= 0.5f &&
                   Mathf.Abs(Speed - other.Speed) <= 0.05f &&
                   (!HasAim || (AimPoint - other.AimPoint).sqrMagnitude <= 0.01f);
        }
    }

    public struct NpcPoseSnapshot : INetworkSerializable, IEquatable<NpcPoseSnapshot>
    {
        public EnemySnapshot Primary;
        public EnemySnapshot Optional;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Primary);
            serializer.SerializeValue(ref Optional);
        }

        public bool Equals(NpcPoseSnapshot other) =>
            Primary.Equals(other.Primary) && Optional.Equals(other.Optional);
    }

    public struct HostageSnapshot : INetworkSerializable, IEquatable<HostageSnapshot>
    {
        public bool Valid;
        public Vector3 Position;
        public float Yaw;
        public byte State;
        public byte Posture;
        public float Speed;
        public sbyte LeaderSlot;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Valid);
            if (!Valid) return;
            serializer.SerializeValue(ref Position);
            serializer.SerializeValue(ref Yaw);
            serializer.SerializeValue(ref State);
            serializer.SerializeValue(ref Posture);
            serializer.SerializeValue(ref Speed);
            serializer.SerializeValue(ref LeaderSlot);
        }

        public bool Equals(HostageSnapshot other)
        {
            if (Valid != other.Valid) return false;
            if (!Valid) return true;
            return State == other.State &&
                   Posture == other.Posture &&
                   LeaderSlot == other.LeaderSlot &&
                   (Position - other.Position).sqrMagnitude <= 0.0004f &&
                   Mathf.Abs(Mathf.DeltaAngle(Yaw, other.Yaw)) <= 0.5f &&
                   Mathf.Abs(Speed - other.Speed) <= 0.05f;
        }
    }

    /// <summary>
    /// Host-authoritative synchronization for enemies, hostage, and scene-scoped
    /// RemotePlayerProxy instances (slots 0..3) hosted on RescueWorldSync.prefab.
    /// Zero per-NPC NetworkObjects.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RescueNpcSync : NetworkBehaviour
    {
        const int MaxPlayerSlots = 4;
        const float PublishIntervalSeconds = 1f / 12f;
        const float InterpolationSpeed = 14f;
        const float MaxHostageCommandDistance = 2.4f;

        public static RescueNpcSync Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
        }

        public NetworkVariable<NpcPoseSnapshot> NpcPoses = new(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<HostageSnapshot> HostagePose = new(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        readonly RemotePlayerProxy[] slotProxies = new RemotePlayerProxy[MaxPlayerSlots];
        readonly List<SceneTargetProvider> targetProviders = new(4);
        readonly List<GameObject> sceneRootsBuffer = new(64);
        readonly List<SceneTargetProvider> tempProvidersBuffer = new(4);

        ScenarioLayout scenarioLayout;
        MissionController missionController;
        RescueCombatSync combatSync;
        EnemyScenarioActor primaryEnemy;
        EnemyScenarioActor optionalEnemy;
        NavMeshAgent primaryAgent;
        NavMeshAgent optionalAgent;
        HostageDecision hostageDecision;
        HostageNavigation hostageNavigation;
        HostagePoseController hostagePose;
        RescueZone rescueZone;
        Transform hostPlayerTransform;
        Health hostPlayerHealth;

        NetworkSceneManager hookedSceneManager;
        float nextPublishAt;
        sbyte hostageLeaderSlot = -1;
        Func<HostageDecision, bool> cachedHostageInterceptor;
        Action primaryShotHandler;
        Action optionalShotHandler;

        public RemotePlayerProxy GetProxyForSlot(int slot)
        {
            return (slot >= 0 && slot < MaxPlayerSlots) ? slotProxies[slot] : null;
        }

        void Awake()
        {
            if (Instance == null) Instance = this;
            cachedHostageInterceptor = HandleClientHostageToggle;
            primaryShotHandler = () => OnHostEnemyShot(0);
            optionalShotHandler = () => OnHostEnemyShot(1);
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            Instance = this;
            combatSync = GetComponent<RescueCombatSync>();

            RescueCoopPlayer.RosterChanged -= RebuildRemoteProxies;
            RescueCoopPlayer.RosterChanged += RebuildRemoteProxies;

            HookNetworkSceneEvents();
            RefreshSceneBindings();
        }

        public override void OnNetworkDespawn()
        {
            RescueCoopPlayer.RosterChanged -= RebuildRemoteProxies;
            UnhookNetworkSceneEvents();
            UnhookSceneBindings();
            DestroyAllRemoteProxies();

            if (Instance == this) Instance = null;
            base.OnNetworkDespawn();
        }

        public override void OnDestroy()
        {
            RescueCoopPlayer.RosterChanged -= RebuildRemoteProxies;
            UnhookNetworkSceneEvents();
            UnhookSceneBindings();
            DestroyAllRemoteProxies();

            if (Instance == this) Instance = null;
            base.OnDestroy();
        }

        public void RefreshSceneBindings()
        {
            UnhookSceneBindings();
            DestroyAllRemoteProxies();

            combatSync = combatSync != null ? combatSync : GetComponent<RescueCombatSync>();
            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid() || !activeScene.isLoaded) return;

            sceneRootsBuffer.Clear();
            activeScene.GetRootGameObjects(sceneRootsBuffer);
            targetProviders.Clear();

            for (int r = 0; r < sceneRootsBuffer.Count; r++)
            {
                GameObject root = sceneRootsBuffer[r];
                if (scenarioLayout == null) scenarioLayout = root.GetComponentInChildren<ScenarioLayout>(true);
                if (missionController == null) missionController = root.GetComponentInChildren<MissionController>(true);
                if (rescueZone == null) rescueZone = root.GetComponentInChildren<RescueZone>(true);

                tempProvidersBuffer.Clear();
                root.GetComponentsInChildren(true, tempProvidersBuffer);
                for (int p = 0; p < tempProvidersBuffer.Count; p++)
                {
                    if (tempProvidersBuffer[p] != null && !targetProviders.Contains(tempProvidersBuffer[p]))
                    {
                        targetProviders.Add(tempProvidersBuffer[p]);
                    }
                }
            }

            if (missionController != null)
            {
                hostPlayerHealth = missionController.player;
                hostPlayerTransform = hostPlayerHealth != null ? hostPlayerHealth.transform : null;
            }

            if (scenarioLayout != null)
            {
                primaryEnemy = scenarioLayout.primary != null ? scenarioLayout.primary.GetComponent<EnemyScenarioActor>() : null;
                optionalEnemy = scenarioLayout.optional != null ? scenarioLayout.optional.GetComponent<EnemyScenarioActor>() : null;
                primaryAgent = primaryEnemy != null ? primaryEnemy.GetComponent<NavMeshAgent>() : null;
                optionalAgent = optionalEnemy != null ? optionalEnemy.GetComponent<NavMeshAgent>() : null;
            }

            if (rescueZone != null && rescueZone.hostage != null)
            {
                hostageDecision = rescueZone.hostage;
                hostageNavigation = hostageDecision.GetComponent<HostageNavigation>();
                hostagePose = hostageDecision.GetComponent<HostagePoseController>();
            }

            if (!IsSpawned) return;

            if (IsServer)
            {
                if (primaryEnemy != null)
                {
                    primaryEnemy.SetNetworkProxyMode(false);
                    primaryEnemy.ShotFired -= primaryShotHandler;
                    primaryEnemy.ShotFired += primaryShotHandler;
                }
                if (optionalEnemy != null)
                {
                    optionalEnemy.SetNetworkProxyMode(false);
                    optionalEnemy.ShotFired -= optionalShotHandler;
                    optionalEnemy.ShotFired += optionalShotHandler;
                }
                if (hostageNavigation != null) hostageNavigation.SetNetworkProxyMode(false);
                if (rescueZone != null) rescueZone.SuppressLocalRescue = false;
                if (hostageDecision != null)
                {
                    hostageDecision.Changed -= OnHostHostageStateChanged;
                    hostageDecision.Changed += OnHostHostageStateChanged;
                }
                nextPublishAt = 0f;
            }
            else
            {
                if (primaryEnemy != null) primaryEnemy.SetNetworkProxyMode(true);
                if (optionalEnemy != null) optionalEnemy.SetNetworkProxyMode(true);
                if (hostageNavigation != null) hostageNavigation.SetNetworkProxyMode(true);
                if (rescueZone != null) rescueZone.SuppressLocalRescue = true;
                HostageDecision.CommandInterceptor = cachedHostageInterceptor;
            }

            RebuildRemoteProxies();
        }

        void UnhookSceneBindings()
        {
            if (primaryEnemy != null)
            {
                primaryEnemy.ShotFired -= primaryShotHandler;
                primaryEnemy.SetNetworkProxyMode(false);
            }
            if (optionalEnemy != null)
            {
                optionalEnemy.ShotFired -= optionalShotHandler;
                optionalEnemy.SetNetworkProxyMode(false);
            }
            if (hostageNavigation != null)
            {
                hostageNavigation.SetNetworkProxyMode(false);
                if (hostPlayerTransform != null) hostageNavigation.SetFollowTarget(hostPlayerTransform);
            }
            if (rescueZone != null) rescueZone.SuppressLocalRescue = false;
            if (hostageDecision != null) hostageDecision.Changed -= OnHostHostageStateChanged;
            if (HostageDecision.CommandInterceptor == cachedHostageInterceptor)
                HostageDecision.CommandInterceptor = null;

            primaryEnemy = null;
            optionalEnemy = null;
            primaryAgent = null;
            optionalAgent = null;
            hostageDecision = null;
            hostageNavigation = null;
            hostagePose = null;
            rescueZone = null;
            scenarioLayout = null;
            missionController = null;
            hostPlayerTransform = null;
            hostPlayerHealth = null;
            hostageLeaderSlot = -1;
            targetProviders.Clear();
        }

        void RebuildRemoteProxies()
        {
            if (!IsSpawned) return;

            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid() || !activeScene.isLoaded) return;

            bool[] activeSlots = new bool[MaxPlayerSlots];
            var players = RescueCoopPlayer.ActivePlayers;
            for (int i = 0; i < players.Count; i++)
            {
                RescueCoopPlayer coop = players[i];
                if (coop == null || !coop.IsSpawned || coop.IsOwner) continue;
                int slot = coop.SlotIndex.Value;
                if (slot < 0 || slot >= MaxPlayerSlots) continue;
                activeSlots[slot] = true;

                RemotePlayerProxy proxy = slotProxies[slot];
                if (proxy == null || proxy.gameObject.scene != activeScene)
                {
                    DestroyProxyAt(slot);
                    proxy = CreateProxy(activeScene, slot, coop);
                    slotProxies[slot] = proxy;
                }
                else
                {
                    proxy.Bind(slot, coop);
                }

                RegisterProxyIntegrations(slot, proxy);
            }

            for (int slot = 0; slot < MaxPlayerSlots; slot++)
            {
                if (!activeSlots[slot] && slotProxies[slot] != null)
                {
                    DestroyProxyAt(slot);
                }
            }

            if (IsServer && hostageLeaderSlot >= 0 && hostageLeaderSlot != 0)
            {
                RemotePlayerProxy leaderProxy = GetProxyForSlot(hostageLeaderSlot);
                if (leaderProxy == null)
                {
                    ReleaseHostageLeader();
                }
            }
        }

        RemotePlayerProxy CreateProxy(Scene targetScene, int slot, RescueCoopPlayer source)
        {
            GameObject go = new($"RemotePlayerProxy_Slot{slot}");
            if (go.scene != targetScene)
            {
                SceneManager.MoveGameObjectToScene(go, targetScene);
            }

            RemotePlayerProxy proxy = go.AddComponent<RemotePlayerProxy>();
            proxy.Bind(slot, source);
            return proxy;
        }

        void RegisterProxyIntegrations(int slot, RemotePlayerProxy proxy)
        {
            if (proxy == null) return;

            if (IsServer)
            {
                for (int i = 0; i < targetProviders.Count; i++)
                {
                    if (targetProviders[i] != null)
                    {
                        targetProviders[i].RegisterExtraTarget(proxy.transform, proxy.AimPoint);
                    }
                }

                if (missionController != null && proxy.Health != null)
                {
                    missionController.RegisterTeamPlayer(proxy.Health);
                }
            }

            if (combatSync != null && proxy.Health != null)
            {
                combatSync.RegisterRemotePlayerHealth(slot, proxy.Health);
            }
        }

        void DestroyProxyAt(int slot)
        {
            RemotePlayerProxy proxy = slotProxies[slot];
            slotProxies[slot] = null;
            if (proxy == null) return;

            for (int i = 0; i < targetProviders.Count; i++)
            {
                if (targetProviders[i] != null)
                {
                    targetProviders[i].UnregisterExtraTarget(proxy.transform);
                }
            }

            if (missionController != null && proxy.Health != null)
            {
                missionController.UnregisterTeamPlayer(proxy.Health);
            }

            if (combatSync != null)
            {
                combatSync.UnregisterRemotePlayerHealth(slot);
            }

            if (IsServer && hostageLeaderSlot == slot)
            {
                ReleaseHostageLeader();
            }

            Destroy(proxy.gameObject);
        }

        void DestroyAllRemoteProxies()
        {
            for (int slot = 0; slot < MaxPlayerSlots; slot++)
            {
                DestroyProxyAt(slot);
            }
        }

        void Update()
        {
            if (TrainingMenu.Paused) return;
            if (!IsSpawned) return;

            if (IsServer)
            {
                UpdateServer();
            }
            else
            {
                UpdateClient();
            }
        }

        void UpdateServer()
        {
            if (hostageDecision != null && hostageDecision.State == HostageState.Following && hostageLeaderSlot > 0)
            {
                RemotePlayerProxy leader = GetProxyForSlot(hostageLeaderSlot);
                if (leader == null || leader.Health == null || !leader.Health.IsAlive)
                {
                    ReleaseHostageLeader();
                }
            }

            float now = Time.unscaledTime;
            if (now < nextPublishAt) return;
            nextPublishAt = now + PublishIntervalSeconds;

            NpcPoseSnapshot npcSnapshot = new()
            {
                Primary = CaptureEnemy(primaryEnemy, primaryAgent),
                Optional = CaptureEnemy(optionalEnemy, optionalAgent)
            };

            if (!NpcPoses.Value.Equals(npcSnapshot))
            {
                NpcPoses.Value = npcSnapshot;
            }

            HostageSnapshot hostageSnapshot = CaptureHostage();
            if (!HostagePose.Value.Equals(hostageSnapshot))
            {
                HostagePose.Value = hostageSnapshot;
            }
        }

        void UpdateClient()
        {
            float t = Mathf.Clamp01(Time.deltaTime * InterpolationSpeed);

            NpcPoseSnapshot npc = NpcPoses.Value;
            ApplyEnemySnapshot(primaryEnemy, npc.Primary, t);
            ApplyEnemySnapshot(optionalEnemy, npc.Optional, t);
            ApplyHostageSnapshot(HostagePose.Value, t);
        }

        static EnemySnapshot CaptureEnemy(EnemyScenarioActor actor, NavMeshAgent agent)
        {
            if (actor == null || !actor.gameObject.activeInHierarchy)
            {
                return default;
            }

            float speed = 0f;
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                Vector3 v = agent.velocity;
                speed = Mathf.Sqrt(v.x * v.x + v.z * v.z);
            }

            EnemyAction action = actor.CurrentAction;
            bool hasAim = action == EnemyAction.Engage || action == EnemyAction.Observe;
            return new EnemySnapshot
            {
                Valid = true,
                Position = actor.transform.position,
                Yaw = actor.transform.eulerAngles.y,
                Action = (byte)action,
                Speed = speed,
                HasAim = hasAim,
                AimPoint = hasAim ? actor.CurrentAimPoint : Vector3.zero
            };
        }

        static void ApplyEnemySnapshot(EnemyScenarioActor actor, in EnemySnapshot snapshot, float t)
        {
            if (actor == null || !snapshot.Valid) return;

            Transform tr = actor.transform;
            tr.position = Vector3.Lerp(tr.position, snapshot.Position, t);
            Quaternion targetRot = Quaternion.Euler(0f, snapshot.Yaw, 0f);
            tr.rotation = Quaternion.Slerp(tr.rotation, targetRot, t);
            actor.ApplyNetworkVisualState((EnemyAction)snapshot.Action, snapshot.Speed, snapshot.AimPoint, snapshot.HasAim);
        }

        HostageSnapshot CaptureHostage()
        {
            if (hostageDecision == null || !hostageDecision.gameObject.activeInHierarchy)
            {
                return default;
            }

            return new HostageSnapshot
            {
                Valid = true,
                Position = hostageDecision.transform.position,
                Yaw = hostageDecision.transform.eulerAngles.y,
                State = (byte)hostageDecision.State,
                Posture = (byte)(hostagePose != null ? hostagePose.CurrentPosture : 0),
                Speed = hostageNavigation != null ? hostageNavigation.CurrentPlanarSpeed : 0f,
                LeaderSlot = hostageLeaderSlot
            };
        }

        void ApplyHostageSnapshot(in HostageSnapshot snapshot, float t)
        {
            if (hostageDecision == null || !snapshot.Valid) return;

            Transform tr = hostageDecision.transform;
            tr.position = Vector3.Lerp(tr.position, snapshot.Position, t);
            Quaternion targetRot = Quaternion.Euler(0f, snapshot.Yaw, 0f);
            tr.rotation = Quaternion.Slerp(tr.rotation, targetRot, t);

            HostageState state = (HostageState)snapshot.State;
            if (hostageDecision.State != state)
            {
                hostageDecision.ApplyNetworkState(state);
            }

            if (hostagePose != null)
            {
                hostagePose.ApplyNetworkPosture(snapshot.Posture);
            }

            if (hostageNavigation != null)
            {
                hostageNavigation.ApplyNetworkSpeed(snapshot.Speed);
            }
        }

        void OnHostEnemyShot(byte enemyIndex)
        {
            if (!IsSpawned || !IsServer) return;
            BroadcastEnemyShotClientRpc(enemyIndex);
        }

        void OnHostHostageStateChanged(HostageState nextState)
        {
            if (!IsSpawned || !IsServer) return;

            if (nextState != HostageState.Following)
            {
                hostageLeaderSlot = -1;
            }
            else if (hostageLeaderSlot < 0)
            {
                hostageLeaderSlot = 0;
                if (hostageNavigation != null && hostPlayerTransform != null)
                {
                    hostageNavigation.SetFollowTarget(hostPlayerTransform);
                }
            }
        }

        void ReleaseHostageLeader()
        {
            hostageLeaderSlot = -1;
            if (hostageNavigation != null && hostPlayerTransform != null)
            {
                hostageNavigation.SetFollowTarget(hostPlayerTransform);
            }
            if (hostageDecision != null && hostageDecision.State == HostageState.Following)
            {
                hostageDecision.ApplyNetworkState(HostageState.Waiting);
            }
        }

        bool HandleClientHostageToggle(HostageDecision decision)
        {
            if (!IsSpawned || IsServer || decision != hostageDecision) return false;
            RequestHostageToggleServerRpc();
            return true;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestHostageToggleServerRpc(RpcParams rpcParams = default)
        {
            if (TrainingMenu.Paused) return;
            if (!IsSpawned || !IsServer || hostageDecision == null) return;
            if (hostageDecision.State == HostageState.Rescued || hostageDecision.State == HostageState.Incapacitated) return;

            ulong senderId = rpcParams.Receive.SenderClientId;
            if (!TryResolveSenderPlayer(senderId, out int slot, out Transform followTarget, out Health playerHealth, out Vector3 bodyPos))
                return;

            if (playerHealth != null && !playerHealth.IsAlive) return;

            Vector3 hp = hostageDecision.transform.position;
            float dx = bodyPos.x - hp.x;
            float dz = bodyPos.z - hp.z;
            if (dx * dx + dz * dz > MaxHostageCommandDistance * MaxHostageCommandDistance)
                return;

            if (hostageDecision.State == HostageState.Following && hostageLeaderSlot != slot)
            {
                hostageLeaderSlot = (sbyte)slot;
                if (hostageNavigation != null && followTarget != null)
                {
                    hostageNavigation.SetFollowTarget(followTarget);
                }
                return;
            }

            bool willFollow = hostageDecision.State != HostageState.Following;
            if (willFollow)
            {
                hostageLeaderSlot = (sbyte)slot;
                if (hostageNavigation != null && followTarget != null)
                {
                    hostageNavigation.SetFollowTarget(followTarget);
                }
            }
            else
            {
                hostageLeaderSlot = -1;
            }

            hostageDecision.ToggleFollowAuthoritative();
        }

        bool TryResolveSenderPlayer(
            ulong senderId,
            out int slot,
            out Transform followTarget,
            out Health health,
            out Vector3 bodyPosition)
        {
            slot = -1;
            followTarget = null;
            health = null;
            bodyPosition = default;

            if (NetworkManager != null && senderId == NetworkManager.ServerClientId)
            {
                slot = 0;
                followTarget = hostPlayerTransform;
                health = hostPlayerHealth;
                bodyPosition = hostPlayerTransform != null ? hostPlayerTransform.position : Vector3.zero;
                return followTarget != null;
            }

            if (NetworkManager != null &&
                NetworkManager.ConnectedClients.TryGetValue(senderId, out NetworkClient client) &&
                client.PlayerObject != null &&
                client.PlayerObject.TryGetComponent(out RescueCoopPlayer coop))
            {
                slot = coop.SlotIndex.Value;
                RemotePlayerProxy proxy = GetProxyForSlot(slot);
                if (proxy != null)
                {
                    followTarget = proxy.transform;
                    health = proxy.Health;
                    bodyPosition = proxy.transform.position;
                    return true;
                }
            }

            return false;
        }

        [Rpc(SendTo.NotServer, InvokePermission = RpcInvokePermission.Server)]
        void BroadcastEnemyShotClientRpc(byte enemyIndex)
        {
            if (IsServer) return;
            EnemyScenarioActor actor = enemyIndex == 0 ? primaryEnemy : optionalEnemy;
            if (actor != null) actor.PlayNetworkShot();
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
    }
}
