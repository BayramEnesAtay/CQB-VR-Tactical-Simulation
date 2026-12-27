using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace CQB.Rescue.Coop
{
    [DisallowMultipleComponent]
    public sealed class RescueCombatSync : NetworkBehaviour
    {
        public const byte TargetIdHostage = 0;
        public const byte TargetIdPrimaryEnemy = 1;
        public const byte TargetIdOptionalEnemy = 2;
        public const byte TargetIdPlayerBase = 10;

        private const int AudioPoolSize = 4;
        private const int MaxPlayerSlots = 4;
        private const float MinShotIntervalSeconds = 0.04f;
        private const float MinRange = 1f;
        private const float MaxRange = 150f;
        private const float MinSpeed = 10f;
        private const float MaxSpeed = 150f;

        private const byte DeceasedBitHostage = 1 << 0;
        private const byte DeceasedBitPrimary = 1 << 1;
        private const byte DeceasedBitOptional = 1 << 2;
        private const byte DeceasedBitPlayerBase = 1 << 3;

        public static RescueCombatSync Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        private AudioSource[] audioPool;
        private int nextAudioIndex;
        private AudioClip cachedShotClip;
        private AudioMixerGroup cachedMixerGroup;
        private float cachedShotVolume = 0.18f;
        private float cachedShotPitch = 1f;

        private MissionController missionController;
        private ScenarioLayout scenarioLayout;
        private Health hostageHealth;
        private Health primaryHealth;
        private Health optionalHealth;
        private Health localPlayerHealth;
        private int cachedLocalPlayerSlot = -1;
        private Scene boundScene;
        private byte replicatedDeceasedMask;
        private bool serverHealthEventsHooked;

        private readonly ulong[] slotClientIds = new ulong[MaxPlayerSlots];
        private readonly bool[] slotOccupied = new bool[MaxPlayerSlots];
        private readonly float[] lastShotTimes = new float[MaxPlayerSlots];
        private readonly Health[] playerSlotHealths = new Health[MaxPlayerSlots];
        private readonly Action[] playerSlotDepletedHandlers = new Action[MaxPlayerSlots];

        private NetworkSceneManager subscribedSceneManager;
        private Func<Scene, bool> deferDamageDelegate;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }

            for (int i = 0; i < MaxPlayerSlots; i++)
            {
                int slot = i;
                playerSlotDepletedHandlers[i] = () => OnPlayerSlotDepleted(slot);
            }

            deferDamageDelegate = IsActiveRescueScene;
            InitializeAudioPool();
        }

        public void RegisterRemotePlayerHealth(int slot, Health health)
        {
            if (slot < 0 || slot >= MaxPlayerSlots || health == null) return;
            if (playerSlotHealths[slot] == health) return;
            UnregisterRemotePlayerHealth(slot);

            playerSlotHealths[slot] = health;
            if (IsSpawned && IsServer)
            {
                health.Depleted -= playerSlotDepletedHandlers[slot];
                health.Depleted += playerSlotDepletedHandlers[slot];
            }
        }

        public void UnregisterRemotePlayerHealth(int slot)
        {
            if (slot < 0 || slot >= MaxPlayerSlots) return;
            Health existing = playerSlotHealths[slot];
            playerSlotHealths[slot] = null;
            if (existing != null)
            {
                existing.Depleted -= playerSlotDepletedHandlers[slot];
            }
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            Instance = this;
            ResetRateLimiter();
            RefreshSceneBindings();
            HookSceneManagerEvents();

            if (IsServer)
            {
                if (WeaponProjectileFlight.DeferGameplayDamageToAuthority == deferDamageDelegate)
                {
                    WeaponProjectileFlight.DeferGameplayDamageToAuthority = null;
                }

                WeaponProjectileFlight.ShotTrajectoryLaunched -= OnHostShotTrajectoryLaunched;
                WeaponProjectileFlight.ShotTrajectoryLaunched += OnHostShotTrajectoryLaunched;
                Health.InjuryRecorded -= OnServerInjuryRecorded;
                Health.InjuryRecorded += OnServerInjuryRecorded;
                HookServerHealthDepletedEvents();
            }
            else
            {
                WeaponProjectileFlight.DeferGameplayDamageToAuthority = deferDamageDelegate;
                WeaponProjectileFlight.ShotTrajectoryLaunched -= OnClientShotTrajectoryLaunched;
                WeaponProjectileFlight.ShotTrajectoryLaunched += OnClientShotTrajectoryLaunched;
                RequestHealthSnapshotServerRpc();
            }
        }

        public override void OnNetworkDespawn()
        {
            CleanupBindings();
            base.OnNetworkDespawn();
        }

        public override void OnDestroy()
        {
            CleanupBindings();
            base.OnDestroy();
        }

        public void RefreshSceneBindings()
        {
            UnhookServerHealthDepletedEvents();

            Scene activeScene = SceneManager.GetActiveScene();
            boundScene = activeScene;
            replicatedDeceasedMask = 0;

            missionController = FindComponentInScene<MissionController>(activeScene);
            scenarioLayout = FindComponentInScene<ScenarioLayout>(activeScene);

            hostageHealth = missionController != null && missionController.zone != null && missionController.zone.hostage != null
                ? missionController.zone.hostage.GetComponent<Health>()
                : null;
            localPlayerHealth = missionController != null ? missionController.player : null;
            primaryHealth = scenarioLayout != null && scenarioLayout.primary != null
                ? scenarioLayout.primary.GetComponent<Health>()
                : null;
            optionalHealth = scenarioLayout != null && scenarioLayout.optional != null
                ? scenarioLayout.optional.GetComponent<Health>()
                : null;

            RefreshLocalPlayerSlot();
            CacheGunshotAudio(activeScene);

            if (IsSpawned && IsServer)
            {
                HookServerHealthDepletedEvents();
            }
        }

        private void InitializeAudioPool()
        {
            if (audioPool != null) return;

            audioPool = new AudioSource[AudioPoolSize];
            for (int i = 0; i < AudioPoolSize; i++)
            {
                var child = new GameObject("RemoteShotAudio_" + i);
                child.transform.SetParent(transform, false);
                var src = child.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 1f;
                src.minDistance = 1f;
                src.maxDistance = 30f;
                src.dopplerLevel = 0f;
                src.priority = 128;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                audioPool[i] = src;
            }
        }

        private void CleanupBindings()
        {
            WeaponProjectileFlight.ShotTrajectoryLaunched -= OnHostShotTrajectoryLaunched;
            WeaponProjectileFlight.ShotTrajectoryLaunched -= OnClientShotTrajectoryLaunched;
            Health.InjuryRecorded -= OnServerInjuryRecorded;

            if (deferDamageDelegate != null &&
                WeaponProjectileFlight.DeferGameplayDamageToAuthority == deferDamageDelegate)
            {
                WeaponProjectileFlight.DeferGameplayDamageToAuthority = null;
            }

            UnhookSceneManagerEvents();
            UnhookServerHealthDepletedEvents();

            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void HookSceneManagerEvents()
        {
            UnhookSceneManagerEvents();
            if (NetworkManager != null && NetworkManager.SceneManager != null)
            {
                subscribedSceneManager = NetworkManager.SceneManager;
                subscribedSceneManager.OnLoadEventCompleted -= OnSceneLoadEventCompleted;
                subscribedSceneManager.OnLoadEventCompleted += OnSceneLoadEventCompleted;
            }
        }

        private void UnhookSceneManagerEvents()
        {
            if (subscribedSceneManager != null)
            {
                subscribedSceneManager.OnLoadEventCompleted -= OnSceneLoadEventCompleted;
                subscribedSceneManager = null;
            }
        }

        private void OnSceneLoadEventCompleted(string sceneName, LoadSceneMode loadSceneMode,
            List<ulong> clientsCompleted, List<ulong> clientsTimedOut)
        {
            RefreshSceneBindings();
            if (IsSpawned && !IsServer)
            {
                RequestHealthSnapshotServerRpc();
            }
        }

        private void HookServerHealthDepletedEvents()
        {
            if (serverHealthEventsHooked) return;

            if (hostageHealth != null) hostageHealth.Depleted += OnHostageDepleted;
            if (primaryHealth != null) primaryHealth.Depleted += OnPrimaryEnemyDepleted;
            if (optionalHealth != null) optionalHealth.Depleted += OnOptionalEnemyDepleted;
            if (localPlayerHealth != null) localPlayerHealth.Depleted += OnLocalPlayerDepleted;
            for (int i = 0; i < MaxPlayerSlots; i++)
            {
                if (playerSlotHealths[i] != null && playerSlotHealths[i] != localPlayerHealth)
                {
                    playerSlotHealths[i].Depleted -= playerSlotDepletedHandlers[i];
                    playerSlotHealths[i].Depleted += playerSlotDepletedHandlers[i];
                }
            }
            serverHealthEventsHooked = true;
        }

        private void UnhookServerHealthDepletedEvents()
        {
            if (!serverHealthEventsHooked) return;

            if (hostageHealth != null) hostageHealth.Depleted -= OnHostageDepleted;
            if (primaryHealth != null) primaryHealth.Depleted -= OnPrimaryEnemyDepleted;
            if (optionalHealth != null) optionalHealth.Depleted -= OnOptionalEnemyDepleted;
            if (localPlayerHealth != null) localPlayerHealth.Depleted -= OnLocalPlayerDepleted;
            for (int i = 0; i < MaxPlayerSlots; i++)
            {
                if (playerSlotHealths[i] != null)
                {
                    playerSlotHealths[i].Depleted -= playerSlotDepletedHandlers[i];
                }
            }
            serverHealthEventsHooked = false;
        }

        private bool IsActiveRescueScene(Scene scene)
        {
            return IsSpawned && !IsServer && scene.IsValid() && scene == SceneManager.GetActiveScene();
        }

        private void OnHostShotTrajectoryLaunched(Scene scene, Transform owner, Vector3 origin, Vector3 direction,
            float range, float speed, bool isGameplay)
        {
            if (!IsSpawned || !IsServer) return;
            if (!isGameplay && scene != SceneManager.GetActiveScene()) return;
            if (!IsFiniteVector(origin) || !IsFiniteVector(direction) || direction.sqrMagnitude <= 0.0001f) return;

            float clampedRange = Mathf.Clamp(range, MinRange, MaxRange);
            float clampedSpeed = Mathf.Clamp(speed, MinSpeed, MaxSpeed);
            BroadcastCosmeticShotClientRpc(origin, direction.normalized, clampedRange, clampedSpeed, NetworkManager.ServerClientId);
        }

        private void OnClientShotTrajectoryLaunched(Scene scene, Transform owner, Vector3 origin, Vector3 direction,
            float range, float speed, bool isGameplay)
        {
            if (!IsSpawned || IsServer) return;
            if (!isGameplay && scene != SceneManager.GetActiveScene()) return;
            if (!IsFiniteVector(origin) || !IsFiniteVector(direction) || direction.sqrMagnitude <= 0.0001f) return;

            // Ignore any non-local-player gameplay shots on clients to avoid relaying local NPC fire.
            if (isGameplay && localPlayerHealth != null && owner != null && owner != localPlayerHealth.transform)
            {
                return;
            }

            float clampedRange = Mathf.Clamp(range, MinRange, MaxRange);
            float clampedSpeed = Mathf.Clamp(speed, MinSpeed, MaxSpeed);
            RequestShotServerRpc(origin, direction.normalized, clampedRange, clampedSpeed);
        }

        private void OnServerInjuryRecorded(DamageInfo damage)
        {
            if (!IsSpawned || !IsServer || damage.Target == null) return;

            if (!TryResolveTargetId(damage.Target, out byte targetId, out Health health, out byte deceasedBit))
            {
                RefreshSceneBindings();
                if (!TryResolveTargetId(damage.Target, out targetId, out health, out deceasedBit))
                {
                    return;
                }
            }

            if (health == null) return;

            if (health.State == VitalState.Deceased)
            {
                replicatedDeceasedMask |= deceasedBit;
                MarkPlayerSlotDownedIfApplicable(targetId, health);
            }

            ApplyDamageClientRpc(
                targetId,
                damage.Position,
                (byte)damage.Zone,
                (byte)health.State,
                health.InjuryCount,
                health.DeathVariant);
        }

        private void OnHostageDepleted() => HandleServerHealthDepleted(TargetIdHostage, hostageHealth, DeceasedBitHostage);
        private void OnPrimaryEnemyDepleted() => HandleServerHealthDepleted(TargetIdPrimaryEnemy, primaryHealth, DeceasedBitPrimary);
        private void OnOptionalEnemyDepleted() => HandleServerHealthDepleted(TargetIdOptionalEnemy, optionalHealth, DeceasedBitOptional);

        private void OnLocalPlayerDepleted()
        {
            if (TryGetLocalPlayerSlot(out int slot))
            {
                HandleServerHealthDepleted((byte)(TargetIdPlayerBase + slot), localPlayerHealth, (byte)(DeceasedBitPlayerBase << slot));
            }
        }

        private void OnPlayerSlotDepleted(int slot)
        {
            if (slot < 0 || slot >= MaxPlayerSlots) return;
            Health health = playerSlotHealths[slot];
            if (health != null)
            {
                HandleServerHealthDepleted((byte)(TargetIdPlayerBase + slot), health, (byte)(DeceasedBitPlayerBase << slot));
            }
        }

        private void HandleServerHealthDepleted(byte targetId, Health health, byte deceasedBit)
        {
            if (!IsSpawned || !IsServer || health == null || health.State != VitalState.Deceased) return;
            if ((replicatedDeceasedMask & deceasedBit) != 0) return;

            replicatedDeceasedMask |= deceasedBit;
            MarkPlayerSlotDownedIfApplicable(targetId, health);
            InjuryZone zone = health.LastZone != InjuryZone.Automatic ? health.LastZone : InjuryZone.Chest;
            ApplyDamageClientRpc(
                targetId,
                health.transform.position,
                (byte)zone,
                (byte)VitalState.Deceased,
                health.InjuryCount,
                health.DeathVariant);
        }

        private void MarkPlayerSlotDownedIfApplicable(byte targetId, Health health)
        {
            if (!IsSpawned || !IsServer || targetId < TargetIdPlayerBase) return;
            int slot = targetId - TargetIdPlayerBase;
            if (slot < 0 || slot >= MaxPlayerSlots) return;

            byte variant = health != null
                ? health.DeathVariant
                : (byte)0;

            var players = RescueCoopPlayer.ActivePlayers;
            for (int i = 0; i < players.Count; i++)
            {
                RescueCoopPlayer coop = players[i];
                if (coop != null && coop.IsSpawned && coop.SlotIndex.Value == slot)
                {
                    if (coop.DeathVariant.Value != variant)
                    {
                        coop.DeathVariant.Value = variant;
                    }
                    if (!coop.IsDowned.Value)
                    {
                        coop.IsDowned.Value = true;
                    }
                    return;
                }
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void RequestShotServerRpc(Vector3 origin, Vector3 direction, float range, float speed,
            RpcParams rpcParams = default)
        {
            if (TrainingMenu.Paused) return;
            if (!IsSpawned || !IsServer) return;
            if (!IsFiniteVector(origin) || !IsFiniteVector(direction) || direction.sqrMagnitude <= 0.0001f) return;
            if (!float.IsFinite(range) || range <= 0f || !float.IsFinite(speed) || speed <= 0f) return;

            ulong senderId = rpcParams.Receive.SenderClientId;
            if (!AllowShotForSender(senderId)) return;

            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid() || !activeScene.isLoaded) return;

            Health shooterHealth = ResolveShooterHealth(senderId);
            if (shooterHealth != null && !shooterHealth.IsAlive) return;

            Vector3 dir = direction.normalized;
            float clampedRange = Mathf.Clamp(range, MinRange, MaxRange);
            float clampedSpeed = Mathf.Clamp(speed, MinSpeed, MaxSpeed);

            Transform shooterOwner = shooterHealth != null ? shooterHealth.transform : ResolveShooterOwner(senderId);
            WeaponProjectileFlight.LaunchAuthoritative(activeScene, shooterOwner, origin, dir, clampedRange, clampedSpeed);

            if (IsHost && NetworkManager != null && senderId != NetworkManager.LocalClientId)
            {
                PlayRemoteShotAudio(origin);
            }

            BroadcastCosmeticShotClientRpc(origin, dir, clampedRange, clampedSpeed, senderId);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void RequestHealthSnapshotServerRpc(RpcParams rpcParams = default)
        {
            if (!IsSpawned || !IsServer) return;

            if (boundScene != SceneManager.GetActiveScene())
            {
                RefreshSceneBindings();
            }

            ulong senderId = rpcParams.Receive.SenderClientId;
            SendHealthSnapshotIfInjured(TargetIdHostage, hostageHealth, senderId);
            SendHealthSnapshotIfInjured(TargetIdPrimaryEnemy, primaryHealth, senderId);
            SendHealthSnapshotIfInjured(TargetIdOptionalEnemy, optionalHealth, senderId);

            if (localPlayerHealth != null && TryGetLocalPlayerSlot(out int localSlot))
            {
                SendHealthSnapshotIfInjured((byte)(TargetIdPlayerBase + localSlot), localPlayerHealth, senderId);
            }

            for (int i = 0; i < MaxPlayerSlots; i++)
            {
                if (playerSlotHealths[i] != null && playerSlotHealths[i] != localPlayerHealth)
                {
                    SendHealthSnapshotIfInjured((byte)(TargetIdPlayerBase + i), playerSlotHealths[i], senderId);
                }
            }
        }

        [Rpc(SendTo.NotServer, InvokePermission = RpcInvokePermission.Server)]
        private void BroadcastCosmeticShotClientRpc(Vector3 origin, Vector3 direction, float range, float speed,
            ulong shooterClientId)
        {
            if (NetworkManager.Singleton == null || NetworkManager.Singleton.LocalClientId == shooterClientId) return;
            if (!IsFiniteVector(origin) || !IsFiniteVector(direction) || direction.sqrMagnitude <= 0.0001f) return;

            WeaponProjectileFlight.LaunchCosmetic(SceneManager.GetActiveScene(), origin, direction.normalized, range, speed);
            PlayRemoteShotAudio(origin);
        }

        [Rpc(SendTo.NotServer, InvokePermission = RpcInvokePermission.Server, AllowTargetOverride = true)]
        private void ApplyDamageClientRpc(byte targetId, Vector3 point, byte zone, byte vitalState, int injuryCount, byte deathVariant,
            RpcParams rpcParams = default)
        {
            if (IsServer) return;

            Health health = ResolveHealthForTargetId(targetId, out bool isOtherPlayerSlot);
            if (isOtherPlayerSlot) return;

            if (health == null)
            {
                RefreshSceneBindings();
                health = ResolveHealthForTargetId(targetId, out isOtherPlayerSlot);
                if (isOtherPlayerSlot) return;
            }

            if (health == null) return;
            health.ApplyReplicatedDamage(point, (InjuryZone)zone, (VitalState)vitalState, injuryCount, deathVariant);
        }

        private void SendHealthSnapshotIfInjured(byte targetId, Health health, ulong clientId)
        {
            if (health == null) return;
            if (health.InjuryCount <= 0 && health.State == VitalState.Stable) return;

            InjuryZone zone = health.LastZone != InjuryZone.Automatic ? health.LastZone : InjuryZone.Chest;
            ApplyDamageClientRpc(
                targetId,
                health.transform.position,
                (byte)zone,
                (byte)health.State,
                health.InjuryCount,
                health.DeathVariant,
                RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        private void ResetRateLimiter()
        {
            for (int i = 0; i < MaxPlayerSlots; i++)
            {
                slotClientIds[i] = 0;
                slotOccupied[i] = false;
                lastShotTimes[i] = -10f;
            }
        }

        private bool AllowShotForSender(ulong senderId)
        {
            float now = Time.unscaledTime;
            int slot = -1;
            int freeSlot = -1;
            int staleSlot = -1;
            int oldestSlot = 0;
            float oldestTime = float.PositiveInfinity;

            for (int i = 0; i < MaxPlayerSlots; i++)
            {
                if (slotOccupied[i])
                {
                    if (slotClientIds[i] == senderId)
                    {
                        slot = i;
                        break;
                    }

                    if (staleSlot < 0 && NetworkManager != null &&
                        !NetworkManager.ConnectedClients.ContainsKey(slotClientIds[i]))
                    {
                        staleSlot = i;
                    }

                    if (lastShotTimes[i] < oldestTime)
                    {
                        oldestTime = lastShotTimes[i];
                        oldestSlot = i;
                    }
                }
                else if (freeSlot < 0)
                {
                    freeSlot = i;
                }
            }

            if (slot < 0)
            {
                slot = freeSlot >= 0 ? freeSlot : (staleSlot >= 0 ? staleSlot : oldestSlot);
                slotOccupied[slot] = true;
                slotClientIds[slot] = senderId;
                lastShotTimes[slot] = now;
                return true;
            }

            if (now - lastShotTimes[slot] < MinShotIntervalSeconds)
            {
                return false;
            }

            lastShotTimes[slot] = now;
            return true;
        }

        private Health ResolveShooterHealth(ulong senderId)
        {
            if (NetworkManager != null)
            {
                if (senderId == NetworkManager.ServerClientId && localPlayerHealth != null)
                {
                    return localPlayerHealth;
                }

                if (NetworkManager.ConnectedClients.TryGetValue(senderId, out NetworkClient client) &&
                    client.PlayerObject != null &&
                    client.PlayerObject.TryGetComponent(out RescueCoopPlayer coop))
                {
                    int slot = coop.SlotIndex.Value;
                    if (slot >= 0 && slot < MaxPlayerSlots && playerSlotHealths[slot] != null)
                    {
                        return playerSlotHealths[slot];
                    }
                }
            }

            return null;
        }

        private Transform ResolveShooterOwner(ulong senderId)
        {
            Health health = ResolveShooterHealth(senderId);
            if (health != null) return health.transform;

            if (NetworkManager != null &&
                NetworkManager.ConnectedClients.TryGetValue(senderId, out NetworkClient client) &&
                client.PlayerObject != null)
            {
                return client.PlayerObject.transform;
            }

            return null;
        }

        private bool TryResolveTargetId(Transform target, out byte targetId, out Health health, out byte deceasedBit)
        {
            if (hostageHealth != null && target == hostageHealth.transform)
            {
                targetId = TargetIdHostage;
                health = hostageHealth;
                deceasedBit = DeceasedBitHostage;
                return true;
            }

            if (primaryHealth != null && target == primaryHealth.transform)
            {
                targetId = TargetIdPrimaryEnemy;
                health = primaryHealth;
                deceasedBit = DeceasedBitPrimary;
                return true;
            }

            if (optionalHealth != null && target == optionalHealth.transform)
            {
                targetId = TargetIdOptionalEnemy;
                health = optionalHealth;
                deceasedBit = DeceasedBitOptional;
                return true;
            }

            for (int slot = 0; slot < MaxPlayerSlots; slot++)
            {
                if (playerSlotHealths[slot] != null && target == playerSlotHealths[slot].transform)
                {
                    targetId = (byte)(TargetIdPlayerBase + slot);
                    health = playerSlotHealths[slot];
                    deceasedBit = (byte)(DeceasedBitPlayerBase << slot);
                    return true;
                }
            }

            if (localPlayerHealth != null && target == localPlayerHealth.transform &&
                TryGetLocalPlayerSlot(out int localSlot))
            {
                targetId = (byte)(TargetIdPlayerBase + localSlot);
                health = localPlayerHealth;
                deceasedBit = (byte)(DeceasedBitPlayerBase << localSlot);
                return true;
            }

            targetId = 0;
            health = null;
            deceasedBit = 0;
            return false;
        }

        private Health ResolveHealthForTargetId(byte targetId, out bool isOtherPlayerSlot)
        {
            isOtherPlayerSlot = false;
            switch (targetId)
            {
                case TargetIdHostage:
                    return hostageHealth;
                case TargetIdPrimaryEnemy:
                    return primaryHealth;
                case TargetIdOptionalEnemy:
                    return optionalHealth;
                default:
                    int slot = targetId - TargetIdPlayerBase;
                    if (slot >= 0 && slot < MaxPlayerSlots)
                    {
                        if (TryGetLocalPlayerSlot(out int localSlot) && slot == localSlot)
                        {
                            return localPlayerHealth;
                        }

                        if (playerSlotHealths[slot] != null)
                        {
                            return playerSlotHealths[slot];
                        }

                        isOtherPlayerSlot = true;
                    }
                    return null;
            }
        }

        private bool TryGetLocalPlayerSlot(out int slot)
        {
            if (cachedLocalPlayerSlot >= 0 && cachedLocalPlayerSlot < MaxPlayerSlots)
            {
                slot = cachedLocalPlayerSlot;
                return true;
            }

            RefreshLocalPlayerSlot();
            if (cachedLocalPlayerSlot >= 0 && cachedLocalPlayerSlot < MaxPlayerSlots)
            {
                slot = cachedLocalPlayerSlot;
                return true;
            }

            slot = -1;
            return false;
        }

        private void RefreshLocalPlayerSlot()
        {
            cachedLocalPlayerSlot = -1;

            NetworkManager manager = NetworkManager != null ? NetworkManager : NetworkManager.Singleton;
            if (manager != null && manager.LocalClient != null && manager.LocalClient.PlayerObject != null &&
                manager.LocalClient.PlayerObject.TryGetComponent(out RescueCoopPlayer localPlayer))
            {
                int slot = localPlayer.SlotIndex.Value;
                if (slot >= 0 && slot < MaxPlayerSlots)
                {
                    cachedLocalPlayerSlot = slot;
                    return;
                }
            }

            RescueCoopPlayer[] players = FindObjectsByType<RescueCoopPlayer>(FindObjectsSortMode.None);
            for (int i = 0; i < players.Length; i++)
            {
                RescueCoopPlayer player = players[i];
                if (player != null && player.IsOwner)
                {
                    int slot = player.SlotIndex.Value;
                    if (slot >= 0 && slot < MaxPlayerSlots)
                    {
                        cachedLocalPlayerSlot = slot;
                    }
                    return;
                }
            }
        }

        private void CacheGunshotAudio(Scene activeScene)
        {
            WeaponAudio fallback = null;
            WeaponAudio[] weaponAudios = FindObjectsByType<WeaponAudio>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < weaponAudios.Length; i++)
            {
                WeaponAudio wa = weaponAudios[i];
                if (wa == null || wa.source == null || wa.source.clip == null) continue;

                if (wa.gameObject.scene == activeScene)
                {
                    ApplyCachedAudio(wa);
                    return;
                }

                if (fallback == null)
                {
                    fallback = wa;
                }
            }

            if (fallback != null)
            {
                ApplyCachedAudio(fallback);
            }
        }

        private void ApplyCachedAudio(WeaponAudio wa)
        {
            cachedShotClip = wa.source.clip;
            cachedShotVolume = Mathf.Clamp01(wa.source.volume * wa.shotVolume);
            cachedShotPitch = wa.source.pitch;
            cachedMixerGroup = wa.source.outputAudioMixerGroup;
        }

        private void PlayRemoteShotAudio(Vector3 origin)
        {
            if (audioPool == null || !IsFiniteVector(origin)) return;

            if (cachedShotClip == null)
            {
                CacheGunshotAudio(SceneManager.GetActiveScene());
                if (cachedShotClip == null) return;
            }

            AudioSource chosen = null;
            for (int i = 0; i < AudioPoolSize; i++)
            {
                AudioSource candidate = audioPool[i];
                if (candidate != null && !candidate.isPlaying)
                {
                    chosen = candidate;
                    break;
                }
            }

            if (chosen == null)
            {
                chosen = audioPool[nextAudioIndex];
                nextAudioIndex = (nextAudioIndex + 1) % AudioPoolSize;
                if (chosen == null) return;
            }

            chosen.transform.position = origin;
            chosen.clip = cachedShotClip;
            chosen.volume = cachedShotVolume;
            chosen.pitch = cachedShotPitch;
            chosen.outputAudioMixerGroup = cachedMixerGroup;
            chosen.Play();
        }

        private static T FindComponentInScene<T>(Scene scene) where T : Component
        {
            T first = FindFirstObjectByType<T>();
            if (first != null && (!scene.IsValid() || first.gameObject.scene == scene))
            {
                return first;
            }

            T[] all = FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && (!scene.IsValid() || all[i].gameObject.scene == scene))
                {
                    return all[i];
                }
            }

            return first;
        }

        private static bool IsFiniteVector(Vector3 v)
        {
            return float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
        }
    }
}
