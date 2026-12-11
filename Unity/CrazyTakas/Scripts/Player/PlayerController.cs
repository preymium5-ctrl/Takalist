using System;
using UnityEngine;

namespace CrazyTakas
{
    /// <summary>Global noise events (footsteps, generators, doors). Crazy Takas listens to these.</summary>
    public static class Noise
    {
        public static event Action<Vector3, float> OnNoise;
        public static void Emit(Vector3 pos, float radius) => OnNoise?.Invoke(pos, radius);
    }

    /// <summary>
    /// First-person controller: walk / sprint (stamina) / crouch, mouse look, head bob,
    /// footsteps on wood or snow, noise emission, hiding, and scripted look-at for cutscenes.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        [Header("Movement")]
        public float walkSpeed = 2.6f;
        public float sprintSpeed = 5.0f;
        public float crouchSpeed = 1.3f;
        public float gravity = 18f;
        public float standHeight = 1.75f, crouchHeight = 1.05f;
        public float eyeOffset = 0.12f;

        [Header("Stamina")]
        public float maxStamina = 6f;
        public float staminaRegen = 0.9f;

        [Header("Feel")]
        public float bobAmount = 0.045f;
        public bool outdoors;
        public Transform cameraPivot;   // head (pitch)
        public Camera cam;

        public float Stamina01 => stamina / maxStamina;
        public bool IsHidden { get; private set; }
        public bool ControlEnabled { get; private set; } = true;
        public bool IsCrouching { get; private set; }
        public bool IsSprinting { get; private set; }
        public float Speed01 => controller.velocity.magnitude / sprintSpeed;

        CharacterController controller;
        float yaw, pitch, vy, stamina, bobT, stepDist, shake, shakeT, exhausted;
        float curHeight;
        Vector3 hiddenReturn;
        Transform lookTarget;
        AudioSource breathSrc;
        int stepVariant;

        void Awake()
        {
            controller = GetComponent<CharacterController>();
            if (cam == null) cam = GetComponentInChildren<Camera>();
            if (cameraPivot == null && cam != null) cameraPivot = cam.transform.parent != transform ? cam.transform.parent : cam.transform;
            stamina = maxStamina;
            curHeight = standHeight;
            yaw = transform.eulerAngles.y;
            breathSrc = AudioFX.Loop(gameObject, SoundSynth.Breath(), 0f, 1f, 3f, 0f);
            breathSrc.pitch = 1.6f; // the player's own panting (faster, lighter)
        }

        public void SetControl(bool on) { ControlEnabled = on; }
        public void LookAt(Transform t) { lookTarget = t; }
        public void SetYawPitch(float y, float p) { yaw = y; pitch = p; }
        public void Shake(float amount, float seconds) { shake = Mathf.Max(shake, amount); shakeT = Mathf.Max(shakeT, seconds); }

        void Update()
        {
            bool block = HUD.I != null && HUD.I.BlockGameplay;
            float dt = Time.deltaTime;

            if (lookTarget != null)
            {
                Vector3 dir = lookTarget.position - cameraPivot.position;
                var q = Quaternion.LookRotation(dir);
                float ty = q.eulerAngles.y, tp = q.eulerAngles.x;
                if (tp > 180) tp -= 360;
                yaw = Mathf.LerpAngle(yaw, ty, dt * 10f);
                pitch = Mathf.Lerp(pitch, tp, dt * 10f);
            }
            else if (ControlEnabled && !block)
            {
                Vector2 look = InputWrap.Look();
                yaw += look.x;
                pitch = Mathf.Clamp(pitch - look.y, -82f, 82f);
            }

            transform.rotation = Quaternion.Euler(0, yaw, 0);

            if (IsHidden)
            {
                cameraPivot.localRotation = Quaternion.Euler(pitch, 0, 0);
                breathSrc.volume = Mathf.Lerp(breathSrc.volume, 0.12f, dt);
                return;
            }

            Vector2 mv = (ControlEnabled && !block) ? InputWrap.Move() : Vector2.zero;
            IsCrouching = ControlEnabled && !block && InputWrap.Crouch();
            bool wantSprint = ControlEnabled && !block && InputWrap.Sprint() && mv.y > 0.1f && !IsCrouching && exhausted <= 0f;
            IsSprinting = wantSprint && stamina > 0f;

            if (IsSprinting)
            {
                stamina -= dt;
                if (stamina <= 0f) { stamina = 0f; exhausted = 2.5f; }
            }
            else
            {
                exhausted -= dt;
                stamina = Mathf.Min(maxStamina, stamina + staminaRegen * dt * (mv.sqrMagnitude < 0.01f ? 1.6f : 1f));
            }

            float speed = IsCrouching ? crouchSpeed : IsSprinting ? sprintSpeed : walkSpeed;
            Vector3 move = (transform.right * mv.x + transform.forward * mv.y) * speed;
            if (controller.isGrounded) vy = -2f; else vy -= gravity * dt;
            move.y = vy;
            controller.Move(move * dt);

            // crouch height
            float targetH = IsCrouching ? crouchHeight : standHeight;
            if (!IsCrouching && Physics.SphereCast(transform.position + Vector3.up * crouchHeight * 0.5f, controller.radius * 0.9f,
                    Vector3.up, out _, standHeight - crouchHeight * 0.5f, ~0, QueryTriggerInteraction.Ignore))
                targetH = crouchHeight; // can't stand up under something
            curHeight = Mathf.Lerp(curHeight, targetH, dt * 8f);
            controller.height = curHeight;
            controller.center = new Vector3(0, curHeight / 2f, 0);

            // head bob + footsteps
            float hv = new Vector2(controller.velocity.x, controller.velocity.z).magnitude;
            Vector3 camLocal = new Vector3(0, curHeight - eyeOffset, 0);
            if (hv > 0.2f && controller.isGrounded)
            {
                bobT += dt * hv * 2.1f;
                camLocal.y += Mathf.Sin(bobT * 2f) * bobAmount * (IsSprinting ? 1.6f : 1f);
                camLocal.x += Mathf.Cos(bobT) * bobAmount * 0.6f;
                stepDist += hv * dt;
                float stride = IsSprinting ? 1.9f : IsCrouching ? 0.9f : 1.45f;
                if (stepDist > stride)
                {
                    stepDist = 0f;
                    Footstep();
                }
            }
            if (shakeT > 0f)
            {
                shakeT -= dt;
                camLocal += UnityEngine.Random.insideUnitSphere * shake * Mathf.Clamp01(shakeT);
            }
            cameraPivot.localPosition = Vector3.Lerp(cameraPivot.localPosition, camLocal, dt * 14f);
            cameraPivot.localRotation = Quaternion.Euler(pitch, 0, Mathf.Sin(bobT) * (IsSprinting ? 0.8f : 0.3f));

            // panting when tired
            float tired = 1f - Stamina01;
            breathSrc.volume = Mathf.Lerp(breathSrc.volume, tired > 0.5f ? (tired - 0.5f) * 0.5f : 0f, dt * 2f);
        }

        void Footstep()
        {
            stepVariant = (stepVariant + 1) % 4;
            var clip = outdoors ? SoundSynth.SnowStep(stepVariant) : SoundSynth.Step(stepVariant);
            float vol = IsCrouching ? 0.12f : IsSprinting ? 0.55f : 0.3f;
            AudioFX.Play3D(clip, transform.position, vol, 1f, 15f, UnityEngine.Random.Range(0.9f, 1.1f));
            float radius = IsCrouching ? 1.5f : IsSprinting ? 13f : 5f;
            Noise.Emit(transform.position, radius);
        }

        // ------------------------------------------------------------------ hiding
        public void Hide(Transform viewPoint)
        {
            hiddenReturn = transform.position;
            IsHidden = true;
            controller.enabled = false;
            transform.position = viewPoint.position - Vector3.up * (standHeight - eyeOffset);
            yaw = viewPoint.eulerAngles.y;
            pitch = 0;
            cameraPivot.localPosition = new Vector3(0, standHeight - eyeOffset, 0);
        }

        public void Unhide(Vector3 exitPos)
        {
            transform.position = exitPos;
            controller.enabled = true;
            IsHidden = false;
        }

        public void Teleport(Vector3 pos, float newYaw)
        {
            controller.enabled = false;
            transform.position = pos;
            yaw = newYaw;
            pitch = 0;
            controller.enabled = true;
        }
    }
}
