using System;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;

namespace CQB.Rescue.Coop
{
    [DisallowMultipleComponent]
    public sealed class RescueCoopPlayer : NetworkBehaviour
    {
        static readonly HashSet<int> UsedSlots = new();
        static readonly List<RescueCoopPlayer> ActivePlayersList = new(4);

        public static IReadOnlyList<RescueCoopPlayer> ActivePlayers => ActivePlayersList;
        public static event Action RosterChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            UsedSlots.Clear();
            ActivePlayersList.Clear();
            RosterChanged = null;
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

        public NetworkVariable<int> ReadyPing = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        public Transform headVisual;
        public Transform leftHandVisual;
        public Transform rightHandVisual;
        public GameObject avatarRoot;
        public RemoteCoopAvatarDriver avatarDriver;
        public RescueMultiplayerConfig config;

        int serverAssignedSlot = -1;
        XROrigin localXrOrigin;
        CharacterController localCharacterController;
        Transform localHeadTransform;
        Transform localLeftHandTransform;
        Transform localRightHandTransform;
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
            HookNetworkSceneEvents();

            if (IsOwner)
            {
                SetProxyVisible(false);
                ResolveLocalRig();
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
            }

            RosterChanged?.Invoke();
        }

        public override void OnNetworkDespawn()
        {
            SlotIndex.OnValueChanged -= OnSlotIndexChanged;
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
            SlotIndex.OnValueChanged -= OnSlotIndexChanged;
            UnhookNetworkSceneEvents();
            if (ActivePlayersList.Remove(this))
            {
                RosterChanged?.Invoke();
            }
            base.OnDestroy();
        }

        void LateUpdate()
        {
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
                avatarDriver.Tick(GroundY.Value, Time.deltaTime, HasValidRemotePose());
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

            if (IsOwner)
            {
                appliedSpawnOffset = Vector3.zero;
                ResolveLocalRig();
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
            }

            RosterChanged?.Invoke();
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

        void ResolveLocalRig()
        {
            localXrOrigin = FindFirstObjectByType<XROrigin>();
            localCharacterController = localXrOrigin != null
                ? localXrOrigin.GetComponent<CharacterController>()
                : null;

            localHeadTransform = null;
            localLeftHandTransform = null;
            localRightHandTransform = null;

            if (localXrOrigin != null)
            {
                if (localXrOrigin.Camera != null)
                {
                    localHeadTransform = localXrOrigin.Camera.transform;
                }

                Transform rigRoot = localXrOrigin.transform;
                localLeftHandTransform = FindHandTransform(rigRoot, isLeft: true);
                localRightHandTransform = FindHandTransform(rigRoot, isLeft: false);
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

            Vector3 leftPos;
            Quaternion leftRot;
            if (localLeftHandTransform != null)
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
            if (localRightHandTransform != null)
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
                avatarDriver.SnapToTargets(GroundY.Value, HasValidRemotePose());
            }
        }
    }
}
