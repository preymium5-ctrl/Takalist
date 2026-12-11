using UnityEngine;

namespace CrazyTakas
{
    /// <summary>The newspaper pinned at the mansion entrance about Crazy Takas.</summary>
    public class NewsBoard : Interactable
    {
        public bool hasBeenRead;
        public override string Prompt(PlayerInteractor who) => hasBeenRead ? "[E] Read the newspaper again" : "[E] Read the newspaper";
        public override void Interact(PlayerInteractor who)
        {
            hasBeenRead = true;
            AudioFX.Play3D(SoundSynth.Click(), transform.position, 0.3f, 1f, 5f, 0.5f);
            HUD.I?.ShowNewspaper();
            IntroSequence.I?.OnNewspaperRead();
        }
    }
}
