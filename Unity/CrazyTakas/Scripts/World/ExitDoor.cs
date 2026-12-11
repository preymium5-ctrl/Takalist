using UnityEngine;

namespace CrazyTakas
{
    /// <summary>
    /// The mansion's main door. Magnetically sealed until all 3 generators run, then needs the main key.
    /// </summary>
    public class ExitDoor : Interactable
    {
        public bool powered;
        public Light indicator;
        public Transform leftLeaf, rightLeaf;
        bool opening;
        float openT;
        AudioSource hum;

        void Start()
        {
            hum = AudioFX.Loop(gameObject, SoundSynth.GeneratorLoop(), 0f, 1f, 8f, 1f, false);
            hum.pitch = 3.2f; // electric magnetic-lock whine
            SetIndicator();
        }

        public void SetPowered(bool p)
        {
            powered = p;
            if (p)
            {
                AudioFX.Play3D(SoundSynth.PowerUp(), transform.position, 0.9f, 2f, 30f);
                hum.volume = 0.12f;
                hum.Play();
            }
            SetIndicator();
        }

        void SetIndicator()
        {
            if (!indicator) return;
            indicator.enabled = true;
            indicator.color = powered ? new Color(1f, 0.55f, 0.1f) : new Color(0.25f, 0.02f, 0.02f);
            indicator.intensity = powered ? 30f : 4f;
        }

        public override string Prompt(PlayerInteractor who)
        {
            if (opening) return null;
            if (!powered) return "MAIN DOOR - sealed. The lock panel has no power.";
            if (!who.hasKey) return "MAIN DOOR - locked. You need the main key.";
            return "[Hold E] Unlock the main door and ESCAPE";
        }

        public override bool CanInteract(PlayerInteractor who) => powered && who.hasKey && !opening;
        public override float HoldTime(PlayerInteractor who) => 2.2f;

        public override void Interact(PlayerInteractor who)
        {
            if (!CanInteract(who))
            {
                AudioFX.Play3D(SoundSynth.Unlock(), transform.position, 0.3f, 1f, 6f, 0.6f); // rattle
                return;
            }
            opening = true;
            AudioFX.Play3D(SoundSynth.Unlock(), transform.position, 1f, 1f, 15f);
            if (indicator) indicator.color = new Color(0.3f, 1f, 0.3f);
            hum.Stop();
            GameManager.I?.OnEscape();
        }

        void Update()
        {
            if (!opening) return;
            openT = Mathf.MoveTowards(openT, 1f, Time.deltaTime * 0.35f);
            float a = Mathf.SmoothStep(0f, 1f, openT) * 95f;
            if (leftLeaf) leftLeaf.localRotation = Quaternion.Euler(0, -a, 0);
            if (rightLeaf) rightLeaf.localRotation = Quaternion.Euler(0, a, 0);
        }
    }
}
