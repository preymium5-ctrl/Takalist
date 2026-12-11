using UnityEngine;

namespace CrazyTakas
{
    /// <summary>Gasoline jerry can (Poly Haven metal_jerrycan). Player can carry two at a time.</summary>
    public class GasCan : Interactable
    {
        public override string Prompt(PlayerInteractor who) =>
            who.gasCarried >= who.maxGasCarried ? "Your hands are full (2 cans). Pour them into a generator first." : "[E] Take gasoline";

        public override bool CanInteract(PlayerInteractor who) => who.gasCarried < who.maxGasCarried;

        public override void Interact(PlayerInteractor who)
        {
            if (!CanInteract(who)) return;
            who.gasCarried++;
            AudioFX.Play3D(SoundSynth.Pickup(), transform.position, 0.6f, 1f, 12f, 0.7f);
            Noise.Emit(transform.position, 4f);
            GameManager.I?.OnGasPicked();
            gameObject.SetActive(false);
        }
    }
}
