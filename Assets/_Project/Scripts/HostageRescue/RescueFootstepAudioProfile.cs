using UnityEngine;

namespace CQB.Rescue
{
    [CreateAssetMenu(menuName = "CQB/Rescue Footstep Audio Profile", fileName = "RescueFootstepAudioProfile")]
    public sealed class RescueFootstepAudioProfile : ScriptableObject
    {
        public AudioClip[] indoorClips;
        public AudioClip[] outdoorClips;

        [Min(0.2f)] public float strideMeters = 0.68f;
        [Range(0f, 1f)] public float playerVolume = 0.45f;
        [Range(0f, 1f)] public float npcVolume = 0.55f;
        [Range(0.75f, 1.25f)] public float pitchMin = 0.94f;
        [Range(0.75f, 1.25f)] public float pitchMax = 1.06f;

        [Min(0.1f)] public float minDistance = 0.6f;
        [Min(0.5f)] public float maxDistance = 12f;
        [Range(0, 256)] public int priority = 180;
    }
}
