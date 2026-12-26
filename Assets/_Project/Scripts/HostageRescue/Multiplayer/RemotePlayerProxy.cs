using UnityEngine;

namespace CQB.Rescue.Coop
{
    /// <summary>
    /// Scene-scoped physical/health proxy for a remote co-op player inside
    /// RescueEquipment.unity. Keeps AI perception, weapon raycasts, door overlap,
    /// and MissionController strictly within the active gameplay scene while
    /// RescueCoopPlayer itself remains in DontDestroyOnLoad.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CapsuleCollider), typeof(Health))]
    public sealed class RemotePlayerProxy : MonoBehaviour
    {
        const float DefaultRadius = 0.26f;
        const float MinHeight = 0.90f;
        const float MaxHeight = 1.85f;
        const float DefaultHeight = 1.72f;
        const float AimHeadOffset = 0.25f;

        public int SlotIndex { get; private set; } = -1;
        public RescueCoopPlayer SourcePlayer { get; private set; }
        public Health Health { get; private set; }
        public Transform AimPoint { get; private set; }
        public CapsuleCollider BodyCollider { get; private set; }

        void Awake()
        {
            BodyCollider = GetComponent<CapsuleCollider>();
            Health = GetComponent<Health>();

            BodyCollider.radius = DefaultRadius;
            BodyCollider.height = DefaultHeight;
            BodyCollider.center = new Vector3(0f, DefaultHeight * 0.5f, 0f);
            BodyCollider.isTrigger = false;

            Transform existingAim = transform.Find("AimPoint");
            if (existingAim != null)
            {
                AimPoint = existingAim;
            }
            else
            {
                GameObject aimGo = new("AimPoint");
                aimGo.transform.SetParent(transform, false);
                aimGo.transform.localPosition = new Vector3(0f, 1.35f, 0f);
                AimPoint = aimGo.transform;
            }
        }

        public void Bind(int slotIndex, RescueCoopPlayer source)
        {
            SlotIndex = slotIndex;
            SourcePlayer = source;
            SyncFromSource();
        }

        public void SyncFromSource()
        {
            if (SourcePlayer == null) return;

            Vector3 headPos = SourcePlayer.GetWorldHeadPosition();
            if (!float.IsFinite(headPos.x) || !float.IsFinite(headPos.y) || !float.IsFinite(headPos.z))
                return;

            float groundY = SourcePlayer.GroundY.Value;
            Vector3 bodyPos = new(headPos.x, groundY, headPos.z);

            Vector3 flatForward = Vector3.ProjectOnPlane(SourcePlayer.HeadRotation.Value * Vector3.forward, Vector3.up);
            if (flatForward.sqrMagnitude > 0.001f)
            {
                transform.SetPositionAndRotation(bodyPos, Quaternion.LookRotation(flatForward.normalized, Vector3.up));
            }
            else
            {
                transform.position = bodyPos;
            }

            float eyeHeight = headPos.y - groundY;
            float height = Mathf.Clamp(eyeHeight + 0.14f, MinHeight, MaxHeight);
            if (BodyCollider != null)
            {
                BodyCollider.height = height;
                BodyCollider.center = new Vector3(0f, height * 0.5f, 0f);
            }

            if (AimPoint != null)
            {
                float aimLocalY = Mathf.Clamp(eyeHeight - AimHeadOffset, 0.55f, MaxHeight - 0.25f);
                AimPoint.localPosition = new Vector3(0f, aimLocalY, 0f);
            }
        }

        void LateUpdate()
        {
            if (SourcePlayer == null || !SourcePlayer.IsSpawned) return;
            SyncFromSource();
        }
    }
}
