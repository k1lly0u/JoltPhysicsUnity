using UnityEngine;

namespace Jolt.Physics.Examples.SoftBodies
{
    /// <summary>
    /// Moves and turns this Transform back and forth around its start pose every fixed step. Use it on a kinematic body
    /// that follows its Transform, a pin anchor or a bone. It is deterministic because the fixed step count drives it.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Soft Bodies/Oscillator")]
    public class Oscillator : MonoBehaviour
    {
        /// <summary>Offset at the peak of the swing, local to the parent.</summary>
        [Tooltip("Offset at the peak of the swing, local to the parent.")]
        public Vector3 positionAmplitude;

        /// <summary>Axis of the swing rotation, local to the start rotation.</summary>
        [Tooltip("Axis of the swing rotation, local to the start rotation.")]
        public Vector3 rotationAxis = Vector3.up;

        /// <summary>Swing angle at the peak, in degrees.</summary>
        [Tooltip("Swing angle at the peak in degrees.")]
        public float rotationAmplitude;

        /// <summary>
        /// Constant spin around <see cref="rotationAxis"/> in degrees per second, on top of the swing.
        /// </summary>
        [Tooltip("Constant spin around the rotation axis in degrees per second.")]
        public float spinSpeed;

        /// <summary>Seconds for one full swing back and forth.</summary>
        [Min(0.01f)] public float period = 2f;

        /// <summary>Seconds to wait before moving.</summary>
        [Tooltip("Seconds to wait before moving.")]
        public float delay;

        private Vector3 _startPosition;
        private Quaternion _startRotation;
        private float _time;

        private void Start()
        {
            _startPosition = transform.localPosition;
            _startRotation = transform.localRotation;
        }

        private void FixedUpdate()
        {
            _time += Time.fixedDeltaTime;
            float t = Mathf.Max(0f, _time - delay);
            float s = Mathf.Sin(t * 2f * Mathf.PI / period);
            transform.localPosition = _startPosition + positionAmplitude * s;
            transform.localRotation = _startRotation * Quaternion.AngleAxis(rotationAmplitude * s + spinSpeed * t, rotationAxis);
        }
    }
}
