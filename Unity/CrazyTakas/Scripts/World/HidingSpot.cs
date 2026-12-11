using UnityEngine;

namespace CrazyTakas
{
    /// <summary>
    /// A wardrobe / cabinet the player can hide in. If Crazy Takas SAW you get in, he drags you out.
    /// </summary>
    public class HidingSpot : Interactable
    {
        public static HidingSpot Current { get; private set; }
        public Transform viewPoint;   // where the camera sits inside (looking out through the gap)
        public Transform exitPoint;   // where the player steps out

        public override string Prompt(PlayerInteractor who) => who.Player.IsHidden ? "[E] Leave hiding spot" : "[E] Hide";

        public override void Interact(PlayerInteractor who)
        {
            if (who.Player.IsHidden)
            {
                who.Player.Unhide(exitPoint ? exitPoint.position : transform.position + transform.forward * 1f);
                Current = null;
                AudioFX.Play3D(SoundSynth.Creak(), transform.position, 0.4f, 1f, 10f, 1.3f);
                Noise.Emit(transform.position, 4f);
                return;
            }
            var takas = TakasAI.I;
            // caught entering?
            if (takas != null && takas.CanSeePlayer && takas.DistanceToPlayer < 14f)
                takas.SawPlayerHide(this);
            Current = this;
            who.Torch?.ForceOff();
            who.Player.Hide(viewPoint ? viewPoint : transform);
            AudioFX.Play3D(SoundSynth.Creak(), transform.position, 0.4f, 1f, 10f, 1.1f);
        }

        void OnDisable() { if (Current == this) Current = null; }
    }
}
