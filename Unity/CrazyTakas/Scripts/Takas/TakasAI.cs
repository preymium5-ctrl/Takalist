using UnityEngine;
using UnityEngine.AI;

namespace CrazyTakas
{
    /// <summary>
    /// Crazy Takas. Sleeps at first, then roams the mansion. Hears footsteps and (very well) generators,
    /// sees the player (and the flashlight beam), chases, searches, and kills.
    /// Anger (0..4) rises with every generator: faster, sharper senses, more howling, roams closer to you.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class TakasAI : MonoBehaviour
    {
        public static TakasAI I { get; private set; }
        public enum State { Dormant, Wander, Investigate, Chase, Search, DragOut, Kill, Frozen }

        [Header("Refs")]
        public Transform eyes;            // head height, looks forward
        public Transform faceTarget;      // what the camera stares at when you die
        public Bounds roamArea = new Bounds(new Vector3(24, 1, 18), new Vector3(48, 4, 36));

        [Header("Tuning")]
        public float dormantTime = 40f;
        public float walkSpeed = 1.5f;
        public float chaseSpeed = 3.7f;
        public float sightRange = 15f;
        public float fov = 115f;
        public float hearingScale = 1f;
        public float killDistance = 1.35f;
        [Range(0, 4)] public int anger;

        public State Current { get; private set; } = State.Dormant;
        public bool CanSeePlayer { get; private set; }
        public float DistanceToPlayer { get; private set; } = 999f;
        public Transform FaceTarget => faceTarget ? faceTarget : transform;
        public float Speed01 => agent && agent.enabled ? agent.velocity.magnitude / Mathf.Max(0.1f, chaseSpeed) : 0f;
        public bool Aggressive => Current == State.Chase || Current == State.DragOut || Current == State.Kill;
        public float ScreamT { get; private set; } = -10f; // Time.time of last scream (animator uses it)

        NavMeshAgent agent;
        PlayerController player;
        Flashlight torch;
        AudioSource breath;
        float stateTime, nextHowl, lastSeen = -99f, stepDist, repathT, lostT, nextFlicker;
        Vector3 lastKnown, lastPos;
        HidingSpot sawHide;
        bool navReady;

        void Awake()
        {
            I = this;
            agent = GetComponent<NavMeshAgent>();
            agent.enabled = false; // enabled once the runtime NavMesh exists
        }

        void Start()
        {
            player = FindAnyObjectByType<PlayerController>();
            torch = player ? player.GetComponentInChildren<Flashlight>(true) : null;
            if (eyes == null) eyes = transform;
            breath = AudioFX.Loop(gameObject, SoundSynth.Breath(), 0.9f, 1.2f, 11f);
            breath.pitch = 0.85f;
            Noise.OnNoise += OnNoise;
            nextHowl = Time.time + dormantTime * 0.6f;
            TryEnableAgent();
            Set(State.Dormant);
            lastPos = transform.position;
        }

        void OnDestroy()
        {
            Noise.OnNoise -= OnNoise;
            if (I == this) I = null;
        }

        void TryEnableAgent()
        {
            if (navReady) return;
            if (NavMesh.SamplePosition(transform.position, out var hit, 4f, NavMesh.AllAreas))
            {
                transform.position = hit.position;
                agent.enabled = true;
                agent.Warp(hit.position);
                agent.angularSpeed = 540f;
                agent.acceleration = 14f;
                agent.stoppingDistance = 0.4f;
                agent.autoBraking = true;
                navReady = true;
            }
        }

        // ------------------------------------------------------------------ public hooks
        public void AddAnger(int a)
        {
            anger = Mathf.Clamp(anger + a, 0, 4);
            Howl(true);
        }

        public void Enrage() { anger = 4; Howl(true); }

        public void HearLoudNoise(Vector3 pos)
        {
            if (Current == State.Dormant) Set(State.Wander); // the generator woke him
            if (Current == State.Chase || Current == State.Kill || Current == State.DragOut) return;
            lastKnown = pos;
            Set(State.Investigate);
        }

        public void SawPlayerHide(HidingSpot spot)
        {
            sawHide = spot;
        }

        public void Freeze()
        {
            Set(State.Frozen);
        }

        // ------------------------------------------------------------------ senses
        void OnNoise(Vector3 pos, float radius)
        {
            if (Current == State.Kill || Current == State.Frozen || Current == State.DragOut) return;
            float r = radius * hearingScale * (1f + 0.2f * anger);
            if (Vector3.Distance(pos, transform.position) > r) return;
            if (Current == State.Dormant && radius < 20f) return; // only big noises wake him early
            if (Current == State.Chase) return;
            lastKnown = pos;
            if (Current != State.Investigate) Set(State.Investigate);
            else Go(pos);
        }

        void Look()
        {
            CanSeePlayer = false;
            if (player == null) return;
            Vector3 pEye = player.cam ? player.cam.transform.position : player.transform.position + Vector3.up * 1.6f;
            DistanceToPlayer = Vector3.Distance(transform.position, player.transform.position);
            if (player.IsHidden) return;

            float range = sightRange + anger * 3f;
            if (torch != null && torch.IsOn) range *= 1.45f;      // the beam gives you away
            if (player.IsCrouching) range *= 0.7f;
            if (DistanceToPlayer > range) return;

            Vector3 from = eyes.position;
            Vector3 to = pEye - from;
            bool close = DistanceToPlayer < 2.2f; // feels you right behind him
            if (!close && Vector3.Angle(transform.forward, to) > fov * 0.5f) return;
            if (Physics.Raycast(from, to.normalized, out var hit, to.magnitude + 0.2f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<PlayerController>() == null) return;
            }
            CanSeePlayer = true;
        }

        // ------------------------------------------------------------------ brain
        void Set(State s)
        {
            var prev = Current;
            Current = s;
            stateTime = 0f;
            if (!navReady) return;
            agent.isStopped = s == State.Dormant || s == State.Frozen || s == State.Kill;
            switch (s)
            {
                case State.Wander:
                    agent.speed = walkSpeed + anger * 0.22f;
                    PickWanderPoint();
                    break;
                case State.Investigate:
                    agent.speed = walkSpeed * 1.5f + anger * 0.3f;
                    Go(lastKnown);
                    break;
                case State.Chase:
                    agent.speed = chaseSpeed + anger * 0.3f;
                    if (prev != State.Chase && Time.time - ScreamT > 4f) Scream();
                    AmbientDirector.I?.ChaseStarted();
                    break;
                case State.Search:
                    agent.speed = walkSpeed * 1.3f + anger * 0.25f;
                    Go(lastKnown);
                    lostT = 0f;
                    break;
                case State.DragOut:
                    agent.speed = chaseSpeed + 0.5f;
                    break;
            }
        }

        void Update()
        {
            if (!navReady) { TryEnableAgent(); if (!navReady) return; }
            float dt = Time.deltaTime;
            stateTime += dt;
            Look();
            if (CanSeePlayer) { lastSeen = Time.time; lastKnown = player.transform.position; }

            switch (Current)
            {
                case State.Dormant:
                    if (stateTime > dormantTime) { Howl(true); Set(State.Wander); }
                    break;

                case State.Wander:
                    if (CanSeePlayer) { Set(State.Chase); break; }
                    if (Arrived() || stateTime > 25f) { stateTime = 0f; PickWanderPoint(); }
                    break;

                case State.Investigate:
                    if (CanSeePlayer) { Set(State.Chase); break; }
                    if (Arrived())
                    {
                        // look around a bit, then search the area
                        if (stateTime > 2.5f) Set(State.Search);
                    }
                    else if (stateTime > 30f) Set(State.Wander);
                    break;

                case State.Chase:
                    UpdateChase(dt);
                    break;

                case State.Search:
                    if (CanSeePlayer) { Set(State.Chase); break; }
                    lostT += dt;
                    if (Arrived())
                    {
                        Vector3 p = lastKnown + Random.insideUnitSphere * 7f;
                        p.y = lastKnown.y;
                        Go(p);
                    }
                    if (lostT > 14f + anger * 3f) Set(State.Wander);
                    break;

                case State.DragOut:
                    if (sawHide == null || HidingSpot.Current != sawHide || !player.IsHidden) { sawHide = null; Set(State.Search); break; }
                    Vector3 front = sawHide.exitPoint ? sawHide.exitPoint.position : sawHide.transform.position;
                    Go(front);
                    if (Vector3.Distance(transform.position, front) < 1.3f) Kill();
                    break;
            }

            Sounds(dt);
        }

        void UpdateChase(float dt)
        {
            if (player.IsHidden)
            {
                if (sawHide != null && HidingSpot.Current == sawHide) { Set(State.DragOut); return; }
                Set(State.Search);
                return;
            }
            repathT -= dt;
            if (repathT <= 0f) { repathT = 0.2f; Go(CanSeePlayer ? player.transform.position : lastKnown); }
            FaceTowards(player.transform.position, dt);

            if (CanSeePlayer && DistanceToPlayer < killDistance) { Kill(); return; }
            // lost sight for a while -> search
            if (Time.time - lastSeen > 4f + anger) Set(State.Search);
        }

        void Kill()
        {
            if (Current == State.Kill) return;
            Set(State.Kill);
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
            FaceTowards(player.transform.position, 1f);
            ScreamT = Time.time;
            GameManager.I?.PlayerCaught(this);
        }

        void FaceTowards(Vector3 p, float dt)
        {
            Vector3 d = p - transform.position; d.y = 0;
            if (d.sqrMagnitude < 0.01f) return;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), Mathf.Clamp01(dt * 8f));
        }

        void PickWanderPoint()
        {
            // the angrier he gets, the closer to the player he roams ("he's hunting you")
            Vector3 center = roamArea.center;
            float spread = Mathf.Max(roamArea.extents.x, roamArea.extents.z);
            if (player != null && anger > 0)
            {
                center = Vector3.Lerp(roamArea.center, player.transform.position, 0.35f + anger * 0.15f);
                spread = Mathf.Lerp(spread, 6f, anger / 4f);
            }
            for (int i = 0; i < 12; i++)
            {
                Vector3 p = center + new Vector3(Random.Range(-spread, spread), 0, Random.Range(-spread, spread));
                p.y = roamArea.center.y;
                if (NavMesh.SamplePosition(p, out var hit, 3f, NavMesh.AllAreas)) { Go(hit.position); return; }
            }
        }

        void Go(Vector3 p)
        {
            if (!agent.enabled || !agent.isOnNavMesh) return;
            if (NavMesh.SamplePosition(p, out var hit, 3f, NavMesh.AllAreas)) agent.SetDestination(hit.position);
        }

        bool Arrived()
        {
            if (!agent.enabled || agent.pathPending) return false;
            return agent.remainingDistance <= agent.stoppingDistance + 0.3f;
        }

        // ------------------------------------------------------------------ audio
        void Scream()
        {
            ScreamT = Time.time;
            AudioFX.Play3D(SoundSynth.Scream(), FaceTarget.position, 1f, 2.5f, 45f, Random.Range(0.92f, 1.05f));
            AudioFX.Play2D(SoundSynth.Stinger(), 0.5f);
            if (player) player.Shake(0.15f, 0.4f);
        }

        void Howl(bool forced)
        {
            nextHowl = Time.time + Random.Range(35f, 70f) / (1f + anger * 0.4f);
            // a long echoing howl you can hear from anywhere in the mansion
            AudioFX.Play3D(SoundSynth.Howl(), FaceTarget.position, 1f, 8f, 220f, Random.Range(0.9f, 1.05f), true, 0.7f);
            if (player && forced) player.Shake(0.05f, 1.5f);
        }

        void Sounds(float dt)
        {
            if (Current != State.Dormant && Current != State.Frozen && Current != State.Kill && Time.time > nextHowl && Current != State.Chase)
                Howl(false);

            // breathing: heavier while hunting
            float targetVol = Current == State.Dormant ? 0.35f : Aggressive ? 1f : 0.75f;
            breath.volume = Mathf.MoveTowards(breath.volume, targetVol, dt);
            breath.pitch = Mathf.MoveTowards(breath.pitch, Aggressive ? 1.15f : 0.85f, dt * 0.5f);

            // heavy footsteps
            Vector3 pos = transform.position;
            stepDist += Vector3.Distance(new Vector3(pos.x, 0, pos.z), new Vector3(lastPos.x, 0, lastPos.z));
            lastPos = pos;
            float stride = Aggressive ? 1.15f : 0.75f;
            if (stepDist > stride)
            {
                stepDist = 0f;
                AudioFX.Play3D(SoundSynth.HeavyStep(), pos, Aggressive ? 1f : 0.75f, 2f, 28f, Random.Range(0.85f, 1.05f));
                if (player && DistanceToPlayer < 8f) player.Shake(0.02f * (8f - DistanceToPlayer) / 8f, 0.15f);
            }

            // electrical interference: your flashlight stutters when he is close
            if (torch != null && DistanceToPlayer < 7f && Time.time > nextFlicker)
            {
                nextFlicker = Time.time + Random.Range(1.5f, 4f) * (DistanceToPlayer / 7f + 0.3f);
                torch.Flicker(Random.Range(0.15f, 0.5f));
            }
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireCube(roamArea.center, roamArea.size);
            Gizmos.DrawWireSphere(transform.position, sightRange);
        }
    }
}
