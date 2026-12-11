using UnityEngine;

namespace CrazyTakas
{
    /// <summary>
    /// Background dread: wind outside, a low drone inside, random creaks, and a heartbeat
    /// that gets louder/faster the closer Crazy Takas is. Also plays chase stingers.
    /// </summary>
    public class AmbientDirector : MonoBehaviour
    {
        public static AmbientDirector I { get; private set; }
        public bool outdoors;
        public float windVolume = 0.35f;
        public float droneVolume = 0.22f;

        AudioSource wind, drone, heart;
        float nextCreak, lastStinger = -99f;
        AudioLowPassFilter windLP;

        void Awake() { I = this; }

        void Start()
        {
            var windGO = new GameObject("Wind");           // own object: audio filters act per GameObject
            windGO.transform.SetParent(transform, false);
            wind = AudioFX.Loop(windGO, SoundSynth.Wind(), outdoors ? windVolume : windVolume * 0.35f, 1, 500, 0f);
            windLP = windGO.AddComponent<AudioLowPassFilter>();
            windLP.cutoffFrequency = outdoors ? 22000f : 900f; // muffled through the walls
            drone = AudioFX.Loop(gameObject, SoundSynth.Drone(), outdoors ? droneVolume * 0.4f : droneVolume, 1, 500, 0f);
            heart = AudioFX.Loop(gameObject, SoundSynth.Heartbeat(), 0f, 1, 500, 0f);
            nextCreak = Time.time + Random.Range(8f, 16f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            var t = TakasAI.I;
            float danger = 0f;
            if (t != null && t.Current != TakasAI.State.Dormant)
                danger = Mathf.Clamp01(1f - (t.DistanceToPlayer - 3f) / 15f);
            if (t != null && t.Aggressive) danger = Mathf.Max(danger, 0.8f);

            heart.volume = Mathf.MoveTowards(heart.volume, danger * 0.9f, dt * 0.6f);
            heart.pitch = Mathf.Lerp(0.9f, 1.8f, danger);
            drone.pitch = Mathf.Lerp(1f, 0.8f, danger);

            if (!outdoors && Time.time > nextCreak && Camera.main)
            {
                nextCreak = Time.time + Random.Range(10f, 25f);
                Vector3 p = Camera.main.transform.position + Random.onUnitSphere * Random.Range(4f, 12f);
                AudioFX.Play3D(SoundSynth.Creak(), p, Random.Range(0.2f, 0.45f), 2f, 25f, Random.Range(0.6f, 1.2f));
            }
        }

        public void Stinger()
        {
            if (Time.time - lastStinger < 3f) return;
            lastStinger = Time.time;
            AudioFX.Play2D(SoundSynth.Stinger(), 0.6f);
        }

        public void ChaseStarted() => Stinger();
    }
}
