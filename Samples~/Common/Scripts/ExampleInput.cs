using UnityEngine;
#if ENABLE_INPUT_SYSTEM && JOLT_EXAMPLES_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Jolt.Physics.Examples
{
    /// <summary>
    /// Keyboard and mouse input for the examples that works with either input backend, the Input System package or
    /// the old Input Manager, so the samples run whatever the project's Active Input Handling is.
    /// </summary>
    public static class ExampleInput
    {
#if ENABLE_INPUT_SYSTEM && JOLT_EXAMPLES_INPUT_SYSTEM
        /// <summary>True while the key is held down. Like Input.GetKey.</summary>
        public static bool GetKey(KeyCode key) => KeyControl(key) is { } k && k.isPressed;

        /// <summary>True only in the frame the key was pressed. Like Input.GetKeyDown.</summary>
        public static bool GetKeyDown(KeyCode key) => KeyControl(key) is { } k && k.wasPressedThisFrame;

        /// <summary>True while a mouse button is held. 0 is left, 1 right and 2 middle, as in Input.GetMouseButton.</summary>
        public static bool GetMouseButton(int button)
        {
            Mouse mouse = Mouse.current;
            if (mouse == null)
                return false;

            return button switch
            {
                0 => mouse.leftButton.isPressed,
                1 => mouse.rightButton.isPressed,
                2 => mouse.middleButton.isPressed,
                _ => false,
            };
        }

        /// <summary>Mouse movement this frame, in pixels.</summary>
        public static Vector2 MouseDelta => Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;

        /// <summary>Scroll wheel this frame, in notches. Positive is away from the user.</summary>
        public static float Scroll => Mouse.current != null ? Mouse.current.scroll.ReadValue().y / 120f : 0f;

        private static UnityEngine.InputSystem.Controls.KeyControl KeyControl(KeyCode code)
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
                return null;

            Key key = ToKey(code);
            return key == Key.None ? null : keyboard[key];
        }

        private static Key ToKey(KeyCode code)
        {
            if (code >= KeyCode.A && code <= KeyCode.Z)
                return Key.A + (code - KeyCode.A);

            if (code >= KeyCode.Alpha1 && code <= KeyCode.Alpha9)
                return Key.Digit1 + (code - KeyCode.Alpha1);

            if (code >= KeyCode.F1 && code <= KeyCode.F12)
                return Key.F1 + (code - KeyCode.F1);

            return code switch
            {
                KeyCode.Alpha0 => Key.Digit0,
                KeyCode.Space => Key.Space,
                KeyCode.Return => Key.Enter,
                KeyCode.Escape => Key.Escape,
                KeyCode.Tab => Key.Tab,
                KeyCode.Backspace => Key.Backspace,
                KeyCode.LeftShift => Key.LeftShift,
                KeyCode.RightShift => Key.RightShift,
                KeyCode.LeftControl => Key.LeftCtrl,
                KeyCode.RightControl => Key.RightCtrl,
                KeyCode.LeftAlt => Key.LeftAlt,
                KeyCode.RightAlt => Key.RightAlt,
                KeyCode.UpArrow => Key.UpArrow,
                KeyCode.DownArrow => Key.DownArrow,
                KeyCode.LeftArrow => Key.LeftArrow,
                KeyCode.RightArrow => Key.RightArrow,
                KeyCode.PageUp => Key.PageUp,
                KeyCode.PageDown => Key.PageDown,
                KeyCode.Home => Key.Home,
                KeyCode.End => Key.End,
                KeyCode.KeypadEnter => Key.NumpadEnter,
                KeyCode.Plus or KeyCode.Equals => Key.Equals,
                KeyCode.Minus => Key.Minus,
                KeyCode.Comma => Key.Comma,
                KeyCode.Period => Key.Period,
                _ => Key.None,
            };
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        /// <summary>True while the key is held down. Like Input.GetKey.</summary>
        public static bool GetKey(KeyCode key) => Input.GetKey(key);

        /// <summary>True only in the frame the key was pressed. Like Input.GetKeyDown.</summary>
        public static bool GetKeyDown(KeyCode key) => Input.GetKeyDown(key);

        /// <summary>True while a mouse button is held. 0 is left, 1 right and 2 middle, as in Input.GetMouseButton.</summary>
        public static bool GetMouseButton(int button) => Input.GetMouseButton(button);

        /// <summary>
        /// Mouse movement this frame, roughly in pixels. The default Mouse X and Mouse Y axes have a sensitivity of 0.1,
        /// so the raw axis values are scaled by 10.
        /// </summary>
        public static Vector2 MouseDelta => new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 10f;

        /// <summary>Scroll wheel this frame, in notches. Positive is away from the user.</summary>
        public static float Scroll => Input.mouseScrollDelta.y;
#else
        /// <summary>True while the key is held down. Like Input.GetKey.</summary>
        public static bool GetKey(KeyCode key) => false;

        /// <summary>True only in the frame the key was pressed. Like Input.GetKeyDown.</summary>
        public static bool GetKeyDown(KeyCode key) => false;

        /// <summary>True while a mouse button is held. 0 is left, 1 right and 2 middle, as in Input.GetMouseButton.</summary>
        public static bool GetMouseButton(int button) => false;

        /// <summary>Mouse movement this frame, in pixels.</summary>
        public static Vector2 MouseDelta => Vector2.zero;

        /// <summary>Scroll wheel this frame, in notches. Positive is away from the user.</summary>
        public static float Scroll => 0f;
#endif

        /// <summary>-1, 0 or 1 from a pair of keys such as A and D.</summary>
        public static float Axis(KeyCode negative, KeyCode positive)
            => (GetKey(positive) ? 1f : 0f) - (GetKey(negative) ? 1f : 0f);
    }
}
