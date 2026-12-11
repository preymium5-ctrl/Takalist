using UnityEngine;

namespace CrazyTakas
{
    /// <summary>Base class for anything the player can use (look at it, press / hold E).</summary>
    public abstract class Interactable : MonoBehaviour
    {
        /// <summary>Text shown when looking at it. Return null to hide the prompt.</summary>
        public abstract string Prompt(PlayerInteractor who);
        /// <summary>Seconds E must be held. 0 = press.</summary>
        public virtual float HoldTime(PlayerInteractor who) => 0f;
        public virtual bool CanInteract(PlayerInteractor who) => true;
        public abstract void Interact(PlayerInteractor who);
        public virtual void OnHoldTick(PlayerInteractor who, float progress) { }
        public virtual void OnHoldCancel(PlayerInteractor who) { }
    }

    /// <summary>Raycasts from the camera, shows prompts and runs press/hold interactions. Holds the inventory.</summary>
    public class PlayerInteractor : MonoBehaviour
    {
        public float reach = 2.4f;
        public Camera cam;
        public int gasCarried;
        public int maxGasCarried = 2;
        public bool hasKey;

        public PlayerController Player { get; private set; }
        public Flashlight Torch { get; private set; }

        Interactable current;
        float hold;

        void Awake()
        {
            Player = GetComponent<PlayerController>();
            Torch = GetComponentInChildren<Flashlight>(true);
            if (cam == null) cam = GetComponentInChildren<Camera>();
        }

        void Update()
        {
            var hud = HUD.I;
            if (hud == null) return;
            if (hud.BlockGameplay || !Player.ControlEnabled)
            {
                hud.ClearPrompt();
                CancelHold();
                return;
            }

            Interactable target = null;
            if (Player.IsHidden)
            {
                target = HidingSpot.Current;
            }
            else
            {
                var ray = new Ray(cam.transform.position, cam.transform.forward);
                if (Physics.SphereCast(ray, 0.08f, out var hit, reach, ~0, QueryTriggerInteraction.Collide))
                    target = hit.collider.GetComponentInParent<Interactable>();
            }

            if (target != current)
            {
                CancelHold();
                current = target;
            }

            if (current == null || !current.isActiveAndEnabled)
            {
                hud.ClearPrompt();
                return;
            }

            string p = current.Prompt(this);
            if (p == null) { hud.ClearPrompt(); return; }
            float need = current.CanInteract(this) ? current.HoldTime(this) : 0f;

            if (!current.CanInteract(this))
            {
                hud.Prompt(p);
                if (InputWrap.InteractDown()) current.Interact(this); // lets it explain why ("It's locked")
                return;
            }

            if (need <= 0f)
            {
                hud.Prompt(p);
                if (InputWrap.InteractDown()) current.Interact(this);
                return;
            }

            if (InputWrap.InteractHeld())
            {
                hold += Time.deltaTime;
                current.OnHoldTick(this, hold / need);
                hud.Prompt(p, hold / need);
                if (hold >= need)
                {
                    hold = 0f;
                    current.Interact(this);
                }
            }
            else
            {
                if (hold > 0f) current.OnHoldCancel(this);
                hold = 0f;
                hud.Prompt(p);
            }
        }

        void CancelHold()
        {
            if (current != null && hold > 0f) current.OnHoldCancel(this);
            hold = 0f;
        }
    }
}
