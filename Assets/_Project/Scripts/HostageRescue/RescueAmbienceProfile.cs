using UnityEngine;

namespace CQB.Rescue
{
    [CreateAssetMenu(menuName = "CQB/Rescue Ambience Profile", fileName = "RescueAmbienceProfile")]
    public sealed class RescueAmbienceProfile : ScriptableObject
    {
        public AudioClip outdoorClip;
        public AudioClip indoorClip;

        [Range(0f, 1f)] public float outdoorVolume = 0.22f;
        [Range(0f, 1f)] public float indoorVolume = 0.18f;
        [Range(0f, 0.5f)] public float outdoorBleedWhenIndoors = 0.15f;

        [Min(0.05f)] public float crossfadeSeconds = 0.85f;
        [Min(0.05f)] public float pollInterval = 0.12f;

        // Priority hierarchy: weapon 128 < door 160 < footstep 180 < ambience 220
        [Range(0, 256)] public int priority = 220;
    }
}
