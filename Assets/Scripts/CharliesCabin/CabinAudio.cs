using UnityEngine;

namespace CharliesCabin
{
    internal enum CabinSound { Pickup, Squish, Crack, Shatter, Stretch, Limit, Place, Throw, Hit, Success, Click, Impact }

    internal sealed class CabinAudio
    {
        private readonly AudioClip[] clips = new AudioClip[12];
        private readonly AudioSource[] voices = new AudioSource[12];
        private readonly float[] nextAllowed = new float[12];
        private int nextVoice;

        internal CabinAudio(Transform parent)
        {
            for (int i = 0; i < clips.Length; i++)
            {
                clips[i] = Resources.Load<AudioClip>("CabinAudio/" + (CabinSound)i);
                if (clips[i] == null)
                    Debug.LogError("Missing workshop sound " + (CabinSound)i);
                var source = new GameObject("空间音效 " + i).AddComponent<AudioSource>();
                source.transform.SetParent(parent, false);
                source.playOnAwake = false;
                source.spatialBlend = 1f;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = 1.2f;
                source.maxDistance = 14f;
                source.dopplerLevel = 0f;
                voices[i] = source;
            }
        }

        internal bool Play(CabinSound sound, Vector3 position, float intensity = 1f)
        {
            int index = (int)sound;
            if (Time.unscaledTime < nextAllowed[index] || clips[index] == null)
                return false;
            float cooldown = sound == CabinSound.Squish || sound == CabinSound.Stretch ? .24f : .075f;
            nextAllowed[index] = Time.unscaledTime + cooldown;
            AudioSource source = null;
            for (int i = 0; i < voices.Length; i++)
            {
                int candidate = (nextVoice + i) % voices.Length;
                if (voices[candidate].isPlaying) continue;
                source = voices[candidate];
                nextVoice = (candidate + 1) % voices.Length;
                break;
            }
            // Preserve sounds already playing during a dense burst of physical impacts.
            if (source == null) return false;
            source.transform.position = position;
            source.clip = clips[index];
            source.volume = Mathf.Clamp01(intensity) * (sound == CabinSound.Impact ? .22f : .40f);
            source.pitch = sound == CabinSound.Success ? 1f : Random.Range(.95f, 1.05f);
            source.spatialBlend = sound == CabinSound.Click || sound == CabinSound.Success ? 0f : 1f;
            source.Play();
            return true;
        }
    }
}
