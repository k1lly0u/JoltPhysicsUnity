using System;
using UnityEngine;

namespace Jolt.Physics.Examples.Vehicles
{
    /// <summary>
    /// Base driver for the vehicle examples. Every physics step it reads the keyboard or, with the autopilot on,
    /// follows <see cref="route"/>, and hands the result to the vehicle through <see cref="ApplyInput"/>. W/S or the
    /// arrows drive, A/D steer and Space pulls the hand brake.
    /// <para>The autopilot drives until a drive key is pressed, and T turns it back on. It is always on in automated
    /// test runs, so the scene checks have something to measure.</para>
    /// </summary>
    public abstract class InputController : MonoBehaviour
    {
        /// <summary>Driver input for one physics step.</summary>
        protected struct DriverInput
        {
            /// <summary>From -1 for reverse to 1 for forward.</summary>
            public float Forward;

            /// <summary>From -1 to turn left to 1 to turn right, as seen from above in Unity.</summary>
            public float Steer;

            /// <summary>0 to 1.</summary>
            public float Brake;

            /// <summary>0 to 1.</summary>
            public float HandBrake;
        }

        /// <summary>Drive the route by itself. Any drive key switches to manual control and T switches back.</summary>
        [Header("Autopilot")]
        [Tooltip("Drive the route by itself. Any drive key switches to manual control and T switches back.")]
        public bool autopilot = true;

        /// <summary>World space waypoints the autopilot drives through, in order.</summary>
        [Tooltip("World-space waypoints the autopilot drives through, in order.")]
        public Vector3[] route = Array.Empty<Vector3>();

        /// <summary>
        /// Optional target speed in m/s for each waypoint while driving towards it. Missing entries use
        /// <see cref="cruiseSpeed"/>.
        /// </summary>
        [Tooltip("Optional target speed in m/s per waypoint while driving towards it. Missing entries use Cruise Speed.")]
        public float[] routeSpeeds = Array.Empty<float>();

        /// <summary>Start again at the first waypoint after the last one.</summary>
        [Tooltip("Start again at the first waypoint after the last one.")]
        public bool loopRoute = true;

        /// <summary>Target speed of the autopilot in m/s.</summary>
        [Min(0f), Tooltip("Target speed of the autopilot in m/s.")]
        public float cruiseSpeed = 10f;

        /// <summary>A waypoint counts as reached within this horizontal distance in metres.</summary>
        [Min(0.1f), Tooltip("A waypoint counts as reached within this horizontal distance in metres.")]
        public float waypointRadius = 4f;

        /// <summary>
        /// Angle in degrees between the heading and the next waypoint at which the autopilot steers fully.
        /// </summary>
        [Header("Steering")]
        [Min(1f), Tooltip("Steering angle in degrees at which the autopilot steers fully.")]
        public float fullSteerAngle = 30f;

        /// <summary>How fast the steering input moves to its target, per second. 0 moves it at once.</summary>
        [Min(0f), Tooltip("How fast the steering input moves to its target, per second. 0 moves it at once.")]
        public float steerSpeed;

        private float _steer;
        private float _previousForward = 1f;
        private int _waypoint;

        /// <summary>The chassis the controller reads its speed and heading from.</summary>
        protected abstract RigidPhysicsBody Chassis { get; }

        /// <summary>Passes the input to the vehicle. Called once per physics step.</summary>
        protected abstract void ApplyInput(DriverInput input, float deltaTime);

        /// <summary>True while the route is driven, which is always the case in automated test runs.</summary>
        public bool AutopilotActive => autopilot || ExampleScene.IsAutomatedRun;

        /// <summary>Number of waypoints the autopilot has reached so far.</summary>
        public int WaypointsReached { get; private set; }

        /// <summary>The waypoint the autopilot drives towards.</summary>
        public Vector3 CurrentWaypoint => route != null && route.Length > 0 ? route[Mathf.Min(_waypoint, route.Length - 1)] : transform.position;

        /// <summary>Speed in m/s along the chassis forward axis, negative when reversing.</summary>
        public float ForwardSpeed
        {
            get
            {
                RigidPhysicsBody chassis = Chassis;
                if (!chassis || !chassis.IsValid)
                    return 0f;

                return Vector3.Dot(chassis.linearVelocity, chassis.rotation * Vector3.forward);
            }
        }

        /// <summary>Starts reading input every physics step and stops the camera from using WASD.</summary>
        protected virtual void OnEnable()
        {
            PhysicsWorld.OnPrePhysicsTick += Tick;
            ExampleCamera.AllowKeyboardMove = false;
        }

        /// <summary>Stops reading input and gives WASD back to the camera.</summary>
        protected virtual void OnDisable()
        {
            PhysicsWorld.OnPrePhysicsTick -= Tick;
            ExampleCamera.AllowKeyboardMove = true;
        }

        /// <summary>Switches between the autopilot and manual control when T or a drive key is pressed.</summary>
        protected virtual void Update()
        {
            if (ExampleScene.IsAutomatedRun)
                return;

            if (ExampleInput.GetKeyDown(KeyCode.T))
                autopilot = !autopilot;
            else if (autopilot && AnyDriveKey())
                autopilot = false;
        }

        private static bool AnyDriveKey()
            => ExampleInput.GetKey(KeyCode.W) || ExampleInput.GetKey(KeyCode.S) || ExampleInput.GetKey(KeyCode.A) || ExampleInput.GetKey(KeyCode.D)
               || ExampleInput.GetKey(KeyCode.UpArrow) || ExampleInput.GetKey(KeyCode.DownArrow)
               || ExampleInput.GetKey(KeyCode.LeftArrow) || ExampleInput.GetKey(KeyCode.RightArrow)
               || ExampleInput.GetKey(KeyCode.Space);

        private void Tick(float deltaTime)
        {
            RigidPhysicsBody chassis = Chassis;
            if (!chassis || !chassis.IsValid)
                return;

            DriverInput input = AutopilotActive ? Autopilot() : Keyboard();

            // Brake to a stop before the gear box may reverse direction, as Jolt's vehicle samples do.
            if (_previousForward * input.Forward < 0f)
            {
                float speed = ForwardSpeed;
                if ((input.Forward > 0f && speed < -0.1f) || (input.Forward < 0f && speed > 0.1f))
                {
                    input.Forward = 0f;
                    input.Brake = 1f;
                }
                else
                {
                    _previousForward = input.Forward;
                }
            }

            _steer = steerSpeed > 0f ? Mathf.MoveTowards(_steer, input.Steer, steerSpeed * deltaTime) : input.Steer;
            input.Steer = _steer;

            ApplyInput(input, deltaTime);
        }

        private static DriverInput Keyboard()
        {
            DriverInput input = new DriverInput
            {
                Forward = ExampleInput.Axis(KeyCode.S, KeyCode.W) + ExampleInput.Axis(KeyCode.DownArrow, KeyCode.UpArrow),
                Steer = ExampleInput.Axis(KeyCode.A, KeyCode.D) + ExampleInput.Axis(KeyCode.LeftArrow, KeyCode.RightArrow),
            };

            input.Forward = Mathf.Clamp(input.Forward, -1f, 1f);
            input.Steer = Mathf.Clamp(input.Steer, -1f, 1f);

            // The hand brake cancels the gas pedal.
            if (ExampleInput.GetKey(KeyCode.Space))
            {
                input.Forward = 0f;
                input.HandBrake = 1f;
            }

            return input;
        }

        private DriverInput Autopilot()
        {
            DriverInput input = new DriverInput();
            if (route == null || route.Length == 0)
                return input;

            RigidPhysicsBody chassis = Chassis;
            Vector3 position = chassis.position;

            Vector3 toTarget = route[_waypoint] - position;
            toTarget.y = 0f;

            if (toTarget.magnitude < waypointRadius)
            {
                WaypointsReached++;
                if (_waypoint + 1 < route.Length)
                    _waypoint++;
                else if (loopRoute)
                    _waypoint = 0;
                else
                    return new DriverInput { Brake = 1f };

                toTarget = route[_waypoint] - position;
                toTarget.y = 0f;
            }

            // Signed angle to the target around world up. It is positive when the target is to the right.
            Vector3 heading = chassis.rotation * Vector3.forward;
            heading.y = 0f;
            float angle = Vector3.SignedAngle(heading, toTarget, Vector3.up);
            input.Steer = Mathf.Clamp(angle / fullSteerAngle, -1f, 1f);

            float target = _waypoint < routeSpeeds.Length && routeSpeeds[_waypoint] > 0f ? routeSpeeds[_waypoint] : cruiseSpeed;
            target *= Mathf.Lerp(1f, 0.4f, Mathf.Abs(angle) / 90f);

            float speed = ForwardSpeed;
            input.Forward = Mathf.Clamp01((target - speed) * 0.5f + 0.2f);

            if (speed > target + 1f)
            {
                input.Forward = 0f;
                input.Brake = Mathf.Clamp01((speed - target - 1f) * 0.3f);
            }

            return input;
        }

        /// <summary>Draws the autopilot route.</summary>
        protected virtual void OnDrawGizmosSelected()
        {
            if (route == null || route.Length == 0)
                return;

            Gizmos.color = Color.cyan;
            for (int i = 0; i < route.Length; i++)
            {
                Gizmos.DrawWireSphere(route[i], waypointRadius * 0.25f);
                if (i + 1 < route.Length || loopRoute)
                    Gizmos.DrawLine(route[i], route[(i + 1) % route.Length]);
            }
        }
    }
}
