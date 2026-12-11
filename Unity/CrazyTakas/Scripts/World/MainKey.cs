using UnityEngine;

namespace CrazyTakas
{
    /// <summary>The main door key. Only spawns after all generators run.</summary>
    public class MainKey : Interactable
    {
        float t;
        Vector3 basePos;
        void Start() => basePos = transform.position;
        void Update()
        {
            t += Time.deltaTime;
            transform.position = basePos + Vector3.up * (Mathf.Sin(t * 2f) * 0.015f);
            transform.Rotate(0, 25f * Time.deltaTime, 0, Space.World);
        }
        public override string Prompt(PlayerInteractor who) => "[E] Take the MAIN KEY";
        public override void Interact(PlayerInteractor who)
        {
            who.hasKey = true;
            AudioFX.Play3D(SoundSynth.KeyJingle(), transform.position, 0.8f, 1f, 10f);
            GameManager.I?.OnKeyPicked();
            gameObject.SetActive(false);
        }
    }
}
