using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace CrazyTakas
{
    /// <summary>
    /// Keyboard/mouse input that works whether the project uses the new Input System
    /// package, the legacy Input Manager, or both (Unity 6 templates differ).
    /// </summary>
    public static class InputWrap
    {
        public static float LookSensitivity = 1f;

#if ENABLE_INPUT_SYSTEM
        static Keyboard K => Keyboard.current;
        static Mouse M => Mouse.current;

        public static Vector2 Move()
        {
            if (K == null) return Vector2.zero;
            float x = (K.dKey.isPressed ? 1 : 0) - (K.aKey.isPressed ? 1 : 0);
            float y = (K.wKey.isPressed ? 1 : 0) - (K.sKey.isPressed ? 1 : 0);
            x += (K.rightArrowKey.isPressed ? 1 : 0) - (K.leftArrowKey.isPressed ? 1 : 0);
            y += (K.upArrowKey.isPressed ? 1 : 0) - (K.downArrowKey.isPressed ? 1 : 0);
            return Vector2.ClampMagnitude(new Vector2(x, y), 1f);
        }

        public static Vector2 Look()
        {
            if (M == null) return Vector2.zero;
            return M.delta.ReadValue() * 0.08f * LookSensitivity;
        }

        public static bool Sprint() => K != null && K.leftShiftKey.isPressed;
        public static bool Crouch() => K != null && (K.leftCtrlKey.isPressed || K.cKey.isPressed);
        public static bool InteractHeld() => (K != null && K.eKey.isPressed) || (M != null && M.leftButton.isPressed);
        public static bool InteractDown() => (K != null && K.eKey.wasPressedThisFrame) || (M != null && M.leftButton.wasPressedThisFrame);
        public static bool FlashlightDown() => (K != null && K.fKey.wasPressedThisFrame) || (M != null && M.rightButton.wasPressedThisFrame);
        public static bool PauseDown() => K != null && (K.escapeKey.wasPressedThisFrame || K.pKey.wasPressedThisFrame);
        public static bool RetryDown() => K != null && K.rKey.wasPressedThisFrame;
        public static bool SkipDown() => K != null && (K.spaceKey.wasPressedThisFrame || K.enterKey.wasPressedThisFrame);
        public static bool AnyKeyDown() => (K != null && K.anyKey.wasPressedThisFrame) || (M != null && M.leftButton.wasPressedThisFrame);
#else
        public static Vector2 Move() =>
            Vector2.ClampMagnitude(new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")), 1f);

        public static Vector2 Look() =>
            new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 2.2f * LookSensitivity;

        public static bool Sprint() => Input.GetKey(KeyCode.LeftShift);
        public static bool Crouch() => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C);
        public static bool InteractHeld() => Input.GetKey(KeyCode.E) || Input.GetMouseButton(0);
        public static bool InteractDown() => Input.GetKeyDown(KeyCode.E) || Input.GetMouseButtonDown(0);
        public static bool FlashlightDown() => Input.GetKeyDown(KeyCode.F) || Input.GetMouseButtonDown(1);
        public static bool PauseDown() => Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P);
        public static bool RetryDown() => Input.GetKeyDown(KeyCode.R);
        public static bool SkipDown() => Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return);
        public static bool AnyKeyDown() => Input.anyKeyDown;
#endif
    }
}
