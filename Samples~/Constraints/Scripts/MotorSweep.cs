using UnityEngine;

namespace Jolt.Physics.Examples.Constraints
{
    /// <summary>
    /// Moves a hinge's or slider's motor target back and forth as center + amplitude * sin(2 pi t / period) and sets
    /// the matching target velocity every physics step, for PositionAndVelocity motors. The values are degrees for a
    /// hinge and metres for a slider.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Constraints/Motor Sweep")]
    public class MotorSweep : MonoBehaviour
    {
        /// <summary>The hinge or slider whose motor target is moved. Other joint types are ignored.</summary>
        public PhysicsConstraint joint;

        /// <summary>Middle of the sweep, in degrees for a hinge or metres for a slider.</summary>
        public float center;

        /// <summary>
        /// Distance from the middle to either end of the sweep, in degrees for a hinge or metres for a slider.
        /// </summary>
        public float amplitude = 45f;

        /// <summary>Seconds for one full back and forth.</summary>
        [Min(0.01f)] public float period = 4f;

        /// <summary>Target of the last completed physics step, which the readout should be near now.</summary>
        public float CommandedTarget { get; private set; }

        private int _steps;
        private float _pending;

        private void FixedUpdate()
        {
            if (!joint || !joint.HasConstraint)
                return;

            // Jolt steps after every FixedUpdate, so the target set last time belonged to the step that just ran.
            CommandedTarget = _steps == 0 ? center : _pending;

            // The target for the end of the coming step.
            float t = ++_steps * Time.fixedDeltaTime;
            float w = 2f * Mathf.PI / period;
            float target = center + amplitude * Mathf.Sin(w * t);
            float velocity = amplitude * w * Mathf.Cos(w * t);
            _pending = target;

            switch (joint)
            {
                case HingePhysicsConstraint hinge:
                    hinge.TargetAngle = target;
                    hinge.TargetAngularVelocity = velocity;
                    break;
                case SliderPhysicsConstraint slider:
                    slider.TargetPosition = target;
                    slider.TargetVelocity = velocity;
                    break;
            }
        }
    }
}
