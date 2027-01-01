using UnityEngine;

namespace Jolt.Physics.Examples.Vehicles
{
    /// <summary>
    /// Drives a <see cref="WheeledVehiclePhysicsConstraint"/> from the keyboard or the autopilot route. It covers cars,
    /// trucks, and motorcycles through <see cref="MotorcycleInputController"/>.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Vehicles/Wheeled Vehicle Input Controller")]
    public class WheeledVehicleInputController : InputController
    {
        /// <summary>The vehicle to drive.</summary>
        public WheeledVehiclePhysicsConstraint constraint;

        protected override RigidPhysicsBody Chassis => constraint ? constraint.Chassis : null;

        protected override void ApplyInput(DriverInput input, float deltaTime)
        {
            if (!constraint || !constraint.HasConstraint)
                return;

            constraint.SetDriverInput(input.Forward, input.Steer, input.Brake, input.HandBrake);
        }
    }
}
