using UnityEngine;

namespace CrazyTakas
{
    /// <summary>Small helpers for one-shot 3D/2D sounds and configured looping sources.</summary>
    public static class AudioFX
    {
        public static AudioSource Play3D(AudioClip clip, Vector3 pos, float volume = 1f, float minDist = 1f,
            float maxDist = 25f, float pitch = 1f, bool echo = false, float spatial = 1f)
        {
            if (clip == null) return null;
            var go = new GameObject("SFX_" + clip.name);
            go.transform.position = pos;
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = volume;
            src.pitch = pitch;
            src.spatialBlend = spatial;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = minDist;
            src.maxDistance = maxDist;
            src.dopplerLevel = 0f;
            if (echo) AddEcho(go, 0.45f);
            src.Play();
            Object.Destroy(go, clip.length / Mathf.Max(0.1f, pitch) + (echo ? 4f : 0.2f));
            return src;
        }

        public static AudioSource Play2D(AudioClip clip, float volume = 1f, float pitch = 1f)
        {
            return Play3D(clip, Camera.main ? Camera.main.transform.position : Vector3.zero, volume, 1, 500, pitch, false, 0f);
        }

        public static AudioSource Loop(GameObject host, AudioClip clip, float volume, float minDist, float maxDist,
            float spatial = 1f, bool playNow = true)
        {
            var src = host.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = true;
            src.volume = volume;
            src.spatialBlend = spatial;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = minDist;
            src.maxDistance = maxDist;
            src.dopplerLevel = 0f;
            if (playNow && clip != null)
            {
                src.time = Random.Range(0f, clip.length * 0.9f);
                src.Play();
            }
            return src;
        }

        /// <summary>Long echo + big-space reverb: the "far away in the woods/halls" sound.</summary>
        public static void AddEcho(GameObject go, float decay)
        {
            var echo = go.AddComponent<AudioEchoFilter>();
            echo.delay = 420f;
            echo.decayRatio = decay;
            echo.wetMix = 0.55f;
            echo.dryMix = 1f;
            var rev = go.AddComponent<AudioReverbFilter>();
            rev.reverbPreset = AudioReverbPreset.Mountains;
        }
    }
}
