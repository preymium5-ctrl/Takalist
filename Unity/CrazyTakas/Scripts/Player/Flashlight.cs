using UnityEngine;

namespace CrazyTakas
{
    /// <summary>
    /// Hand-held flashlight (HDRP spot light + the Poly Haven vintage flashlight model as a view model).
    /// F toggles. Battery drains; flickers when low or when Crazy Takas is close.
    /// </summary>
    public class Flashlight : MonoBehaviour
    {
        public Light beam;
        public Light bounce;            // faint fill so walls right in front aren't pitch black
        public Transform viewModel;
        public float maxBattery = 420f; // seconds of light
        public float onIntensity = 1400f; // lumen (HDRP)
        public bool startOn = true;

        public float Battery01 => battery / maxBattery;
        public bool IsOn => on && battery > 0f;

        float battery, flicker, swayX, swayY;
        bool on;
        Vector3 vmBase;
        PlayerController player;

        void Awake()
        {
            battery = maxBattery;
            on = startOn;
            player = GetComponentInParent<PlayerController>();
            if (viewModel) vmBase = viewModel.localPosition;
        }

        public void AddBattery(float fraction) => battery = Mathf.Min(maxBattery, battery + maxBattery * fraction);
        public void ForceOff() => on = false;
        public void Flicker(float seconds) => flicker = Mathf.Max(flicker, seconds);

        void Update()
        {
            bool block = HUD.I != null && HUD.I.BlockGameplay;
            if (!block && player != null && player.ControlEnabled && !player.IsHidden && InputWrap.FlashlightDown())
            {
                on = !on;
                AudioFX.Play2D(SoundSynth.Click(), 0.5f);
            }
            if (on) battery = Mathf.Max(0f, battery - Time.deltaTime);

            float k = IsOn ? 1f : 0f;
            // low battery / monster-proximity flicker
            float low = Battery01 < 0.15f ? (0.15f - Battery01) / 0.15f : 0f;
            if (IsOn && (flicker > 0f || Random.value < low * 0.04f))
            {
                flicker -= Time.deltaTime;
                k *= Random.value < 0.35f ? Random.Range(0f, 0.15f) : Random.Range(0.6f, 1f);
            }
            k *= Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(Battery01 * 4f));
            if (beam) { beam.enabled = k > 0.001f; beam.intensity = onIntensity * k; }
            if (bounce) { bounce.enabled = k > 0.001f; bounce.intensity = 25f * k; }

            // view-model sway with mouse movement + walk bob
            if (viewModel)
            {
                Vector2 look = (block || player == null || !player.ControlEnabled) ? Vector2.zero : InputWrap.Look();
                swayX = Mathf.Lerp(swayX, -look.x * 0.004f, Time.deltaTime * 6f);
                swayY = Mathf.Lerp(swayY, -look.y * 0.004f, Time.deltaTime * 6f);
                float bob = player != null ? Mathf.Sin(Time.time * 7f) * 0.006f * player.Speed01 * 2f : 0f;
                viewModel.localPosition = vmBase + new Vector3(swayX, swayY + bob, 0f);
                viewModel.gameObject.SetActive(player == null || !player.IsHidden);
            }
        }
    }
}
