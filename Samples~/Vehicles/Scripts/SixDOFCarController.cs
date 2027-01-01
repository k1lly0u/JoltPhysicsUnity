using UnityEngine;

namespace Jolt.Physics.Examples.Vehicles
{
    /// <summary>
    /// Drives a car made of plain bodies and <see cref="SixDOFPhysicsConstraint"/>s instead of a vehicle constraint,
    /// like Jolt's VehicleSixDOFTest. Each wheel is a body on a six-DOF joint. Translation Y is the suspension with a
    /// position motor as the spring, rotation X is the axle, and the front wheels steer with position motors on
    /// rotation Y and Z. A velocity motor on rotation X drives the front wheels, and braking holds all wheels still.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Vehicles/Six DOF Car Controller")]
    public class SixDOFCarController : InputController
    {
        /// <summary>The car body the wheels are jointed to.</summary>
        public RigidPhysicsBody chassis;

        /// <summary>Joints of the steered and driven wheels.</summary>
        [Tooltip("Steered and driven wheels.")]
        public SixDOFPhysicsConstraint[] frontWheels = new SixDOFPhysicsConstraint[0];

        /// <summary>Joints of the free rolling wheels, which only brake.</summary>
        [Tooltip("Free-rolling wheels that only brake.")]
        public SixDOFPhysicsConstraint[] rearWheels = new SixDOFPhysicsConstraint[0];

        /// <summary>Wheel spin in degrees per second at full throttle.</summary>
        [Min(0f), Tooltip("Wheel spin in degrees per second at full throttle.")]
        public float maxWheelSpeed = 1800f;

        /// <summary>Steering angle in degrees at full steering.</summary>
        [Range(0f, 60f), Tooltip("Steering angle in degrees at full steering.")]
        public float maxSteerAngle = 30f;

        protected override RigidPhysicsBody Chassis => chassis;

        protected override void ApplyInput(DriverInput input, float deltaTime)
        {
            float speed = ForwardSpeed;
            float wheelSpeed = input.Forward * maxWheelSpeed;
            bool brake = input.Brake > 0f || input.HandBrake > 0f
                         || (wheelSpeed != 0f && Mathf.Abs(speed) > 0.1f && Mathf.Sign(wheelSpeed) != Mathf.Sign(speed));

            if (input.Steer != 0f || input.Forward != 0f)
                Jolt.PhysicsSystem.BodyInterface.ActivateBody(chassis.BodyID);

            Quaternion steering = Quaternion.Euler(0f, input.Steer * maxSteerAngle, 0f);
            foreach (SixDOFPhysicsConstraint wheel in frontWheels)
            {
                if (!wheel || !wheel.HasConstraint)
                    continue;

                wheel.TargetRotation = steering;
                if (brake)
                    Drive(wheel, 0f);
                else if (wheelSpeed != 0f)
                    Drive(wheel, wheelSpeed);
                else
                    wheel.SetMotorState(SixDOFAxis.RotationX, MotorState.Off);
            }

            foreach (SixDOFPhysicsConstraint wheel in rearWheels)
            {
                if (!wheel || !wheel.HasConstraint)
                    continue;

                if (brake)
                    Drive(wheel, 0f);
                else
                    wheel.SetMotorState(SixDOFAxis.RotationX, MotorState.Off);
            }
        }

        private static void Drive(SixDOFPhysicsConstraint wheel, float degreesPerSecond)
        {
            wheel.TargetAngularVelocity = new Vector3(degreesPerSecond, 0f, 0f);
            if (wheel.GetMotorState(SixDOFAxis.RotationX) != MotorState.Velocity)
                wheel.SetMotorState(SixDOFAxis.RotationX, MotorState.Velocity);
        }
    }
}
