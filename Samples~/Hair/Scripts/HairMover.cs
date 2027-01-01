using UnityEngine;

namespace Jolt.Physics.Examples.Hair
{
    /// <summary>
    /// Moves and turns this Transform back and forth around its start pose every fixed step. It drives a kinematic body
    /// that follows its Transform and carries the hair, or an obstacle sweeping through the hair.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Hair/Hair Mover")]
    public class HairMover : MonoBehaviour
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

        /// <summary>Seconds for one full swing back and forth.</summary>
        [Min(0.01f)] public float period = 3f;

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
            float s = Mathf.Sin(Mathf.Max(0f, _time - delay) * 2f * Mathf.PI / period);
            transform.localPosition = _startPosition + positionAmplitude * s;
            transform.localRotation = _startRotation * Quaternion.AngleAxis(rotationAmplitude * s, rotationAxis);
        }
    }
}
