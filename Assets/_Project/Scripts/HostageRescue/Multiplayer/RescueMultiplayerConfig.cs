using UnityEngine;

namespace CQB.Rescue.Coop
{
    [CreateAssetMenu(menuName = "CQB/Rescue Multiplayer Config", fileName = "RescueMultiplayerConfig")]
    public sealed class RescueMultiplayerConfig : ScriptableObject
    {
        [Range(2, 4)]
        public int maxPlayers = 4;

        [Min(5f)]
        public float poseSendRateHz = 25f;

        [Min(1f)]
        public float interpolationSpeed = 16f;

        [Min(0.0005f)]
        public float positionEpsilon = 0.005f;

        [Min(0.05f)]
        public float angleEpsilon = 0.5f;

        public ushort defaultDirectPort = 7777;

        public Vector3[] spawnOffsets =
        {
            new Vector3(0f, 0f, 0f),
            new Vector3(-1.1f, 0f, 0f),
            new Vector3(1.1f, 0f, 0f),
            new Vector3(-2.2f, 0f, 0f)
        };

        public Vector3 GetSpawnOffset(int slotIndex)
        {
            if (slotIndex < 0) return Vector3.zero;
            if (spawnOffsets != null && slotIndex < spawnOffsets.Length)
            {
                return spawnOffsets[slotIndex];
            }

            int sign = (slotIndex & 1) == 1 ? -1 : 1;
            int step = (slotIndex + 1) / 2;
            return new Vector3(sign * step * 1.1f, 0f, 0f);
        }
    }
}
