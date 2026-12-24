using UnityEngine;

namespace CQB.Rescue
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RescueDoor))]
    public sealed class RescueDoorAudio : MonoBehaviour
    {
        public RescueDoor door;
        public AudioSource source;
        public RescueDoorAudioProfile profile;

        public int StartPlayCount { get; private set; }
        public int ClosePlayCount { get; private set; }
        public int BlockedCount { get; private set; }

        private void Awake()
        {
            if (!door) door = GetComponent<RescueDoor>();
            if (!source && door && door.leaf) source = door.leaf.GetComponent<AudioSource>();
            ApplySourceSettings();
        }

        public void ApplySourceSettings()
        {
            if (!source) return;
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.spread = 0f;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.volume = 1f;
            if (profile != null)
            {
                source.minDistance = profile.minDistance;
                source.maxDistance = profile.maxDistance;
                source.priority = profile.priority;
            }
        }

        private void OnEnable()
        {
            if (!door) door = GetComponent<RescueDoor>();
            if (!door) return;
            door.SwingStarted -= OnSwingStarted;
            door.SwingCompleted -= OnSwingCompleted;
            door.SwingBlocked -= OnSwingBlocked;
            door.SwingStarted += OnSwingStarted;
            door.SwingCompleted += OnSwingCompleted;
            door.SwingBlocked += OnSwingBlocked;
        }

        private void OnDisable()
        {
            if (door)
            {
                door.SwingStarted -= OnSwingStarted;
                door.SwingCompleted -= OnSwingCompleted;
                door.SwingBlocked -= OnSwingBlocked;
            }
            if (source) source.Stop();
        }

        private void OnSwingStarted(bool opening)
        {
            if (!source || !profile) return;
            source.Stop();
            source.volume = 1f;
            if (profile.latchClip) source.PlayOneShot(profile.latchClip, profile.latchVolume);
            if (profile.hingeClip) source.PlayOneShot(profile.hingeClip, profile.hingeVolume);
            StartPlayCount++;
        }

        private void OnSwingCompleted(bool opening)
        {
            if (opening) return;
            if (!source || !profile || !profile.closeClip) return;
            source.Stop();
            source.volume = 1f;
            source.PlayOneShot(profile.closeClip, profile.closeVolume);
            ClosePlayCount++;
        }

        private void OnSwingBlocked(bool opening)
        {
            BlockedCount++;
        }
    }
}
