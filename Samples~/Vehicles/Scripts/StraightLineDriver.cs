using UnityEngine;

namespace Jolt.Physics.Examples.Vehicles
{
    /// <summary>
    /// Drives a <see cref="WheeledVehiclePhysicsConstraint"/> straight ahead with the steering held at zero, keeping
    /// <see cref="targetSpeed"/>. Any sideways drift then comes from the wheel alignment, not from the driver.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Vehicles/Straight Line Driver")]
    public class StraightLineDriver : MonoBehaviour
    {
        /// <summary>The vehicle to drive.</summary>
        public WheeledVehiclePhysicsConstraint constraint;

        /// <summary>Speed in m/s the driver holds.</summary>
        [Min(0f), Tooltip("Speed in m/s the driver holds.")]
        public float targetSpeed = 10f;

        private void OnEnable() => PhysicsWorld.OnPrePhysicsTick += Tick;

        private void OnDisable() => PhysicsWorld.OnPrePhysicsTick -= Tick;

        private void Tick(float deltaTime)
        {
            if (!constraint || !constraint.HasConstraint)
                return;

            float speed = constraint.ForwardSpeed;
            float forward = Mathf.Clamp01((targetSpeed - speed) * 0.5f + 0.2f);
            float brake = speed > targetSpeed + 1f ? 0.3f : 0f;
            constraint.SetDriverInput(brake > 0f ? 0f : forward, 0f, brake, 0f);
        }
    }
}
