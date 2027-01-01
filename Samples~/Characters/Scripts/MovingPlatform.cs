using UnityEngine;

namespace Jolt.Physics.Examples.Characters
{
    /// <summary>
    /// Moves a kinematic body with <c>MovePosition</c> and <c>MoveRotation</c> every fixed step, like a Rigidbody
    /// platform. It goes back and forth along <see cref="travel"/> as a sine over <see cref="period"/> seconds, spins
    /// around <see cref="spinAxis"/>, or both. Characters standing on it are carried along by its velocity.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Characters/Moving Platform")]
    [RequireComponent(typeof(RigidPhysicsBody))]
    public class MovingPlatform : MonoBehaviour
    {
        /// <summary>
        /// Offset in metres from the start position to the far end of the motion. Zero means no translation.
        /// </summary>
        [Tooltip("Offset in metres from the start position at the far end of the motion. Zero means no translation.")]
        public Vector3 travel;

        /// <summary>Seconds for one full back and forth.</summary>
        [Min(0.1f)] public float period = 6f;

        /// <summary>Spin speed in degrees per second around <see cref="spinAxis"/>.</summary>
        [Tooltip("Spin speed in degrees per second around the world space Spin Axis.")]
        public float spinSpeed;

        /// <summary>World space axis to spin around.</summary>
        public Vector3 spinAxis = Vector3.up;

        private RigidPhysicsBody _body;
        private Vector3 _start;
        private Quaternion _startRotation;
        private float _time;

        private void Start()
        {
            _body = GetComponent<RigidPhysicsBody>();
            _start = transform.position;
            _startRotation = transform.rotation;
        }

        private void FixedUpdate()
        {
            _time += Time.fixedDeltaTime;

            if (travel != Vector3.zero)
                _body.MovePosition(_start + travel * Mathf.Sin(_time * 2f * Mathf.PI / period));

            if (spinSpeed != 0f)
                _body.MoveRotation(Quaternion.AngleAxis(spinSpeed * _time, spinAxis.normalized) * _startRotation);
        }
    }
}
