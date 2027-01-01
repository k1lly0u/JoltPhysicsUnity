using UnityEngine;

namespace Jolt.Physics.Examples.Basics
{
    /// <summary>How a <see cref="KinematicMover"/> moves its body.</summary>
    public enum KinematicMotion
    {
        /// <summary>Moves back and forth along <see cref="KinematicMover.axis"/> on a sine.</summary>
        Oscillate,
        /// <summary>Turns around <see cref="KinematicMover.axis"/> at <see cref="KinematicMover.speed"/> degrees per second.</summary>
        Rotate,
        /// <summary>Moves by <see cref="KinematicMover.axis"/> * <see cref="KinematicMover.amplitude"/> over <see cref="KinematicMover.period"/> seconds, once.</summary>
        Travel,
    }

    /// <summary>
    /// Drives a kinematic body with <c>MovePosition</c> and <c>MoveRotation</c>, like a script driving a kinematic
    /// Rigidbody. The body travels to the target during the next physics step, pushes dynamic bodies on its way and
    /// carries the ones resting on it by friction. It starts after <see cref="startStep"/> steps. A body that is not
    /// kinematic yet is left alone, so this can follow a <see cref="BodyAction"/> that makes it kinematic.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Basics/Kinematic Mover")]
    public class KinematicMover : StepBehaviour
    {
        /// <summary>The kinematic body to move. When empty, the RigidPhysicsBody on this GameObject is used.</summary>
        public RigidPhysicsBody body;

        /// <summary>How the body moves.</summary>
        public KinematicMotion motion;

        /// <summary>
        /// World space direction of travel for Oscillate and Travel, or the rotation axis for Rotate.
        /// </summary>
        [Tooltip("World space direction of travel for Oscillate and Travel, or the rotation axis for Rotate.")]
        public Vector3 axis = Vector3.right;

        /// <summary>Half the travel for Oscillate, or the whole distance for Travel, in metres.</summary>
        [Tooltip("Half the travel for Oscillate, the distance for Travel.")]
        public float amplitude = 2f;

        /// <summary>Seconds for one back and forth for Oscillate, or seconds to get there for Travel.</summary>
        [Tooltip("Seconds per back-and-forth for Oscillate, seconds to get there for Travel.")]
        public float period = 4f;

        /// <summary>Degrees per second for Rotate.</summary>
        [Tooltip("Degrees per second for Rotate.")]
        public float speed = 90f;

        /// <summary>Physics steps to wait before moving.</summary>
        [Min(0)] public int startStep;

        private bool _started;
        private Vector3 _startPosition;
        private Quaternion _startRotation;
        private int _firstStep;

        private void Awake()
        {
            if (!body)
                body = GetComponent<RigidPhysicsBody>();
        }

        protected override void OnStep(int completedSteps)
        {
            if (completedSteps < startStep || !body.isKinematic)
                return;

            if (!_started)
            {
                _started = true;
                _startPosition = body.position;
                _startRotation = body.rotation;
                _firstStep = completedSteps;
            }

            // Time at the end of the coming step, from the step count so every run is the same.
            float t = (completedSteps + 1 - _firstStep) * Time.fixedDeltaTime;
            Vector3 dir = axis.normalized;

            switch (motion)
            {
                case KinematicMotion.Oscillate:
                    body.MovePosition(_startPosition + dir * (amplitude * Mathf.Sin(2f * Mathf.PI * t / period)));
                    break;
                case KinematicMotion.Rotate:
                    body.MoveRotation(Quaternion.AngleAxis(speed * t, dir) * _startRotation);
                    break;
                case KinematicMotion.Travel:
                    body.MovePosition(_startPosition + dir * (amplitude * Mathf.SmoothStep(0f, 1f, t / period)));
                    break;
            }
        }
    }
}
