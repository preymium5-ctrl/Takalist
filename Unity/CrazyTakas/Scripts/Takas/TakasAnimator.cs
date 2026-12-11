using System.Collections.Generic;
using UnityEngine;

namespace CrazyTakas
{
    /// <summary>
    /// Procedural animation for the Blender rig (no animation clips needed):
    /// a heavy, hunched, lurching walk; a faster stumbling run with arms reaching forward;
    /// laboured breathing; jerky psychotic head twitches; a scream pose; and the long left arm that drags.
    /// The rig's facing is detected from the bones themselves, so the import axis doesn't matter.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class TakasAnimator : MonoBehaviour
    {
        public Transform model;              // the imported FBX instance (child of this object)
        public float extraYaw = 0f;          // manual fix if the model still faces the wrong way
        public float strideLength = 1.25f;   // metres per full walk cycle
        public bool autoFace = true;

        class B
        {
            public Transform t;
            public Quaternion restLocal, restRel;
            public Vector3 restLocalPos;
        }

        readonly Dictionary<string, B> bones = new Dictionary<string, B>();
        TakasAI ai;
        Quaternion rig, rigInv;              // rig frame (x right, y up, z forward) -> model space
        Quaternion hangL, hangR;             // brings A-pose arms down to hang
        Vector3 hipsRestModel;
        float phase, run, twitchT, aggroBlend, screamBlend, breathT;
        Quaternion twitch = Quaternion.identity, twitchTarget = Quaternion.identity;
        Vector3 lastPos;
        float speedSmoothed;

        void Awake()
        {
            ai = GetComponent<TakasAI>();
            if (model == null && transform.childCount > 0) model = transform.GetChild(0);
            if (model == null) { enabled = false; return; }

            foreach (var a in model.GetComponentsInChildren<Animator>(true)) a.enabled = false;
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.updateWhenOffscreen = true;

            string[] names = { "Hips", "Spine", "Chest", "Neck", "Head",
                "Shoulder.L", "UpperArm.L", "ForeArm.L", "Hand.L", "Thigh.L", "Shin.L", "Foot.L",
                "Shoulder.R", "UpperArm.R", "ForeArm.R", "Hand.R", "Thigh.R", "Shin.R", "Foot.R" };
            var all = model.GetComponentsInChildren<Transform>(true);
            foreach (var n in names)
            {
                string alt = n.Replace('.', '_');
                foreach (var t in all)
                    if (t.name == n || t.name == alt || t.name.EndsWith(":" + n)) { bones[n] = new B { t = t }; break; }
            }
            if (!bones.ContainsKey("Hips") || !bones.ContainsKey("Head") || !bones.ContainsKey("UpperArm.L") || !bones.ContainsKey("UpperArm.R"))
            {
                Debug.LogWarning("TakasAnimator: rig bones not found, procedural animation disabled.");
                enabled = false;
                return;
            }

            // ---- detect the rig frame from the bones (model space)
            Vector3 P(string n) => model.InverseTransformPoint(bones[n].t.position);
            Vector3 up = (P("Head") - P("Hips")).normalized;
            Vector3 right = P("UpperArm.R") - P("UpperArm.L");
            right = (right - up * Vector3.Dot(right, up)).normalized;
            Vector3 fwd = Vector3.Cross(right, up);
            rig = Quaternion.LookRotation(fwd, up);
            rigInv = Quaternion.Inverse(rig);

            // ---- make the model face this object's +Z (the NavMeshAgent's forward)
            if (autoFace)
            {
                Vector3 fwdParent = model.localRotation * fwd;
                fwdParent.y = 0;
                if (fwdParent.sqrMagnitude > 0.001f)
                    model.localRotation = Quaternion.FromToRotation(fwdParent.normalized, Vector3.forward) * model.localRotation;
            }
            model.localRotation = Quaternion.Euler(0, extraYaw, 0) * model.localRotation;

            // ---- rest pose
            Quaternion modelInv = Quaternion.Inverse(model.rotation);
            foreach (var b in bones.Values)
            {
                b.restLocal = b.t.localRotation;
                b.restRel = modelInv * b.t.rotation;
                b.restLocalPos = b.t.localPosition;
            }
            hipsRestModel = P("Hips");

            // ---- A-pose -> arms hanging (70%), expressed in rig space
            hangL = ArmHang("UpperArm.L", "ForeArm.L", up);
            hangR = ArmHang("UpperArm.R", "ForeArm.R", up);
            lastPos = transform.position;
        }

        Quaternion ArmHang(string upper, string fore, Vector3 upModel)
        {
            if (!bones.ContainsKey(fore)) return Quaternion.identity;
            Vector3 d = model.InverseTransformPoint(bones[fore].t.position) - model.InverseTransformPoint(bones[upper].t.position);
            Quaternion hangModel = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(d.normalized, -upModel), 0.72f);
            return rigInv * hangModel * rig;
        }

        /// <summary>Applies a rotation given in rig space (x right, y up, z forward), FK-style.</summary>
        void Rot(string n, Quaternion rRig)
        {
            if (!bones.TryGetValue(n, out var b)) return;
            Quaternion rModel = rig * rRig * rigInv;
            b.t.localRotation = b.restLocal * (Quaternion.Inverse(b.restRel) * rModel * b.restRel);
        }

        static Quaternion E(float x, float y, float z) => Quaternion.Euler(x, y, z);

        void LateUpdate()
        {
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 v = (transform.position - lastPos) / dt;
            lastPos = transform.position;
            v.y = 0;
            speedSmoothed = Mathf.Lerp(speedSmoothed, v.magnitude, dt * 6f);
            float speed = speedSmoothed;

            bool aggressive = ai != null && ai.Aggressive;
            bool dormant = ai != null && ai.Current == TakasAI.State.Dormant;
            aggroBlend = Mathf.MoveTowards(aggroBlend, aggressive ? 1f : 0f, dt * 2.5f);
            float screamAge = ai != null ? Time.time - ai.ScreamT : 99f;
            float screamTarget = screamAge < 1.4f ? 1f : 0f;
            screamBlend = Mathf.MoveTowards(screamBlend, screamTarget, dt * (screamTarget > 0 ? 7f : 2f));

            float move = Mathf.Clamp01(speed / 1.2f);                 // 0 idle .. 1 walking
            run = Mathf.MoveTowards(run, Mathf.Clamp01((speed - 1.8f) / 1.8f), dt * 2f); // 0 walk .. 1 run
            phase += speed / strideLength * dt * Mathf.PI * 2f;
            breathT += dt * Mathf.Lerp(1.4f, 3.2f, Mathf.Max(aggroBlend, run));

            float s = Mathf.Sin(phase), c = Mathf.Cos(phase);
            float breath = Mathf.Sin(breathT * Mathf.PI * 2f * 0.5f);

            // ---------------- head twitches (sudden, jerky)
            twitchT -= dt;
            if (twitchT <= 0f)
            {
                twitchT = Random.Range(0.25f, dormant ? 3f : 1.6f);
                bool big = Random.value < 0.3f;
                twitchTarget = E(Random.Range(-10f, 15f), Random.Range(-25f, 25f), Random.Range(-18f, 18f) * (big ? 2f : 0.6f));
            }
            twitch = Quaternion.Slerp(twitch, twitchTarget, dt * 18f); // snaps quickly = unnatural

            // ---------------- hips (bob, sway) - moved in model space
            if (bones.TryGetValue("Hips", out var hips))
            {
                float bob = (-Mathf.Abs(s) * 0.045f + 0.02f) * move * (1f + run * 0.6f);
                float drop = dormant ? -0.25f : -0.03f * aggroBlend; // dormant = crouched over
                Vector3 offRig = new Vector3(s * 0.03f * move, bob + drop, 0f);
                Vector3 targetModel = hipsRestModel + rig * offRig;
                hips.t.position = model.TransformPoint(targetModel);
                Rot("Hips", E(0, s * 9f * move, -s * 6f * move));
            }

            // ---------------- spine: hunched, heavier when running, breathing, scream arch
            float hunch = dormant ? 45f : Mathf.Lerp(14f, 28f, Mathf.Max(run, aggroBlend));
            float spineScream = -18f * screamBlend;
            Rot("Spine", E(hunch * 0.45f + spineScream * 0.4f + breath * 1.5f, -s * 6f * move, s * 3f * move));
            Rot("Chest", E(hunch * 0.4f + spineScream * 0.6f + breath * 2.5f, -s * 7f * move, 0));
            Rot("Neck", E(-hunch * 0.45f + 6f * screamBlend, 0, 0));

            // head: look toward the player when close, otherwise twitch around
            Quaternion headLook = Quaternion.identity;
            if (ai != null && Camera.main != null && ai.DistanceToPlayer < 12f)
            {
                Vector3 toCam = model.InverseTransformDirection(Camera.main.transform.position - bones["Head"].t.position);
                Vector3 r = rigInv * toCam;
                float yaw = Mathf.Clamp(Mathf.Atan2(r.x, r.z) * Mathf.Rad2Deg, -60f, 60f);
                float pitch = Mathf.Clamp(-Mathf.Atan2(r.y, new Vector2(r.x, r.z).magnitude) * Mathf.Rad2Deg, -30f, 30f);
                if (r.z > -0.2f) headLook = E(pitch, yaw, 0);
            }
            Quaternion headTwitch = Quaternion.Slerp(twitch, Quaternion.identity, screamBlend * 0.8f);
            Rot("Head", headLook * headTwitch * E(-hunch * 0.35f - 25f * screamBlend, 0, 0));

            // ---------------- arms
            // right arm swings; left arm (the lengthened, mutated one) dangles and drags
            float reach = Mathf.Max(aggroBlend * Mathf.Lerp(0.6f, 1f, run), screamBlend);
            float swingR = s * Mathf.Lerp(22f, 35f, run) * move;
            float swingL = -s * 10f * move;
            Quaternion reachR = E(-75f * reach, 0, 0);
            Quaternion reachL = E(-55f * reach, 0, 0);
            Rot("Shoulder.R", E(0, 0, (breath * 2f + 8f * screamBlend)));
            Rot("Shoulder.L", E(0, 0, -(breath * 2f + 8f * screamBlend)));
            Rot("UpperArm.R", Quaternion.Slerp(E(swingR, 0, 0), reachR, reach) * hangR);
            Rot("UpperArm.L", Quaternion.Slerp(E(swingL, 0, 4f), reachL, reach * 0.8f) * hangL);
            float elbowR = -Mathf.Lerp(15f, 55f, run) - 10f * Mathf.Max(0, -s) * move;
            Rot("ForeArm.R", E(elbowR * (1f - reach * 0.6f), 0, 0));
            Rot("ForeArm.L", E(-6f - 4f * c * move, 0, 0));
            // fingers/claws flex
            float claw = 15f + 25f * Mathf.Max(reach, screamBlend) + Mathf.Sin(Time.time * 7f) * 4f * aggroBlend;
            Rot("Hand.R", E(-claw * 0.5f, 0, 0));
            Rot("Hand.L", E(-claw * 0.3f + 10f * s * move, 0, 0));

            // ---------------- legs (left leg is slightly lame -> limp)
            float thighAmp = Mathf.Lerp(24f, 38f, run) * move;
            float kneeAmp = Mathf.Lerp(35f, 65f, run) * move;
            float crouch = dormant ? 1f : 0.15f * aggroBlend;
            LegPose("L", s, c, thighAmp * 0.85f, kneeAmp, crouch);
            LegPose("R", -s, -c, thighAmp, kneeAmp, crouch);
        }

        void LegPose(string side, float s, float c, float thighAmp, float kneeAmp, float crouch)
        {
            // s > 0 -> this leg swinging forward
            float thigh = -s * thighAmp - crouch * 55f - 6f;
            float knee = Mathf.Max(0f, c) * kneeAmp + crouch * 95f + 8f;
            Rot("Thigh." + side, E(thigh, 0, 0));
            Rot("Shin." + side, E(knee, 0, 0));
            Rot("Foot." + side, E(-knee * 0.35f - thigh * 0.25f, 0, 0));
        }
    }
}
