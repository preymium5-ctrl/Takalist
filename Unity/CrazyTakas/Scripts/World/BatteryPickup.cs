using UnityEngine;

namespace CrazyTakas
{
    /// <summary>Spare battery for the flashlight.</summary>
    public class BatteryPickup : Interactable
    {
        public float amount = 0.5f;
        public override string Prompt(PlayerInteractor who) => "[E] Take battery";
        public override void Interact(PlayerInteractor who)
        {
            if (who.Torch) who.Torch.AddBattery(amount);
            AudioFX.Play3D(SoundSynth.Click(), transform.position, 0.6f, 1f, 8f, 0.8f);
            HUD.I?.Subtitle("Flashlight battery replaced.", 2f, false);
            gameObject.SetActive(false);
        }
    }
}
