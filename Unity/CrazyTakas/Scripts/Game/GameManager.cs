using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace CrazyTakas
{
    /// <summary>
    /// Mansion game loop: 6 gasoline cans (2 per generator) -> 3 generators -> main door gets power
    /// -> the main key spawns in a random room -> escape through the main door.
    /// Every generator that starts makes Crazy Takas angrier.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class GameManager : MonoBehaviour
    {
        public static GameManager I { get; private set; }

        [Header("Scene refs (filled by the builder)")]
        public PlayerController player;
        public List<Generator> generators = new List<Generator>();
        public ExitDoor exitDoor;
        public Transform exitOutside;            // where the camera drifts to on escape
        [Tooltip("Every possible gas can location. 6 random ones are activated.")]
        public List<GasCan> gasSpots = new List<GasCan>();
        public int gasToSpawn = 6;
        [Tooltip("Possible key locations. One random one is activated after all generators run.")]
        public List<MainKey> keySpots = new List<MainKey>();
        public List<BatteryPickup> batterySpots = new List<BatteryPickup>();
        public int batteriesToSpawn = 4;

        public int GasCollected { get; private set; }
        public int GeneratorsRunning { get; private set; }
        public bool KeySpawned { get; private set; }
        public bool Ended { get; private set; }

        PlayerInteractor interactor;
        float startTime;
        string keyRoomHint;

        void Awake()
        {
            I = this;
            if (player == null) player = FindAnyObjectByType<PlayerController>();
            interactor = player ? player.GetComponent<PlayerInteractor>() : null;
            ActivateRandom(gasSpots, gasToSpawn);
            ActivateRandom(batterySpots, batteriesToSpawn);
            foreach (var k in keySpots) if (k) k.gameObject.SetActive(false);
        }

        static void ActivateRandom<T>(List<T> list, int count) where T : Component
        {
            var pool = new List<T>();
            foreach (var x in list) if (x) { x.gameObject.SetActive(false); pool.Add(x); }
            for (int i = 0; i < count && pool.Count > 0; i++)
            {
                int r = Random.Range(0, pool.Count);
                pool[r].gameObject.SetActive(true);
                pool.RemoveAt(r);
            }
        }

        void Start()
        {
            startTime = Time.time;
            StartCoroutine(Co_Opening());
        }

        IEnumerator Co_Opening()
        {
            var hud = HUD.I;
            if (hud == null) yield break;
            hud.SetFade(1f);
            hud.showVitals = true;
            player.SetControl(false);
            yield return new WaitForSeconds(0.6f);
            AudioFX.Play2D(SoundSynth.DoorSlam(), 1f);
            player.Shake(0.25f, 0.5f);
            yield return new WaitForSeconds(0.8f);
            hud.FadeTo(0f, 2.5f);
            hud.Subtitle("The door slammed shut behind me...", 3.5f);
            yield return new WaitForSeconds(1.2f);
            player.SetControl(true);
            hud.Subtitle("Locked. And the lock panel is dead - no power at all.", 4f);
            hud.Subtitle("Three generators keep this place running. I'll need gasoline. Lots of it.", 5f);
            UpdateObjective();
        }

        // ------------------------------------------------------------------ progress events
        public void OnGasPicked()
        {
            GasCollected++;
            if (GasCollected == 1)
                HUD.I?.Subtitle("Gasoline. Two of these should run one generator.", 4f);
            UpdateObjective();
        }

        public void OnGeneratorFueled(Generator g)
        {
            if (g.fuel >= g.fuelNeeded)
                HUD.I?.Subtitle("It's full. Now pull the cord... it's going to be loud.", 4f);
            UpdateObjective();
        }

        public void OnGeneratorStarted(Generator g)
        {
            GeneratorsRunning++;
            // the whole mansion hears it
            Noise.Emit(g.transform.position, 80f);
            var t = TakasAI.I;
            if (t != null)
            {
                t.AddAnger(1);
                t.HearLoudNoise(g.transform.position);
            }
            AmbientDirector.I?.Stinger();

            if (GeneratorsRunning == 1)
                HUD.I?.Subtitle("That noise... he definitely heard that.", 4f);
            else if (GeneratorsRunning == 2)
                HUD.I?.Subtitle("Two down. He sounds angrier every time.", 4f);

            if (GeneratorsRunning >= generators.Count && generators.Count > 0)
                StartCoroutine(Co_AllPowered());
            UpdateObjective();
        }

        IEnumerator Co_AllPowered()
        {
            yield return new WaitForSeconds(2.5f);
            if (exitDoor) exitDoor.SetPowered(true);
            SpawnKey();
            HUD.I?.Subtitle("Power's back - the main door lock just came on.", 4f);
            HUD.I?.Subtitle("Now I need the main key. It has to be in one of the rooms.", 4.5f);
            TakasAI.I?.Enrage();
            UpdateObjective();
        }

        void SpawnKey()
        {
            if (KeySpawned) return;
            KeySpawned = true;
            var pool = keySpots.FindAll(k => k != null);
            if (pool.Count == 0) return;
            // prefer a spot not right next to the player
            MainKey pick = pool[Random.Range(0, pool.Count)];
            for (int i = 0; i < 6; i++)
            {
                var c = pool[Random.Range(0, pool.Count)];
                if (player == null || Vector3.Distance(c.transform.position, player.transform.position) > 12f) { pick = c; break; }
            }
            pick.gameObject.SetActive(true);
            var room = pick.GetComponentInParent<RoomTag>();
            keyRoomHint = room ? room.roomName : null;
            AudioFX.Play3D(SoundSynth.KeyJingle(), pick.transform.position, 0.5f, 2f, 30f, 0.8f, true);
        }

        public void OnKeyPicked()
        {
            HUD.I?.Subtitle("The main key! Now get to the front door. Run.", 4f);
            TakasAI.I?.HearLoudNoise(player.transform.position);
            UpdateObjective();
        }

        void UpdateObjective()
        {
            var hud = HUD.I;
            if (hud == null) return;
            int fuelInGens = 0, carried = interactor ? interactor.gasCarried : 0;
            foreach (var g in generators) if (g) fuelInGens += g.fuel;
            int total = generators.Count;

            if (GeneratorsRunning < total)
            {
                hud.objective =
                    $"Find gasoline cans  ({GasCollected}/{gasToSpawn} found, carrying {carried})\n" +
                    $"Fuel and start the generators  ({GeneratorsRunning}/{total} running)";
            }
            else if (interactor == null || !interactor.hasKey)
            {
                hud.objective = "All generators are running.\nFind the MAIN KEY" +
                                (keyRoomHint != null ? $"  (you heard something in the {keyRoomHint})" : "");
            }
            else
            {
                hud.objective = "Escape through the MAIN DOOR in the foyer!";
            }
        }

        void Update()
        {
            // keep "carrying" count fresh (pouring changes it)
            if (!Ended && Time.frameCount % 15 == 0) UpdateObjective();
        }

        // ------------------------------------------------------------------ endings
        public void PlayerCaught(TakasAI takas)
        {
            if (Ended) return;
            Ended = true;
            StartCoroutine(Co_Death(takas));
        }

        IEnumerator Co_Death(TakasAI takas)
        {
            var hud = HUD.I;
            player.SetControl(false);
            if (player.IsHidden)
            {
                Vector3 outPos = HidingSpot.Current && HidingSpot.Current.exitPoint
                    ? HidingSpot.Current.exitPoint.position
                    : takas.transform.position + takas.transform.forward * 1.0f;
                player.Unhide(outPos);
            }
            player.LookAt(takas.FaceTarget);
            interactor?.Torch?.Flicker(2f);
            AudioFX.Play3D(SoundSynth.Scream(), takas.FaceTarget.position, 1f, 2f, 40f, 0.95f);
            player.Shake(0.5f, 1.6f);
            hud?.RedFlash(1f);
            yield return new WaitForSeconds(1.1f);
            AudioFX.Play2D(SoundSynth.Stinger(), 1f, 0.7f);
            hud?.FadeTo(1f, 0.12f, new Color(0.08f, 0f, 0f));
            yield return new WaitForSeconds(1.6f);
            AudioListener.volume = 0.6f;
            hud?.BigScreen("YOU DIED",
                "Crazy Takas found you.\n\n" +
                $"Generators running: {GeneratorsRunning}/{generators.Count}\n\nPress R to try again");
        }

        public void OnEscape()
        {
            if (Ended) return;
            Ended = true;
            StartCoroutine(Co_Escape());
        }

        IEnumerator Co_Escape()
        {
            var hud = HUD.I;
            player.SetControl(false);
            TakasAI.I?.Freeze();
            if (exitDoor) player.LookAt(exitDoor.transform);
            yield return new WaitForSeconds(2.5f);
            AudioFX.Play2D(SoundSynth.Wind(), 0.9f);
            hud?.FadeTo(1f, 2.5f, Color.white);
            yield return new WaitForSeconds(2.6f);
            hud?.SetFade(1f);
            hud?.FadeTo(1f, 0.01f, Color.black);
            yield return new WaitForSeconds(1.5f);
            // a final howl behind you...
            var howl = AudioFX.Play2D(SoundSynth.Howl(), 0.55f, 0.92f);
            if (howl) AudioFX.AddEcho(howl.gameObject, 0.55f);
            float t = Time.time - startTime;
            hud?.BigScreen("YOU ESCAPED",
                "...but somewhere deep in the woods, a howl answers.\n\n" +
                $"Time: {(int)(t / 60)}:{(int)(t % 60):00}\n\nPress R to play again");
        }
    }
}
