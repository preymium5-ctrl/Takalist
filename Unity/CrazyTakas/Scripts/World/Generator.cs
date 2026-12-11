using System.Collections.Generic;
using UnityEngine;

namespace CrazyTakas
{
    /// <summary>
    /// Needs 2 gasoline cans, then the starter cord is pulled. Running generators are LOUD:
    /// the noise reaches the whole mansion and makes Crazy Takas angrier.
    /// </summary>
    public class Generator : Interactable
    {
        public string label = "Generator";
        public int fuelNeeded = 2;
        public int fuel;
        public bool running;
        public List<PoweredLight> poweredLights = new List<PoweredLight>();
        public Light statusLight;

        AudioSource loop, pourSrc;

        void Start()
        {
            loop = AudioFX.Loop(gameObject, SoundSynth.GeneratorLoop(), 0f, 2.5f, 45f, 1f, false);
            if (statusLight) { statusLight.enabled = true; statusLight.color = new Color(1f, 0.15f, 0.05f); statusLight.intensity = 3f; }
        }

        public override string Prompt(PlayerInteractor who)
        {
            if (running) return label + " is running";
            if (fuel >= fuelNeeded) return "[Hold E] Pull the starter cord";
            if (who.gasCarried > 0) return $"[Hold E] Pour gasoline  ({fuel}/{fuelNeeded})";
            return $"{label}: needs gasoline ({fuel}/{fuelNeeded})";
        }

        public override bool CanInteract(PlayerInteractor who) => !running && (fuel >= fuelNeeded || who.gasCarried > 0);
        public override float HoldTime(PlayerInteractor who) => fuel >= fuelNeeded ? 1.6f : 2.6f;

        public override void OnHoldTick(PlayerInteractor who, float progress)
        {
            if (fuel < fuelNeeded && (pourSrc == null || !pourSrc.isPlaying))
                pourSrc = AudioFX.Play3D(SoundSynth.Pour(), transform.position + Vector3.up * 0.6f, 0.7f, 1f, 10f);
        }

        public override void OnHoldCancel(PlayerInteractor who)
        {
            if (pourSrc) { pourSrc.Stop(); pourSrc = null; }
        }

        public override void Interact(PlayerInteractor who)
        {
            if (running) return;
            if (fuel < fuelNeeded)
            {
                if (who.gasCarried <= 0) return;
                who.gasCarried--;
                fuel++;
                Noise.Emit(transform.position, 6f);
                GameManager.I?.OnGeneratorFueled(this);
                return;
            }
            StartEngine();
        }

        void StartEngine()
        {
            running = true;
            AudioFX.Play3D(SoundSynth.GeneratorStart(), transform.position, 1f, 3f, 60f);
            loop.volume = 0f;
            loop.Play();
            StartCoroutine(RampUp());
            foreach (var l in poweredLights) if (l) l.SetPowered(true);
            if (statusLight) statusLight.color = new Color(0.3f, 1f, 0.3f);
            GameManager.I?.OnGeneratorStarted(this);
        }

        System.Collections.IEnumerator RampUp()
        {
            yield return new WaitForSeconds(1.3f);
            float t = 0f;
            while (t < 1.5f)
            {
                t += Time.deltaTime;
                loop.volume = Mathf.Lerp(0f, 0.9f, t / 1.5f);
                yield return null;
            }
        }

        void Update()
        {
            if (running && Random.value < Time.deltaTime * 0.25f)
                Noise.Emit(transform.position, 22f); // keeps attracting him while it runs
        }
    }
}
