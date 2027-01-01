using Unity.Mathematics;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// A wheel of a <see cref="WheeledVehiclePhysicsConstraint"/> or motorcycle, like Unity's WheelCollider. Adds tire
    /// friction curves, steering, brakes and suspension geometry. The steering axis and wheel orientation are worked out
    /// from the caster, king-pin, camber and toe angles, mirrored for wheels on the left side of the chassis.
    /// </summary>
    [AddComponentMenu("Jolt/Vehicles/Wheeled Vehicle - Wheel")]
    [JoltDocs("class_wheel_settings_w_v.html")]
    [JoltSource("Physics/Vehicle/WheeledVehicleController.h")]
    [JoltWraps("WheelWV", "WheelSettingsWV")]
    // Computed from caster, king-pin, camber and toe in ApplyToWheelSettings, so the base values are never used.
    [HideInheritedFields("wheelUp", "wheelForward", "steeringAxis")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "WheeledVehicleWheel.html")]
    public class WheeledVehicleWheel : VehicleWheel
    {
        #region Fields

        [Group("Physics"), SerializeField]
        [Tooltip("Moment of inertia (kg m^2), for a cylinder this would be 0.5 * M * R^2 which is 0.9 for a wheel with a mass of 20 kg and radius 0.3 m")]
        private float inertia = 0.9f;

        [Group("Physics"), SerializeField]
        [Tooltip("Angular damping factor of the wheel: dw/dt = -c * w. Value should be zero or positive and is usually close to 0.")]
        private float angularDamping = 0.2f;

        [Group("Physics"), SerializeField]
        [Tooltip("On the Y-axis: friction in the forward direction of the tire. " +
                 "Friction is normally between 0 (no friction) and 1 (full friction) although friction can be a little bit higher than 1 because of the profile of a tire. " +
                 "On the X-axis: the slip ratio (fraction) defined as (omega_wheel * r_wheel - v_longitudinal) / |v_longitudinal|. " +
                 "You can see slip ratio as the amount the wheel is spinning relative to the floor: 0 means the wheel has full traction " +
                 "and is rolling perfectly in sync with the ground, 1 is for example when the wheel is locked and sliding over the ground.")]
        private AnimationCurve longitudinalFriction = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.06f, 1.2f), new Keyframe(0.2f, 1f));

        [Group("Physics"), SerializeField]
        [Tooltip("On the Y-axis: friction in the sideways direction of the tire. " +
                 "Friction is normally between 0 (no friction) and 1 (full friction) although friction can be a little bit higher than 1 because of the profile of a tire. " +
                 "On the X-axis: the slip angle (degrees) defined as angle between relative contact velocity and tire direction.")]
        private AnimationCurve lateralFriction = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(3f, 1.2f), new Keyframe(20f, 1f));

        [Group("Steering"), SerializeField]
        [Tooltip("How much this wheel can steer (degrees)")]
        private float maxSteerAngle = 70f;

        [Group("Brakes"), SerializeField]
        [Tooltip("How much torque (Nm) the brakes can apply to this wheel")]
        private float maxBrakeTorque = 1500.0f;

        [Group("Brakes"), SerializeField]
        [Tooltip("How much torque (Nm) the hand brake can apply to this wheel (usually only applied to the rear wheels)")]
        private float maxHandBrakeTorque = 4000.0f;

        /// <summary>The backward tilt of the steering axis in degrees, seen from the side. Positive values make the vehicle hold a straight line better.</summary>
        [Group("Suspension"), SerializeField]
        [Tooltip("Caster angle in degrees. The backward tilt of the steering axis in the side plane. Positive adds straight-line stability.")]
        protected float casterAngle = 0f;

        /// <summary>The inward tilt of the steering axis in degrees, seen from the front. Mirrored for wheels on the left side.</summary>
        [Group("Suspension"), SerializeField]
        [Tooltip("King-pin angle in degrees. The inward tilt of the steering axis viewed from the front of the vehicle. Mirrored for wheels on the left, -X side.")]
        protected float kingPinAngle = 0f;

        /// <summary>The tilt of the wheel from vertical in degrees. Positive leans the top of the wheel outward on both sides.</summary>
        [Group("Suspension"), SerializeField]
        [Tooltip("Camber angle in degrees. The tilt of the wheel from vertical. Positive leans the top of the wheel outward on both sides.")]
        protected float camber = 0f;

        /// <summary>The turn of the wheel away from straight ahead in degrees. Positive is toe in, with the front of the wheel pointing towards the middle of the car.</summary>
        [Group("Suspension"), SerializeField]
        [Tooltip("Toe angle in degrees. The rotation of the wheel about the vertical axis away from straight-ahead. Positive is toe-in, where the front of the wheel points towards the center of the car.")]
        protected float toe = 0f;

        #endregion

        #region Properties

        /// <summary>The native Jolt wheeled vehicle wheel, or null while the vehicle is not built.</summary>
        public WheelWV WheelWV => Wheel as WheelWV;

        /// <summary>
        /// Velocity difference between ground and wheel relative to ground velocity
        /// </summary>
        public float LongitudinalSlip
        {
            get => WheelWV?.LongitudinalSlip ?? 0f;
            set
            {
                if (WheelWV)
                    WheelWV.LongitudinalSlip = value;
            }
        }

        /// <summary>
        /// Angular difference (in degrees) between ground and wheel relative to ground velocity
        /// </summary>
        public float LateralSlip
        {
            get => WheelWV?.LateralSlip * Mathf.Rad2Deg ?? 0f;
            set
            {
                if (WheelWV)
                    WheelWV.LateralSlip = value * Mathf.Deg2Rad;
            }
        }

        /// <summary>
        /// Combined friction coefficient in longitudinal direction (combines terrain and tires)
        /// </summary>
        public float CombinedLongitudinalFriction
        {
            get => WheelWV?.CombinedLongitudinalFriction ?? 0f;
            set
            {
                if (WheelWV)
                    WheelWV.CombinedLongitudinalFriction = value;
            }
        }

        /// <summary>
        /// Combined friction coefficient in lateral direction (combines terrain and tires)
        /// </summary>
        public float CombinedLateralFriction
        {
            get => WheelWV?.CombinedLateralFriction ?? 0f;
            set
            {
                if (WheelWV)
                    WheelWV.CombinedLateralFriction = value;
            }
        }

        /// <summary>
        /// Amount of impulse that the brakes can apply to the floor (excluding friction)
        /// </summary>
        public float BrakeImpulse
        {
            get => WheelWV?.BrakeImpulse ?? 0f;
            set
            {
                if (WheelWV)
                    WheelWV.BrakeImpulse = value;
            }
        }

        #endregion

        /// <summary>
        /// Called by the vehicle while it is built. Fills in the shared wheel settings, then the steering axis and wheel
        /// orientation from the suspension angles, the inertia, damping, steering and brake limits, and the friction curves.
        /// </summary>
        public unsafe void ApplyToWheelSettings(int index, WheelSettingsWV settings)
        {
            base.ApplyToWheelSettings(index, settings);

            float casterRad = casterAngle * Mathf.Deg2Rad;
            float kingPinRad = kingPinAngle * Mathf.Deg2Rad;
            float camberRad = camber * Mathf.Deg2Rad;
            float toeRad = toe * Mathf.Deg2Rad;

            // The angles are defined for a wheel on the right, +X side of the chassis. Wheels on the -X side get the
            // X of the steering axis, wheel up and wheel forward flipped like flip_x in Jolt's VehicleConstraintTest,
            // so king-pin and camber lean both sides the same way relative to the car and toe is symmetric.
            float3 mirror = settings.Position.x < 0f ? new float3(-1f, 1f, 1f) : new float3(1f, 1f, 1f);
            settings.SteeringAxis = mirror * math.normalizesafe(new float3(-math.tan(kingPinRad), 1, -math.tan(casterRad)));
            settings.WheelUp = mirror * new float3(math.sin(camberRad), math.cos(camberRad), 0);
            settings.WheelForward = mirror * new float3(-math.sin(toeRad), 0, math.cos(toeRad));

            settings.Inertia = inertia > 0.0f ? inertia : 0.9f;
            settings.AngularDamping = angularDamping;
            settings.MaxSteerAngle = Mathf.Deg2Rad * maxSteerAngle;
            settings.MaxBrakeTorque = maxBrakeTorque;
            settings.MaxHandBrakeTorque = maxHandBrakeTorque;

            LinearCurve* longitudinal = settings.GetLongitudinalFriction();
            LinearCurve* lateral = settings.GetLateralFriction();

            longitudinal->FromAnimationCurve(longitudinalFriction);
            lateral->FromAnimationCurve(lateralFriction);
        }

        /// <summary>
        /// Apply a torque (N m) to the wheel for a particular delta time
        /// </summary>
        /// <param name="torque"></param>
        /// <param name="deltaTime"></param>
        public void ApplyTorque(float torque, float deltaTime) => WheelWV?.ApplyTorque(torque, deltaTime);

        // Removed, see VehicleWheel.WheelUpdate. The VehicleConstraint runs WheelWV.Update internally each physics
        // step, so calling it here would integrate the wheel twice.
        //public override void WheelUpdate(VehicleConstraint constraint, float dt)
        //{
        //    if (IsValid)
        //        WheelWV?.Update((uint)WheelIndex, dt, constraint);
        //}
    }
}
