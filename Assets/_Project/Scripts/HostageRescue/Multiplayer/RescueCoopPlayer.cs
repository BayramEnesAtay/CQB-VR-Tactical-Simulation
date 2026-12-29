using System;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace CQB.Rescue.Coop
{
    public enum HeldWeaponKind : byte
    {
        None = 0,
        M1911 = 1,
        AK74 = 2,
        M4_8 = 3,
        Uzi = 4
    }

    [DisallowMultipleComponent]
    public sealed class RescueCoopPlayer : NetworkBehaviour
    {
        static readonly HashSet<int> UsedSlots = new();
        static readonly List<RescueCoopPlayer> ActivePlayersList = new(4);

        public static IReadOnlyList<RescueCoopPlayer> ActivePlayers => ActivePlayersList;
        public static event Action RosterChanged;
        public static event Action<RescueCoopPlayer, bool> DownedStateChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            UsedSlots.Clear();
            ActivePlayersList.Clear();
            RosterChanged = null;
            DownedStateChanged = null;
        }

        public NetworkVariable<int> SlotIndex = new(
            -1,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<Vector3> HeadPosition = new(
            Vector3.zero,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        public NetworkVariable<Quaternion> HeadRotation = new(
            Quaternion.identity,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        public NetworkVariable<Vector3> LeftHandPosition = new(
            Vector3.zero,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        public NetworkVariable<Quaternion> LeftHandRotation = new(
            Quaternion.identity,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        public NetworkVariable<Vector3> RightHandPosition = new(
            Vector3.zero,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        public NetworkVariable<Quaternion> RightHandRotation = new(
            Quaternion.identity,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        public NetworkVariable<float> GroundY = new(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        public NetworkVariable<float> StandingHeight = new(
            1.6f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        public NetworkVariable<byte> LeftHeldWeapon = new(
            (byte)HeldWeaponKind.None,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        public NetworkVariable<byte> RightHeldWeapon = new(
            (byte)HeldWeaponKind.None,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        // Declared before IsDowned so NGO deserializes the variant before IsDowned.OnValueChanged fires.
        public NetworkVariable<byte> DeathVariant = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<bool> IsDowned = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<byte> HandTrackingMask = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        public NetworkVariable<int> ReadyPing = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        public Transform headVisual;
        public Transform leftHandVisual;
        public Transform rightHandVisual;
        public GameObject avatarRoot;
        public RemoteCoopAvatarDriver avatarDriver;
        public GameObject leftHeldM1911;
        public GameObject leftHeldAK74;
        public GameObject leftHeldM4_8;
        public GameObject leftHeldUzi;
        public GameObject rightHeldM1911;
        public GameObject rightHeldAK74;
        public GameObject rightHeldM4_8;
        public GameObject rightHeldUzi;
        public RescueMultiplayerConfig config;

        readonly List<(XRGrabInteractable Grab, HeldWeaponKind Kind)> boundWeaponGrabs = new(4);

        int serverAssignedSlot = -1;
        XROrigin localXrOrigin;
        CharacterController localCharacterController;
        Transform localHeadTransform;
        Transform localLeftHandTransform;
        Transform localRightHandTransform;
        TrackedPoseDriver localLeftPoseDriver;
        TrackedPoseDriver localRightPoseDriver;
        Vector3 appliedSpawnOffset;
        float nextPoseSendTime;
        bool hasSentInitialPose;
        float lastSentGroundY;
        NetworkSceneManager hookedSceneManager;

        Vector3 lastSentHeadPos;
        Quaternion lastSentHeadRot = Quaternion.identity;
        Vector3 lastSentLeftPos;
        Quaternion lastSentLeftRot = Quaternion.identity;
        Vector3 lastSentRightPos;
        Quaternion lastSentRightRot = Quaternion.identity;

        public Vector3 GetWorldHeadPosition()
        {
            if (IsOwner)
            {
                return localHeadTransform != null ? localHeadTransform.position : transform.position + Vector3.up * 1.6f;
            }
            return HeadPosition.Value;
        }

        public Vector3 GetWorldBodyPosition()
        {
            if (IsOwner)
            {
                Vector3 head = GetWorldHeadPosition();
                float gy = localXrOrigin != null ? localXrOrigin.transform.position.y : GroundY.Value;
                return new Vector3(head.x, gy, head.z);
            }
            Vector3 remoteHead = HeadPosition.Value;
            return new Vector3(remoteHead.x, GroundY.Value, remoteHead.z);
        }

        public bool HasReceivedPose => IsOwner ? hasSentInitialPose : (HeadPosition.Value.sqrMagnitude > 0.0001f || GroundY.Value != 0f);

        public void IncrementReadyPing()
        {
            if (!IsSpawned || !IsOwner) return;
            ReadyPing.Value++;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            if (!ActivePlayersList.Contains(this))
            {
                ActivePlayersList.Add(this);
            }

            if (IsServer)
            {
                int maxSlots = config != null ? Mathf.Clamp(config.maxPlayers, 2, 4) : 4;
                int slot = FindLowestFreeSlot(maxSlots);
                UsedSlots.Add(slot);
                serverAssignedSlot = slot;
                SlotIndex.Value = slot;
            }

            SlotIndex.OnValueChanged -= OnSlotIndexChanged;
            SlotIndex.OnValueChanged += OnSlotIndexChanged;
            LeftHeldWeapon.OnValueChanged -= OnHeldWeaponChanged;
            LeftHeldWeapon.OnValueChanged += OnHeldWeaponChanged;
            RightHeldWeapon.OnValueChanged -= OnHeldWeaponChanged;
            RightHeldWeapon.OnValueChanged += OnHeldWeaponChanged;
            IsDowned.OnValueChanged -= OnDownedValueChanged;
            IsDowned.OnValueChanged += OnDownedValueChanged;
            HookNetworkSceneEvents();

            if (IsOwner)
            {
                SetProxyVisible(false);
                RefreshHeldWeaponVisuals();
                ResolveLocalRig();
                BindLocalWeaponGrabs();
                if (SlotIndex.Value >= 0)
                {
                    ApplySpawnOffset(SlotIndex.Value);
                }

                hasSentInitialPose = false;
                nextPoseSendTime = 0f;
                SendPoseIfNeeded(forceSend: true);
            }
            else
            {
                SetProxyVisible(true);
                SnapVisualsToReplicatedPose();
                ApplyDownedVisualState();
                RefreshHeldWeaponVisuals();
            }

            if (IsDowned.Value)
            {
                DownedStateChanged?.Invoke(this, true);
            }

            RosterChanged?.Invoke();
        }

        readonly List<UnityEngine.XR.Interaction.Toolkit.Locomotion.LocomotionProvider> blockedMovement = new();
        readonly List<XRInteractionManager> blockedManagers = new();
        readonly UnityEngine.XR.Interaction.Toolkit.Filtering.XRSelectFilterDelegate rejectSelection = new((hand, target) => false);
        bool locked;

        public static bool LocalDowned
        {
            get
            {
                foreach (var player in ActivePlayers)
                    if (player && player.IsOwner && player.IsDowned.Value) return true;
                return false;
            }
        }

        public static bool CanAct(ulong sender)
        {
            foreach (var player in ActivePlayers)
                if (player && player.IsSpawned && player.OwnerClientId == sender)
                    return !player.IsDowned.Value;
            return false;
        }

        void SetControlLock(bool downed)
        {
            if (locked == downed) return;
            locked = downed;
            if (!downed)
            {
                foreach (var manager in blockedManagers)
                    if (manager) manager.selectFilters.Remove(rejectSelection);
                blockedManagers.Clear();
                foreach (var provider in blockedMovement)
                    if (provider) provider.enabled = true;
                blockedMovement.Clear();
                return;
            }

            foreach (var manager in FindObjectsByType<XRInteractionManager>(FindObjectsSortMode.None))
            {
                blockedManagers.Add(manager);
                manager.selectFilters.Add(rejectSelection);
            }
            foreach (var grab in FindObjectsByType<XRGrabInteractable>(FindObjectsSortMode.None))
                if (grab.isSelected && grab.interactionManager)
                    grab.interactionManager.CancelInteractableSelection((IXRSelectInteractable)grab);
            foreach (var provider in FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Locomotion.LocomotionProvider>(FindObjectsSortMode.None))
            {
                if (!provider.isActiveAndEnabled) continue;
                blockedMovement.Add(provider);
                provider.enabled = false;
            }
        }

        public override void OnNetworkDespawn()
        {
            SetControlLock(false);
            remoteReload.Reset();
            SlotIndex.OnValueChanged -= OnSlotIndexChanged;
            LeftHeldWeapon.OnValueChanged -= OnHeldWeaponChanged;
            RightHeldWeapon.OnValueChanged -= OnHeldWeaponChanged;
            IsDowned.OnValueChanged -= OnDownedValueChanged;
            UnbindLocalWeaponGrabs();
            UnhookNetworkSceneEvents();

            ActivePlayersList.Remove(this);

            if (IsOwner)
            {
                RestoreSpawnOffset();
            }

            if (IsServer && serverAssignedSlot >= 0)
            {
                UsedSlots.Remove(serverAssignedSlot);
                serverAssignedSlot = -1;
            }

            RosterChanged?.Invoke();
            base.OnNetworkDespawn();
        }

        public override void OnDestroy()
        {
            SetControlLock(false);
            SlotIndex.OnValueChanged -= OnSlotIndexChanged;
            LeftHeldWeapon.OnValueChanged -= OnHeldWeaponChanged;
            RightHeldWeapon.OnValueChanged -= OnHeldWeaponChanged;
            IsDowned.OnValueChanged -= OnDownedValueChanged;
            UnbindLocalWeaponGrabs();
            UnhookNetworkSceneEvents();
            if (ActivePlayersList.Remove(this))
            {
                RosterChanged?.Invoke();
            }
            base.OnDestroy();
        }

        // Server timestamp and signed duration (negative for a left-hand weapon).
        public NetworkVariable<Vector2> ReloadTiming = new(Vector2.zero,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        [SerializeField] private ReloadPose remoteReload = new();

        void Update()
        {
            if (!IsSpawned) return;
            if (IsOwner)
            {
                SetControlLock(IsDowned.Value);
                if (WeaponMagazine.IsReloading != (ReloadTiming.Value.y != 0f))
                    ReloadTiming.Value = WeaponMagazine.NetworkTiming(NetworkManager.ServerTime.TimeAsFloat);
                return;
            }

            Vector2 timing = ReloadTiming.Value;
            if (IsDowned.Value || timing.y == 0f || !avatarDriver)
            {
                remoteReload.Reset();
                return;
            }
            bool left = timing.y < 0f;
            GameObject weapon = GetActiveHeldWeaponVisual(left);
            float progress = (NetworkManager.ServerTime.TimeAsFloat - timing.x) / Mathf.Abs(timing.y);
            remoteReload.Apply(weapon, left ? avatarDriver.rightHandTarget : avatarDriver.leftHandTarget,
                headVisual, left, progress);
        }

        GameObject GetActiveHeldWeaponVisual(bool left)
        {
            GameObject ak = left ? leftHeldAK74 : rightHeldAK74;
            if (ak != null && ak.activeSelf) return ak;
            GameObject m4 = left ? leftHeldM4_8 : rightHeldM4_8;
            if (m4 != null && m4.activeSelf) return m4;
            GameObject uzi = left ? leftHeldUzi : rightHeldUzi;
            if (uzi != null && uzi.activeSelf) return uzi;
            GameObject pistol = left ? leftHeldM1911 : rightHeldM1911;
            if (pistol != null && pistol.activeSelf) return pistol;
            return null;
        }

        void LateUpdate()
        {
            remoteReload.RestoreHand();
            if (!IsSpawned) return;

            if (IsOwner)
            {
                SendPoseIfNeeded(forceSend: false);
                return;
            }

            float speed = config != null ? config.interpolationSpeed : 16f;
            float t = Mathf.Clamp01(Time.deltaTime * speed);

            if (headVisual != null)
            {
                headVisual.SetPositionAndRotation(
                    Vector3.Lerp(headVisual.position, HeadPosition.Value, t),
                    Quaternion.Slerp(headVisual.rotation, HeadRotation.Value, t));
            }

            if (leftHandVisual != null)
            {
                leftHandVisual.SetPositionAndRotation(
                    Vector3.Lerp(leftHandVisual.position, LeftHandPosition.Value, t),
                    Quaternion.Slerp(leftHandVisual.rotation, LeftHandRotation.Value, t));
            }

            if (rightHandVisual != null)
            {
                rightHandVisual.SetPositionAndRotation(
                    Vector3.Lerp(rightHandVisual.position, RightHandPosition.Value, t),
                    Quaternion.Slerp(rightHandVisual.rotation, RightHandRotation.Value, t));
            }

            if (avatarDriver != null)
            {
                bool leftTracked = (HandTrackingMask.Value & 1) != 0;
                bool rightTracked = (HandTrackingMask.Value & 2) != 0;
                avatarDriver.SetStandingHeight(StandingHeight.Value);
                avatarDriver.Tick(GroundY.Value, Time.deltaTime, HasValidRemotePose(), leftTracked, rightTracked);
            }
        }

        static int FindLowestFreeSlot(int maxSlots)
        {
            for (int i = 0; i < maxSlots; i++)
            {
                if (!UsedSlots.Contains(i)) return i;
            }

            int fallback = maxSlots;
            while (UsedSlots.Contains(fallback))
            {
                fallback++;
            }

            return fallback;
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

            if (IsServer && (IsDowned.Value || DeathVariant.Value != 0))
            {
                DeathVariant.Value = 0;
                IsDowned.Value = false;
            }

            if (IsOwner)
            {
                appliedSpawnOffset = Vector3.zero;
                ResolveLocalRig();
                BindLocalWeaponGrabs();
                if (SlotIndex.Value >= 0)
                {
                    ApplySpawnOffset(SlotIndex.Value);
                }
                hasSentInitialPose = false;
                nextPoseSendTime = 0f;
                SendPoseIfNeeded(forceSend: true);
                RefreshHeldWeaponVisuals();
            }
            else
            {
                SetProxyVisible(true);
                SnapVisualsToReplicatedPose();
                ApplyDownedVisualState();
                RefreshHeldWeaponVisuals();
            }

            RosterChanged?.Invoke();
        }

        void OnHeldWeaponChanged(byte previousValue, byte newValue)
        {
            RefreshHeldWeaponVisuals();
        }

        void OnDownedValueChanged(bool previousValue, bool newValue)
        {
            if (IsOwner) SetControlLock(newValue);
            ApplyDownedVisualState();
            RefreshHeldWeaponVisuals();
            DownedStateChanged?.Invoke(this, newValue);
        }

        void ApplyDownedVisualState()
        {
            if (IsOwner || avatarDriver == null) return;
            avatarDriver.SetDowned(IsDowned.Value, DeathVariant.Value);
        }

        void RefreshHeldWeaponVisuals()
        {
            bool showAny = IsSpawned && !IsOwner && !IsDowned.Value;
            HeldWeaponKind leftKind = showAny ? (HeldWeaponKind)LeftHeldWeapon.Value : HeldWeaponKind.None;
            HeldWeaponKind rightKind = showAny ? (HeldWeaponKind)RightHeldWeapon.Value : HeldWeaponKind.None;

            if (leftHeldM1911 != null) leftHeldM1911.SetActive(leftKind == HeldWeaponKind.M1911);
            if (leftHeldAK74 != null) leftHeldAK74.SetActive(leftKind == HeldWeaponKind.AK74);
            if (leftHeldM4_8 != null) leftHeldM4_8.SetActive(leftKind == HeldWeaponKind.M4_8);
            if (leftHeldUzi != null) leftHeldUzi.SetActive(leftKind == HeldWeaponKind.Uzi);
            if (rightHeldM1911 != null) rightHeldM1911.SetActive(rightKind == HeldWeaponKind.M1911);
            if (rightHeldAK74 != null) rightHeldAK74.SetActive(rightKind == HeldWeaponKind.AK74);
            if (rightHeldM4_8 != null) rightHeldM4_8.SetActive(rightKind == HeldWeaponKind.M4_8);
            if (rightHeldUzi != null) rightHeldUzi.SetActive(rightKind == HeldWeaponKind.Uzi);
        }

        void BindLocalWeaponGrabs()
        {
            UnbindLocalWeaponGrabs();
            if (!IsSpawned || !IsOwner) return;

            Scene activeScene = SceneManager.GetActiveScene();
            XRGrabInteractable[] grabs = FindObjectsByType<XRGrabInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < grabs.Length; i++)
            {
                XRGrabInteractable grab = grabs[i];
                if (grab == null || (activeScene.IsValid() && grab.gameObject.scene != activeScene)) continue;

                HeldWeaponKind kind = HeldWeaponKind.None;
                if (grab.GetComponent<AutomaticFire>() != null)
                {
                    string wname = grab.name;
                    if (wname.IndexOf("M4", StringComparison.OrdinalIgnoreCase) >= 0) kind = HeldWeaponKind.M4_8;
                    else if (wname.IndexOf("Uzi", StringComparison.OrdinalIgnoreCase) >= 0) kind = HeldWeaponKind.Uzi;
                    else kind = HeldWeaponKind.AK74;
                }
                else if (grab.GetComponent<SilahScript>() != null)
                {
                    kind = HeldWeaponKind.M1911;
                }
                if (kind == HeldWeaponKind.None) continue;

                grab.selectEntered.RemoveListener(OnWeaponGrabSelected);
                grab.selectEntered.AddListener(OnWeaponGrabSelected);
                grab.selectExited.RemoveListener(OnWeaponGrabExited);
                grab.selectExited.AddListener(OnWeaponGrabExited);
                boundWeaponGrabs.Add((grab, kind));
            }

            RecomputeLocalHeldWeapons(excludedInteractor: null);
        }

        void UnbindLocalWeaponGrabs()
        {
            for (int i = 0; i < boundWeaponGrabs.Count; i++)
            {
                XRGrabInteractable grab = boundWeaponGrabs[i].Grab;
                if (grab == null) continue;
                grab.selectEntered.RemoveListener(OnWeaponGrabSelected);
                grab.selectExited.RemoveListener(OnWeaponGrabExited);
            }
            boundWeaponGrabs.Clear();
        }

        void OnWeaponGrabSelected(SelectEnterEventArgs args)
        {
            RecomputeLocalHeldWeapons(excludedInteractor: null);
        }

        void OnWeaponGrabExited(SelectExitEventArgs args)
        {
            RecomputeLocalHeldWeapons(args != null ? args.interactorObject : null);
        }

        void RecomputeLocalHeldWeapons(IXRSelectInteractor excludedInteractor)
        {
            if (!IsSpawned || !IsOwner) return;

            HeldWeaponKind leftKind = HeldWeaponKind.None;
            HeldWeaponKind rightKind = HeldWeaponKind.None;

            for (int i = 0; i < boundWeaponGrabs.Count; i++)
            {
                var entry = boundWeaponGrabs[i];
                if (entry.Grab == null) continue;

                var interactors = entry.Grab.interactorsSelecting;
                // The first remaining hand owns the visual. A second grip steers the same gun.
                for (int j = 0; j < interactors.Count; j++)
                {
                    IXRSelectInteractor interactor = interactors[j];
                    if (interactor == null || ReferenceEquals(interactor, excludedInteractor)) continue;
                    // Ignore non-hand socket interactors on the equipment table.
                    if (interactor.handedness == InteractorHandedness.Left)
                    {
                        leftKind = entry.Kind;
                        break;
                    }
                    else if (interactor.handedness == InteractorHandedness.Right)
                    {
                        rightKind = entry.Kind;
                        break;
                    }
                }
            }

            if (LeftHeldWeapon.Value != (byte)leftKind) LeftHeldWeapon.Value = (byte)leftKind;
            if (RightHeldWeapon.Value != (byte)rightKind) RightHeldWeapon.Value = (byte)rightKind;
            byte trackingMask = ComputeLocalHandTrackingMask();
            if (HandTrackingMask.Value != trackingMask) HandTrackingMask.Value = trackingMask;
        }

        byte ComputeLocalHandTrackingMask()
        {
            bool simulated = false;
#if UNITY_EDITOR
            simulated = UnityEngine.InputSystem.InputSystem.GetDevice<UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation.XRSimulatedHMD>() != null;
#endif
            bool leftTracked = ((!simulated && IsDriverPositionTracked(localLeftPoseDriver)) || QuestGrip.TryPose(true, out _, out _)) || LeftHeldWeapon.Value != (byte)HeldWeaponKind.None;
            bool rightTracked = ((!simulated && IsDriverPositionTracked(localRightPoseDriver)) || QuestGrip.TryPose(false, out _, out _)) || RightHeldWeapon.Value != (byte)HeldWeaponKind.None;
            byte mask = 0;
            if (leftTracked) mask |= 1;
            if (rightTracked) mask |= 2;
            return mask;
        }

        static bool IsDriverPositionTracked(TrackedPoseDriver driver)
        {
            if (driver == null || !driver.isActiveAndEnabled) return false;
            var action = driver.trackingStateInput.action;
            return action != null && action.enabled &&
                   (action.ReadValue<int>() & (int)InputTrackingState.Position) != 0;
        }

        void OnSlotIndexChanged(int previousValue, int newValue)
        {
            if (!IsSpawned) return;
            if (IsOwner && newValue >= 0)
            {
                ApplySpawnOffset(newValue);
            }
            RosterChanged?.Invoke();
        }

        VRAvatarController localBody;

        void ResolveLocalRig()
        {
            localXrOrigin = FindFirstObjectByType<XROrigin>();
            localCharacterController = localXrOrigin != null
                ? localXrOrigin.GetComponent<CharacterController>()
                : null;

            localHeadTransform = null;
            localLeftHandTransform = null;
            localRightHandTransform = null;
            localLeftPoseDriver = null;
            localRightPoseDriver = null;

            if (localXrOrigin != null)
            {
                if (localXrOrigin.Camera != null)
                {
                    localHeadTransform = localXrOrigin.Camera.transform;
                }

                localBody = localXrOrigin.GetComponentInChildren<VRAvatarController>();
                Transform rigRoot = localXrOrigin.transform;
                localLeftHandTransform = FindHandTransform(rigRoot, isLeft: true);
                localRightHandTransform = FindHandTransform(rigRoot, isLeft: false);
                localLeftPoseDriver = localLeftHandTransform != null ? localLeftHandTransform.GetComponentInParent<TrackedPoseDriver>(true) : null;
                localRightPoseDriver = localRightHandTransform != null ? localRightHandTransform.GetComponentInParent<TrackedPoseDriver>(true) : null;
            }

            if (localHeadTransform == null && Camera.main != null)
            {
                localHeadTransform = Camera.main.transform;
            }
        }

        static Transform FindHandTransform(Transform rigRoot, bool isLeft)
        {
            string exactName = isLeft ? "Left Controller" : "Right Controller";
            string sideToken = isLeft ? "left" : "right";

            Transform fallbackByName = null;
            Transform fallbackByDriver = null;

            TrackedPoseDriver[] drivers = rigRoot.GetComponentsInChildren<TrackedPoseDriver>(true);
            for (int i = 0; i < drivers.Length; i++)
            {
                Transform candidate = drivers[i].transform;
                string name = candidate.name;
                if (name == exactName) return candidate;

                string lower = name.ToLowerInvariant();
                if (lower.Contains(sideToken) && (lower.Contains("controller") || lower.Contains("hand")))
                {
                    if (fallbackByDriver == null) fallbackByDriver = candidate;
                }
            }

            if (fallbackByDriver != null) return fallbackByDriver;

            Transform[] all = rigRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform candidate = all[i];
                string name = candidate.name;
                if (name == exactName) return candidate;

                string lower = name.ToLowerInvariant();
                if (fallbackByName == null && lower.Contains(sideToken) && (lower.Contains("controller") || lower.Contains("hand")))
                {
                    fallbackByName = candidate;
                }
            }

            return fallbackByName;
        }

        void ApplySpawnOffset(int slotIndex)
        {
            if (!IsSpawned || !IsOwner || slotIndex < 0 || localXrOrigin == null) return;

            Vector3 desiredOffset = config != null
                ? config.GetSpawnOffset(slotIndex)
                : GetFallbackSpawnOffset(slotIndex);

            Vector3 delta = desiredOffset - appliedSpawnOffset;
            if (delta.sqrMagnitude <= 0.000001f) return;

            MoveLocalXrOrigin(delta);
            appliedSpawnOffset = desiredOffset;
        }

        void RestoreSpawnOffset()
        {
            if (localXrOrigin == null || appliedSpawnOffset.sqrMagnitude <= 0.000001f)
            {
                appliedSpawnOffset = Vector3.zero;
                return;
            }

            MoveLocalXrOrigin(-appliedSpawnOffset);
            appliedSpawnOffset = Vector3.zero;
        }

        void MoveLocalXrOrigin(Vector3 delta)
        {
            bool reenableController = localCharacterController != null && localCharacterController.enabled;
            if (reenableController)
            {
                localCharacterController.enabled = false;
            }

            localXrOrigin.transform.position += delta;

            if (reenableController)
            {
                localCharacterController.enabled = true;
            }
        }

        static Vector3 GetFallbackSpawnOffset(int slotIndex)
        {
            return slotIndex switch
            {
                0 => Vector3.zero,
                1 => new Vector3(-1.1f, 0f, 0f),
                2 => new Vector3(1.1f, 0f, 0f),
                3 => new Vector3(-2.2f, 0f, 0f),
                _ => new Vector3(slotIndex * -1.1f, 0f, 0f)
            };
        }

        void SendPoseIfNeeded(bool forceSend)
        {
            float now = Time.unscaledTime;
            if (!forceSend && now < nextPoseSendTime) return;

            float sendRateHz = config != null ? Mathf.Max(1f, config.poseSendRateHz) : 25f;
            float posEps = config != null ? config.positionEpsilon : 0.005f;
            float angleEps = config != null ? config.angleEpsilon : 0.5f;
            float posEpsSq = posEps * posEps;

            Transform headSource = localHeadTransform != null ? localHeadTransform : transform;
            Vector3 headPos = headSource.position;
            Quaternion headRot = headSource.rotation;

            if (localBody && !Mathf.Approximately(StandingHeight.Value, localBody.StandingEyeHeight))
                StandingHeight.Value = localBody.StandingEyeHeight;
            Vector3 leftPos;
            Quaternion leftRot;
            if (localXrOrigin && QuestGrip.TryPose(true, out leftPos, out leftRot))
            {
                var origin = localXrOrigin.CameraFloorOffsetObject.transform;
                leftPos = origin.TransformPoint(leftPos);
                leftRot = origin.rotation * leftRot;
            }
            else if (localLeftHandTransform != null)
            {
                leftPos = localLeftHandTransform.position;
                leftRot = localLeftHandTransform.rotation;
            }
            else
            {
                leftPos = headPos + headRot * new Vector3(-0.22f, -0.35f, 0.25f);
                leftRot = headRot;
            }

            Vector3 rightPos;
            Quaternion rightRot;
            if (localXrOrigin && QuestGrip.TryPose(false, out rightPos, out rightRot))
            {
                var origin = localXrOrigin.CameraFloorOffsetObject.transform;
                rightPos = origin.TransformPoint(rightPos);
                rightRot = origin.rotation * rightRot;
            }
            else if (localRightHandTransform != null)
            {
                rightPos = localRightHandTransform.position;
                rightRot = localRightHandTransform.rotation;
            }
            else
            {
                rightPos = headPos + headRot * new Vector3(0.22f, -0.35f, 0.25f);
                rightRot = headRot;
            }

            bool headPosChanged = !hasSentInitialPose || (headPos - lastSentHeadPos).sqrMagnitude > posEpsSq;
            bool headRotChanged = !hasSentInitialPose || Quaternion.Angle(headRot, lastSentHeadRot) > angleEps;
            bool leftPosChanged = !hasSentInitialPose || (leftPos - lastSentLeftPos).sqrMagnitude > posEpsSq;
            bool leftRotChanged = !hasSentInitialPose || Quaternion.Angle(leftRot, lastSentLeftRot) > angleEps;
            bool rightPosChanged = !hasSentInitialPose || (rightPos - lastSentRightPos).sqrMagnitude > posEpsSq;
            bool rightRotChanged = !hasSentInitialPose || Quaternion.Angle(rightRot, lastSentRightRot) > angleEps;
            float groundY = localXrOrigin != null ? localXrOrigin.transform.position.y : headPos.y - 1.6f;
            bool groundYChanged = !hasSentInitialPose || Mathf.Abs(groundY - lastSentGroundY) > posEps;

            if (!forceSend &&
                !headPosChanged && !headRotChanged &&
                !leftPosChanged && !leftRotChanged &&
                !rightPosChanged && !rightRotChanged &&
                !groundYChanged)
            {
                return;
            }

            if (headPosChanged || forceSend)
            {
                HeadPosition.Value = headPos;
                lastSentHeadPos = headPos;
            }

            if (headRotChanged || forceSend)
            {
                HeadRotation.Value = headRot;
                lastSentHeadRot = headRot;
            }

            if (leftPosChanged || forceSend)
            {
                LeftHandPosition.Value = leftPos;
                lastSentLeftPos = leftPos;
            }

            if (leftRotChanged || forceSend)
            {
                LeftHandRotation.Value = leftRot;
                lastSentLeftRot = leftRot;
            }

            if (rightPosChanged || forceSend)
            {
                RightHandPosition.Value = rightPos;
                lastSentRightPos = rightPos;
            }

            if (rightRotChanged || forceSend)
            {
                RightHandRotation.Value = rightRot;
                lastSentRightRot = rightRot;
            }

            if (groundYChanged || forceSend)
            {
                GroundY.Value = groundY;
                lastSentGroundY = groundY;
            }

            byte trackingMask = ComputeLocalHandTrackingMask();
            if (HandTrackingMask.Value != trackingMask || forceSend)
            {
                HandTrackingMask.Value = trackingMask;
            }

            hasSentInitialPose = true;
            nextPoseSendTime = now + (1f / sendRateHz);
        }

        bool HasValidRemotePose()
        {
            Vector3 hp = HeadPosition.Value;
            return float.IsFinite(hp.x) && float.IsFinite(hp.y) && float.IsFinite(hp.z) &&
                   (hp.sqrMagnitude > 0.0001f || Mathf.Abs(GroundY.Value) > 0.0001f);
        }

        void SetProxyVisible(bool visible)
        {
            if (avatarRoot != null)
            {
                avatarRoot.SetActive(visible);
                if (!visible && avatarDriver != null)
                {
                    avatarDriver.ResetPoseGuard();
                }
            }
            else
            {
                if (headVisual != null) headVisual.gameObject.SetActive(visible);
                if (leftHandVisual != null) leftHandVisual.gameObject.SetActive(visible);
                if (rightHandVisual != null) rightHandVisual.gameObject.SetActive(visible);
            }
        }

        void SnapVisualsToReplicatedPose()
        {
            if (headVisual != null)
            {
                headVisual.SetPositionAndRotation(HeadPosition.Value, HeadRotation.Value);
            }

            if (leftHandVisual != null)
            {
                leftHandVisual.SetPositionAndRotation(LeftHandPosition.Value, LeftHandRotation.Value);
            }

            if (rightHandVisual != null)
            {
                rightHandVisual.SetPositionAndRotation(RightHandPosition.Value, RightHandRotation.Value);
            }

            if (avatarDriver != null)
            {
                bool leftTracked = (HandTrackingMask.Value & 1) != 0;
                bool rightTracked = (HandTrackingMask.Value & 2) != 0;
                avatarDriver.SnapToTargets(GroundY.Value, HasValidRemotePose(), leftTracked, rightTracked);
            }
        }
    }
}
