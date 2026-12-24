using UnityEngine;

namespace CQB.Rescue
{
    [CreateAssetMenu(menuName = "CQB/Rescue Door Audio Profile", fileName = "RescueDoorAudioProfile")]
    public sealed class RescueDoorAudioProfile : ScriptableObject
    {
        public AudioClip latchClip;
        public AudioClip hingeClip;
        public AudioClip closeClip;

        [Range(0f, 1f)] public float latchVolume = 0.75f;
        [Range(0f, 1f)] public float hingeVolume = 0.55f;
        [Range(0f, 1f)] public float closeVolume = 0.85f;

        [Min(0.1f)] public float minDistance = 0.8f;
        [Min(0.5f)] public float maxDistance = 14f;
        [Range(0, 256)] public int priority = 160;
    }
}
