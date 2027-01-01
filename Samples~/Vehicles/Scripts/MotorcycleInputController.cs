using UnityEngine;

namespace Jolt.Physics.Examples.Vehicles
{
    /// <summary>
    /// Drives a <see cref="MotorcycleVehiclePhysicsConstraint"/>. Like the car controller, but the steering moves
    /// gradually and the brakes are eased off while the bike leans, so it does not slide out, as in Jolt's
    /// MotorcycleTest. The bike's lean controller keeps it upright and leans it into turns.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Vehicles/Motorcycle Input Controller")]
    public class MotorcycleInputController : WheeledVehicleInputController
    {
        protected override void ApplyInput(DriverInput input, float deltaTime)
        {
            RigidPhysicsBody chassis = Chassis;
            if (input.Brake > 0f && chassis && chassis.IsValid)
            {
                Quaternion rotation = chassis.rotation;
                float sinLean = Mathf.Abs(Vector3.Dot(Vector3.Cross(Vector3.up, rotation * Vector3.up), rotation * Vector3.forward));
                input.Brake *= (1f - sinLean) * (1f - sinLean);
            }

            base.ApplyInput(input, deltaTime);
        }
    }
}
