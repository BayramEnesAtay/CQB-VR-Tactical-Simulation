using UnityEngine;

[DisallowMultipleComponent]
public sealed class WeaponAudio : MonoBehaviour
{
    public AudioSource source;
    [Range(1, 32)] public int maxVoices = 24;
    [Range(0f, 1f)] public float shotVolume = 0.18f;
    private AudioSource[] voices;

    private void Awake()
    {
        if (source == null) source = GetComponent<AudioSource>();
        if (source == null) return;
        voices = new AudioSource[Mathf.Clamp(maxVoices, 1, 32)];
        for (int i = 0; i < voices.Length; i++)
        {
            var child = new GameObject("ShotVoice_" + i);
            child.transform.SetParent(transform, false);
            var voice = child.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.loop = false;
            voice.clip = source.clip;
            voice.outputAudioMixerGroup = source.outputAudioMixerGroup;
            voice.spatialBlend = source.spatialBlend;
            voice.rolloffMode = source.rolloffMode;
            voice.minDistance = source.minDistance;
            voice.maxDistance = source.maxDistance;
            voice.dopplerLevel = 0f;
            voice.priority = source.priority;
            voices[i] = voice;
        }
    }

    public bool PlayShot()
    {
        if (voices == null || source == null || source.clip == null) return false;
        // Preserve existing tails. At saturation omit the new sound instead of cutting a voice.
        foreach (var voice in voices)
        {
            if (voice.isPlaying) continue;
            voice.clip = source.clip;
            voice.volume = Mathf.Clamp01(source.volume * shotVolume);
            voice.pitch = source.pitch;
            voice.Play();
            return true;
        }
        return false;
    }

    private void OnDisable()
    {
        if (voices == null) return;
        foreach (var voice in voices) if (voice != null) voice.Stop();
    }
}
