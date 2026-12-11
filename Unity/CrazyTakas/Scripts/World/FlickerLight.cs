using UnityEngine;

namespace CrazyTakas
{
    /// <summary>Candle / bulb flicker for always-on lights.</summary>
    public class FlickerLight : MonoBehaviour
    {
        public float baseIntensity = 80f;
        public float amount = 0.35f;
        public float speed = 9f;
        Light l;
        float seed;
        void Awake() { l = GetComponent<Light>(); seed = Random.value * 100f; if (l) baseIntensity = l.intensity; }
        void Update()
        {
            if (!l) return;
            float n = Mathf.PerlinNoise(seed, Time.time * speed);
            l.intensity = baseIntensity * (1f - amount + amount * 2f * n);
        }
    }
}
