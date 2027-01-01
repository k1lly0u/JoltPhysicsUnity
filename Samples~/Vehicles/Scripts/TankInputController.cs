using UnityEngine;

namespace Jolt.Physics.Examples.Vehicles
{
    /// <summary>
    /// Drives a <see cref="TrackedVehiclePhysicsConstraint"/> by skid steering, as in Jolt's TankTest. Turning slows
    /// the inner track, and turning while standing still spins the tracks in opposite directions for a pivot turn.
    /// The turret and barrel are hinges with position motors that follow the camera, or sweep on autopilot.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Vehicles/Tank Input Controller")]
    public class TankInputController : InputController
    {
        /// <summary>The tracked vehicle to drive.</summary>
        public TrackedVehiclePhysicsConstraint constraint;

        /// <summary>Optional hinge between the hull and the turret, with its axis up.</summary>
        [Header("Turret")]
        [Tooltip("Optional hinge between the hull and the turret, with its axis up.")]
        public HingePhysicsConstraint turret;

        /// <summary>Optional hinge between the turret and the barrel. A positive angle raises the barrel.</summary>
        [Tooltip("Optional hinge between the turret and the barrel. A positive angle raises the barrel.")]
        public HingePhysicsConstraint barrel;

        /// <summary>Speed of the inner track at full steering, as a fraction of the outer track.</summary>
        [Tooltip("Ratio of the inner track's speed at full steering.")]
        [Range(0f, 1f)] public float innerTrackRatio = 0.6f;

        /// <summary>Below this speed in m/s, steering without throttle turns on the spot.</summary>
        [Min(0f), Tooltip("Below this speed in m/s, steering without throttle turns on the spot.")]
        public float pivotTurnSpeed = 1f;

        private float _time;

        protected override RigidPhysicsBody Chassis => constraint ? constraint.Chassis : null;

        protected override void ApplyInput(DriverInput input, float deltaTime)
        {
            if (!constraint || !constraint.HasConstraint)
                return;

            float speed = ForwardSpeed;
            float left = 1f, right = 1f;

            // The autopilot stops for a pivot turn when the next waypoint is far off to the side.
            bool sharpTurn = AutopilotActive && Mathf.Abs(input.Steer) >= 1f;
            if (sharpTurn)
            {
                input.Forward = 0f;
                if (Mathf.Abs(speed) > pivotTurnSpeed)
                    input.Brake = 1f;
            }

            if (input.Steer != 0f)
            {
                bool pivot = input.Forward == 0f && input.Brake == 0f && Mathf.Abs(speed) < pivotTurnSpeed;
                float inner = pivot ? -1f : Mathf.Lerp(1f, innerTrackRatio, Mathf.Abs(input.Steer));

                if (pivot)
                    input.Forward = 1f;

                if (input.Steer > 0f)
                    right = inner;
                else
                    left = inner;
            }

            constraint.SetDriverInput(input.Forward, left, right, Mathf.Max(input.Brake, input.HandBrake));

            AimTurret(deltaTime);
        }

        private void AimTurret(float deltaTime)
        {
            _time += deltaTime;
            float heading, pitch;

            if (AutopilotActive)
            {
                heading = 60f * Mathf.Sin(_time * 0.8f);
                pitch = 15f + 15f * Mathf.Sin(_time * 1.3f);
            }
            else
            {
                // Follow the camera. The turret turns to the camera's heading and the barrel to its pitch.
                Transform view = Camera.main ? Camera.main.transform : null;
                RigidPhysicsBody chassis = Chassis;

                if (!view || !chassis)
                    return;

                Vector3 hullForward = chassis.rotation * Vector3.forward;
                heading = Vector3.SignedAngle(Vector3.ProjectOnPlane(hullForward, Vector3.up), Vector3.ProjectOnPlane(view.forward, Vector3.up), Vector3.up);
                pitch = 10f - view.eulerAngles.x;
            }

            if (turret && turret.HasConstraint)
                turret.TargetAngle = Mathf.Clamp(heading, -179f, 179f);

            if (barrel && barrel.HasConstraint)
                barrel.TargetAngle = Mathf.Clamp(Mathf.DeltaAngle(0f, pitch), barrel.MinLimit, barrel.MaxLimit);
        }
    }
}
