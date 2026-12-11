using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CrazyTakas
{
    /// <summary>
    /// Opening: night drive through a snowstorm in the woods, news on the radio about Crazy Takas,
    /// a howl in the distance, the car dies near an abandoned mansion. You walk up, read the
    /// newspaper pinned at the entrance, and go inside.
    /// </summary>
    public class IntroSequence : MonoBehaviour
    {
        public static IntroSequence I { get; private set; }

        [Header("Refs (filled by the builder)")]
        public Transform car;
        public List<Transform> path = new List<Transform>();
        public Camera driveCam;
        public List<Light> headlights = new List<Light>();
        public PlayerController player;
        public Transform playerStart;      // optional; default = driver's side of the stopped car
        public Transform mansionLook;      // the mansion's front door
        public Transform howlSource;       // somewhere deep in the woods
        public NewsBoard board;
        public string mansionScene = "Mansion";
        public float driveSpeed = 8f;

        bool skip, driving, paperRead, entering;
        float camYaw, camPitch, speed;
        AudioSource engine, radio;
        HUD hud;

        void Awake()
        {
            I = this;
            if (driveCam) camRest = driveCam.transform.localPosition;
        }

        void Start()
        {
            hud = HUD.I;
            StartCoroutine(Co_Intro());
        }

        // waits, but can be cut short with Space/Enter (skip the cutscene)
        IEnumerator Wait(float s)
        {
            float t = 0f;
            while (t < s && !skip) { t += Time.deltaTime; yield return null; }
        }

        void Say(string text, float seconds) { if (!skip) hud?.Subtitle(text, seconds); }

        IEnumerator Radio(string text, float seconds, int seed)
        {
            if (skip) yield break;
            hud?.Subtitle("RADIO:  " + text, seconds);
            var v = AudioFX.Play2D(SoundSynth.RadioVoice(seconds, seed), 0.55f);
            if (v) { var lp = v.gameObject.AddComponent<AudioHighPassFilter>(); lp.cutoffFrequency = 500f; }
            yield return Wait(seconds + 0.4f);
        }

        IEnumerator Co_Intro()
        {
            // ---------------- setup
            player.gameObject.SetActive(false);
            if (driveCam) driveCam.gameObject.SetActive(true);
            if (hud) { hud.showVitals = false; hud.objective = ""; hud.SetFade(1f); }
            engine = AudioFX.Loop(car.gameObject, SoundSynth.CarEngineLoop(), 0.45f, 2f, 40f, 0.3f);
            radio = AudioFX.Loop(car.gameObject, SoundSynth.RadioStatic(), 0.08f, 1f, 10f, 0f);
            if (path.Count > 0) { car.position = path[0].position; if (path.Count > 1) car.rotation = Quaternion.LookRotation(Flat(path[1].position - path[0].position)); }
            driving = true;
            speed = driveSpeed;
            StartCoroutine(Co_Drive());

            // ---------------- title
            hud?.Title("CRAZY TAKAS", "a fan-made horror game");
            yield return Wait(1.5f);
            hud?.FadeTo(0f, 4f);
            yield return Wait(4.5f);
            hud?.Title(null, null);
            hud?.Center("Press SPACE to skip", 3f);

            // ---------------- radio news
            yield return Radio("...police are still searching the forest after another disappearance this week...", 5f, 1);
            yield return Radio("...the suspect, known only as \"Crazy Takas\", was born in Cabanatuan City, in the Philippines...", 5.5f, 2);
            yield return Radio("...taken as a boy, reportedly for illegal human experiments in Russia. Doctors who examined the site...", 6f, 3);
            yield return Radio("...he is heavyset, wears pink glasses, and is extremely dangerous. Do not approach him...", 5.5f, 4);
            yield return Radio("...if you hear howling in the woods, leave the area immedi--", 3.5f, 5);
            if (!skip && radio) radio.volume = 0.3f; // signal lost
            yield return Wait(1.5f);
            Say("...and the signal's gone. Perfect.", 3f);
            yield return Wait(3.5f);

            // ---------------- howl in the distance
            if (!skip)
            {
                Vector3 hp = howlSource ? howlSource.position : car.position + car.forward * 150f;
                AudioFX.Play3D(SoundSynth.Howl(), hp, 1f, 40f, 500f, 0.95f, true, 0.85f);
            }
            yield return Wait(4f);
            Say("What... was that?", 3f);
            yield return Wait(4f);

            // ---------------- the car dies
            while (!skip && driving && Remaining() > 25f) yield return null;
            if (!skip)
            {
                AudioFX.Play3D(SoundSynth.EngineDie(), car.position, 0.9f, 2f, 40f, 1f, false, 0.3f);
                StartCoroutine(Co_Headlights());
            }
            float slow = 0f;
            while (!skip && driving && speed > 0.05f) { slow += Time.deltaTime; speed = Mathf.MoveTowards(speed, 0f, Time.deltaTime * 2.2f); if (engine) engine.volume = Mathf.Lerp(0.45f, 0f, slow / 1.5f); yield return null; }
            driving = false;
            if (engine) engine.Stop();
            if (radio) radio.Stop();
            Say("No, no, no... come on!", 2.5f);
            yield return Wait(3f);
            Say("Dead. In the middle of nowhere, in a blizzard.", 3.5f);
            yield return Wait(3.5f);
            Say("There's a house up there. Maybe someone has a phone.", 4f);
            yield return Wait(2.5f);

            // ---------------- hand control to the player
            hud?.FadeTo(1f, 0.8f);
            yield return new WaitForSeconds(0.9f);
            skip = false;
            driving = false;
            if (engine) engine.Stop();
            if (radio) radio.Stop();
            foreach (var l in headlights) if (l) l.intensity *= 0.15f;
            if (driveCam) driveCam.gameObject.SetActive(false);
            player.gameObject.SetActive(true);
            player.outdoors = true;
            {
                // step out on the driver's side of wherever the car stopped
                Vector3 sp = playerStart ? playerStart.position : car.TransformPoint(new Vector3(1.9f, 0.05f, 0.2f));
                Vector3 look = mansionLook ? mansionLook.position - sp : car.forward;
                player.Teleport(sp, Quaternion.LookRotation(Flat(look)).eulerAngles.y);
            }
            player.SetControl(true);
            AudioFX.Play3D(SoundSynth.DoorSlam(), car.position, 0.5f, 1f, 20f, 1.3f); // car door
            if (hud) { hud.showVitals = true; hud.objective = "Walk up to the mansion."; hud.FadeTo(0f, 1.5f); }
            hud?.Subtitle("F toggles the flashlight. Hold SHIFT to run.", 4f);

            // ---------------- walk to the porch
            while (board != null && Vector3.Distance(player.transform.position, board.transform.position) > 7f) yield return null;
            if (!paperRead)
            {
                Say("Something's pinned next to the door... a newspaper?", 3.5f);
                if (hud) hud.objective = "Read the newspaper pinned by the door.";
            }
        }

        IEnumerator Co_Drive()
        {
            int i = 1;
            while (driving && i < path.Count)
            {
                if (skip)
                {
                    // jump to the end of the drive
                    car.position = path[path.Count - 1].position;
                    car.rotation = Quaternion.LookRotation(Flat(path[path.Count - 1].position - path[path.Count - 2].position));
                    break;
                }
                Vector3 target = path[i].position;
                Vector3 to = target - car.position;
                if (Flat(to).magnitude < 1.5f) { i++; continue; }
                Quaternion want = Quaternion.LookRotation(Flat(to));
                car.rotation = Quaternion.Slerp(car.rotation, want, Time.deltaTime * 1.6f);
                car.position += car.forward * speed * Time.deltaTime;
                car.position = new Vector3(car.position.x, Mathf.Lerp(car.position.y, target.y, Time.deltaTime * 2f), car.position.z);
                // a little bumpy road shake
                if (driveCam) driveCam.transform.localPosition = camRest + new Vector3(0, Mathf.PerlinNoise(Time.time * 6f, 0f) * 0.015f * speed / driveSpeed, 0);
                yield return null;
            }
            driving = false;
        }

        Vector3 camRest;

        IEnumerator Co_Headlights()
        {
            float[] intens = new float[headlights.Count];
            for (int i = 0; i < headlights.Count; i++) intens[i] = headlights[i] ? headlights[i].intensity : 0;
            for (int k = 0; k < 14; k++)
            {
                float m = Random.value < 0.5f ? 0.05f : 1f;
                for (int i = 0; i < headlights.Count; i++) if (headlights[i]) headlights[i].intensity = intens[i] * m;
                yield return new WaitForSeconds(Random.Range(0.04f, 0.18f));
            }
            for (int i = 0; i < headlights.Count; i++) if (headlights[i]) headlights[i].intensity = intens[i] * 0.3f;
        }

        float Remaining()
        {
            if (path.Count == 0) return 0f;
            return Vector3.Distance(car.position, path[path.Count - 1].position);
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude < 1e-4f ? Vector3.forward : v; }

        void Update()
        {
            if (driveCam && driveCam.gameObject.activeSelf)
            {
                if (InputWrap.SkipDown()) skip = true;
                Vector2 look = InputWrap.Look();
                camYaw = Mathf.Clamp(camYaw + look.x, -75f, 75f);
                camPitch = Mathf.Clamp(camPitch - look.y, -25f, 30f);
                driveCam.transform.localRotation = Quaternion.Euler(camPitch, camYaw, 0);
            }
        }

        // ------------------------------------------------------------------ called by props
        public void OnNewspaperRead()
        {
            if (paperRead) return;
            paperRead = true;
            StartCoroutine(Co_AfterPaper());
        }

        IEnumerator Co_AfterPaper()
        {
            while (hud != null && hud.ReadingPaper) yield return null;
            yield return new WaitForSeconds(0.5f);
            Say("Cabanatuan... Russia... experiments. That's the guy from the radio.", 4.5f);
            Say("And this is the house in the photo. I should NOT be here.", 4f);
            Say("But the car is dead and I'll freeze out here. I need a phone.", 4.5f);
            if (hud) hud.objective = "Enter the mansion.";
        }

        public void EnterMansion()
        {
            if (entering) return;
            entering = true;
            StartCoroutine(Co_Enter());
        }

        IEnumerator Co_Enter()
        {
            player.SetControl(false);
            if (mansionLook) AudioFX.Play3D(SoundSynth.Creak(), mansionLook.position, 0.8f, 1f, 15f, 0.7f);
            hud?.FadeTo(1f, 1.6f);
            yield return new WaitForSeconds(2f);
            SceneManager.LoadScene(mansionScene);
        }
    }
}
