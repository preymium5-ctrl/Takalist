using UnityEngine;

namespace CrazyTakas
{
    /// <summary>The mansion's front door seen from outside (intro). Entering loads the Mansion scene.</summary>
    public class EntranceDoor : Interactable
    {
        public NewsBoard board;
        bool used;

        public override string Prompt(PlayerInteractor who)
        {
            if (used) return null;
            if (board != null && !board.hasBeenRead) return "Something is pinned to the board next to the door...";
            return "[E] Enter the mansion";
        }

        public override bool CanInteract(PlayerInteractor who) => !used && (board == null || board.hasBeenRead);

        public override void Interact(PlayerInteractor who)
        {
            if (!CanInteract(who)) return;
            used = true;
            IntroSequence.I?.EnterMansion();
        }
    }
}
