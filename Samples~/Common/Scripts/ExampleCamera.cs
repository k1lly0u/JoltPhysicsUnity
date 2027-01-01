using UnityEngine;

namespace Jolt.Physics.Examples
{
    /// <summary>
    /// Orbit and fly camera for the examples. Right mouse drag orbits, middle mouse drag pans and the wheel zooms.
    /// WASD moves the focus point along the ground, Q and E move it down and up, and Shift moves faster. With a
    /// <see cref="follow"/> target the focus point tracks it.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Example Camera")]
    [RequireComponent(typeof(Camera))]
    public class ExampleCamera : MonoBehaviour
    {
        /// <summary>The world point the camera orbits around.</summary>
        [Tooltip("Point the camera orbits around.")]
        public Vector3 focus = new(0f, 1f, 0f);

        /// <summary>
        /// Optional target the focus point follows, such as a car or a character. Panning or moving the camera by hand
        /// clears it.
        /// </summary>
        [Tooltip("Optional target the focus point follows, such as a car or a character.")]
        public Transform follow;

        /// <summary>Distance from the focus point to the camera, in metres.</summary>
        [Min(0.5f)] public float distance = 14f;

        /// <summary>Pitch in degrees. Positive looks down.</summary>
        [Range(-89f, 89f), Tooltip("Pitch in degrees, positive looks down.")]
        public float pitch = 25f;

        /// <summary>Yaw in degrees around the world up axis.</summary>
        [Tooltip("Yaw in degrees around the world up axis.")]
        public float yaw;

        /// <summary>Degrees of orbit per pixel of right mouse drag.</summary>
        [Min(0f)] public float orbitSpeed = 0.25f;

        /// <summary>Speed of the WASD, Q and E keys in metres per second. Shift triples it.</summary>
        [Min(0f)] public float moveSpeed = 8f;

        /// <summary>How quickly the focus point catches up with the follow target. Higher is tighter.</summary>
        [Min(1f)] public float followSmoothing = 8f;

        private void Start()
        {
            if (follow)
                focus = follow.position;

            Apply();
        }

        private void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;

            if (ExampleInput.GetMouseButton(1))
            {
                Vector2 d = ExampleInput.MouseDelta;
                yaw += d.x * orbitSpeed;
                pitch = Mathf.Clamp(pitch - d.y * orbitSpeed, -89f, 89f);
            }

            if (ExampleInput.GetMouseButton(2))
            {
                Vector2 d = ExampleInput.MouseDelta * (distance * 0.002f);
                focus -= transform.right * d.x + transform.up * d.y;
                follow = null;
            }

            float scroll = ExampleInput.Scroll;
            if (scroll != 0f)
                distance = Mathf.Clamp(distance * Mathf.Pow(0.88f, scroll), 0.5f, 500f);

            Vector3 flatForward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Vector3 flatRight = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            Vector3 move = flatForward * ExampleInput.Axis(KeyCode.S, KeyCode.W)
                           + flatRight * ExampleInput.Axis(KeyCode.A, KeyCode.D)
                           + Vector3.up * ExampleInput.Axis(KeyCode.Q, KeyCode.E);

            if (move != Vector3.zero && AllowKeyboardMove)
            {
                float speed = moveSpeed * (ExampleInput.GetKey(KeyCode.LeftShift) ? 3f : 1f);
                focus += move * (speed * dt);
                follow = null;
            }

            if (follow)
                focus = Vector3.Lerp(focus, follow.position, 1f - Mathf.Exp(-followSmoothing * dt));

            Apply();
        }

        /// <summary>
        /// False while a script in the scene uses WASD itself, so the keys do not also move the camera. A character or
        /// vehicle controller sets this.
        /// </summary>
        public static bool AllowKeyboardMove { get; set; } = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => AllowKeyboardMove = true;

        /// <summary>Points the camera from <paramref name="position"/> at <paramref name="target"/>.</summary>
        public void LookFrom(Vector3 position, Vector3 target)
        {
            Vector3 offset = position - target;
            distance = Mathf.Max(0.5f, offset.magnitude);
            focus = target;
            Vector3 dir = -offset.normalized;
            pitch = -Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg;
            yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            Apply();
        }

        /// <summary>Places the camera from focus, distance, pitch and yaw.</summary>
        public void Apply()
        {
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            transform.SetPositionAndRotation(focus - rotation * Vector3.forward * distance, rotation);
        }
    }
}
