using UnityEngine;

namespace CrazyTakas
{
    /// <summary>Lights that only work once their generator runs (flicker a little, like old wiring).</summary>
    public class PoweredLight : MonoBehaviour
    {
        public Light lamp;
        public Renderer bulb;
        public float intensity = 600f;
        public bool powered;
        public float flickerChance = 0.02f;
        float k, flick;
        Material bulbMat;
        static readonly int Emissive = Shader.PropertyToID("_EmissiveColor");

        void Awake()
        {
            if (lamp == null) lamp = GetComponentInChildren<Light>();
            if (bulb != null) bulbMat = bulb.material;
            Apply(0f);
        }

        public void SetPowered(bool p)
        {
            powered = p;
            if (p) flick = Random.Range(0.4f, 1.4f); // stutter on
        }

        void Update()
        {
            float target = powered ? 1f : 0f;
            if (powered)
            {
                if (flick > 0f) { flick -= Time.deltaTime; target = Random.value < 0.5f ? 0.05f : 1f; }
                else if (Random.value < flickerChance * Time.deltaTime * 60f) flick = Random.Range(0.05f, 0.25f);
            }
            k = Mathf.Lerp(k, target, Time.deltaTime * 20f);
            Apply(k);
        }

        void Apply(float v)
        {
            if (lamp) { lamp.enabled = v > 0.01f; lamp.intensity = intensity * v; }
            if (bulbMat) bulbMat.SetColor(Emissive, new Color(1f, 0.72f, 0.4f) * 60f * v);
        }
    }
}
