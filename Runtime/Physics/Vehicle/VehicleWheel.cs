using Unity.Mathematics;
using UnityEngine;

#if JOLT_DOUBLE_PRECISION
using JoltRVec3 = Unity.Mathematics.double4;
#else
using JoltRVec3 = Unity.Mathematics.float4;
#endif

namespace Jolt.Physics
{
    /// <summary>
    /// One wheel of a vehicle. Place the GameObject at the suspension attachment point, which is the top of the
    /// suspension and usually where the wheel center is at full compression. The wheel hangs
    /// <c>Suspension Max Length</c> below it along the suspension direction. The runtime readouts for contact,
    /// suspension, slip and RPM are valid after the vehicle constraint is created and describe the last physics step.
    /// </summary>
    [JoltDocs("class_wheel_settings.html")]
    [JoltSource("Physics/Vehicle/Wheel.h")]
    [JoltWraps("Wheel", "WheelSettings")]
    public abstract class VehicleWheel : MonoBehaviour
    {
        #region Fields

        /// <summary>The vehicle this wheel belongs to. The vehicle fills it in when it builds its wheels.</summary>
        [SerializeField, Tooltip("The vehicle this wheel belongs to. Filled in automatically by the vehicle.")]
        protected VehiclePhysicsConstraint vehicleConstraint;

        [Group("Wheel"), SerializeField, Min(0.01f)]
        [Tooltip("Radius of the wheel (m)")]
        private float radius = 0.3f;

        [Group("Wheel"), SerializeField, Min(0f)]
        [Tooltip("Width of the wheel (m)")]
        private float width = 0.1f;

        [Group("Wheel"), SerializeField]
        [Tooltip("Optional visual wheel mesh. When assigned it is moved and rotated each frame to match the simulated wheel's suspension travel, roll and steer.")]
        private Transform wheelTransform;

        [Group("Wheel"), SerializeField]
        [Tooltip("Which local axis of the wheel mesh is its spin axis, pointing right. The default (1,0,0) suits a wheel modelled to roll around local X.")]
        private Vector3 wheelMeshRight = Vector3.right;

        [Group("Wheel"), SerializeField]
        [Tooltip("Which local axis of the wheel mesh points up. The default is (0,1,0).")]
        private Vector3 wheelMeshUp = Vector3.up;

        [Group("Wheel"), SerializeField]
        [Tooltip("Up direction when the wheel is in the neutral steering position " +
                 "(usually Vector3.up but can be used to give the wheel camber or for a bike would be -suspensionDirection)")]
        private Vector3 wheelUp = Vector3.up;

        [Group("Wheel"), SerializeField]
        [Tooltip("Forward direction when the wheel is in the neutral steering position " +
                 "(usually Vector3.forward but can be used to give the wheel toe, does not need to be perpendicular to wheelUp)")]
        private Vector3 wheelForward = Vector3.forward;

        [Group("Steering"), SerializeField]
        [Tooltip("Direction of the steering axis in local space of the body, should point up (e.g. for a bike would be -suspensionDirection)")]
        private Vector3 steeringAxis = Vector3.up;

        [Group("Suspension"), SerializeField]
        [Tooltip("If disabled, the forces are applied at the collision contact point. " +
                 "This leads to a more accurate simulation when interacting with dynamic objects but makes the vehicle less stable. " +
                 "When setting this to true, all forces will be applied to a fixed point on the vehicle body.")]
        private bool enableSuspensionForcePoint;

        [Group("Suspension"), SerializeField, ShowIf(nameof(enableSuspensionForcePoint))]
        [Tooltip("Where tire forces (suspension and traction) are applied, in local space of the body. " +
                 "A good default is the center of the wheel in its neutral pose. See enableSuspensionForcePoint.")]
        private Vector3 suspensionForcePoint;

        [Group("Suspension"), SerializeField]
        [Tooltip("Direction of the suspension in local space of the body, should point down")]
        private Vector3 suspensionDirection = Vector3.down;

        [Group("Suspension"), SerializeField]
        [Tooltip("How long the suspension is in max raised position relative to the attachment point (m)")]
        private float suspensionMinLength = 0.3f;

        [Group("Suspension"), SerializeField]
        [Tooltip("How long the suspension is in max droop position relative to the attachment point (m)")]
        private float suspensionMaxLength = 0.5f;

        [Group("Suspension"), SerializeField]
        [Tooltip("The natural length (m) of the suspension spring is defined as suspensionMaxLength + suspensionPreloadLength. " +
                                                      "Can be used to preload the suspension as the spring is compressed by suspensionPreloadLength when the suspension is in max droop position. " +
                                                      "Note that this means when the vehicle touches the ground there is a discontinuity so it will also make the vehicle more bouncy as we're updating with discrete time steps.")]
        private float suspensionPreloadLength;

        [Group("Suspension"), SerializeField]
        [Tooltip("Settings for the suspension spring")]
        private ConstraintSpringSettings suspensionSpring = new ConstraintSpringSettings(SpringMode.FrequencyAndDamping, 1.5f, 0.5f);

        #endregion

        #region Properties

        /// <summary>The index of this wheel in the vehicle, or -1 until the vehicle has built it.</summary>
        public int WheelIndex { get; private set; } = -1;

        /// <summary>True once the vehicle has assigned this wheel an index.</summary>
        public bool IsValid => WheelIndex >= 0;

        /// <summary>True while the native wheel exists, which is while the vehicle constraint is alive.</summary>
        public bool HasWheel => Wheel;

        /// <summary>The vehicle this wheel belongs to.</summary>
        public VehiclePhysicsConstraint Vehicle => vehicleConstraint;

        /// <summary>Wheel radius in metres.</summary>
        public float Radius => radius;

        /// <summary>Wheel width in metres.</summary>
        public float Width => width;

        /// <summary>Shortest suspension length in metres.</summary>
        public float SuspensionMinLength => suspensionMinLength;

        /// <summary>Longest suspension length in metres.</summary>
        public float SuspensionMaxLength => Mathf.Max(suspensionMaxLength, suspensionMinLength);

        /// <summary>The native Jolt wheel, or null while the vehicle constraint does not exist.</summary>
        protected Wheel Wheel { get; private set; }

        /// <summary>
        /// Get/Set the angular velocity (degrees/s) for this wheel, note that positive means the wheel is rotating such that the car moves forward
        /// </summary>
        public float AngularVelocity
        {
            get => Wheel ? Wheel.AngularVelocity * Mathf.Rad2Deg : 0f;
            set { if (Wheel) Wheel.AngularVelocity = value * Mathf.Deg2Rad; }
        }

        /// <summary>Wheel speed in revolutions per minute. Positive is rolling forward.</summary>
        public float RPM => Wheel ? Wheel.AngularVelocity * (60f / (2f * Mathf.PI)) : 0f;

        /// <summary>Speed of the tire surface in m/s, which is the angular velocity times the radius.</summary>
        public float TireSpeed => Wheel ? Wheel.AngularVelocity * radius : 0f;

        /// <summary>
        /// Get/Set the current rotation angle of the wheel in degrees
        /// </summary>
        public float RotationAngle
        {
            get => Wheel ? Wheel.RotationAngle * Mathf.Rad2Deg : 0f;
            set { if (Wheel) Wheel.RotationAngle = value * Mathf.Deg2Rad; }
        }

        /// <summary>
        /// Get/Set the current steer angle of the wheel in degrees, positive is to the right (towards +X of the chassis)
        /// </summary>
        public float SteerAngle
        {
            // Jolt's angle is right-handed, so positive turns towards -X, which is left in Unity. The sign is flipped.
            get => Wheel ? -Wheel.SteerAngle * Mathf.Rad2Deg : 0f;
            set { if (Wheel) Wheel.SteerAngle = -value * Mathf.Deg2Rad; }
        }

        /// <summary>
        /// Returns true if the wheel is touching an object
        /// </summary>
        public bool HasContact => Wheel && Wheel.HasContact();

        /// <summary>
        /// Returns the body ID of the body that this wheel is touching
        /// </summary>
        public BodyID GetContactBodyID => Wheel ? Wheel.GetContactBodyID() : BodyID.Invalid();

        /// <summary>The component of the body the wheel is touching, or null.</summary>
        public PhysicsBody ContactBody => HasContact ? PhysicsBody.FromBodyID(Wheel.GetContactBodyID()) : null;

        /// <summary>
        /// Returns the sub shape ID where we're contacting the body
        /// </summary>
        public SubShapeID GetContactSubShapeID => Wheel ? Wheel.GetContactSubShapeID() : default;

        /// <summary>
        /// Returns the current contact position in world space (note by the time you call this the vehicle has moved)
        /// </summary>
        public JoltRVec3 GetContactPosition => Wheel ? Wheel.GetContactPosition() : default;

        /// <summary>Contact point in world space as a Vector3, or the wheel position when there is no contact.</summary>
        public Vector3 ContactPoint
        {
            get
            {
                if (!HasContact)
                    return transform.position;

                JoltRVec3 p = Wheel.GetContactPosition();
                return new Vector3((float)p.x, (float)p.y, (float)p.z);
            }
        }

        /// <summary>
        /// Velocity of the contact point (m / s, not relative to the wheel but in world space)
        /// </summary>
        public float3 GetContactPointVelocity => Wheel ? Wheel.GetContactPointVelocity() : default;

        /// <summary>
        /// Returns the current contact normal in world space (note by the time you call this the vehicle has moved)
        /// </summary>
        public float3 GetContactNormal => Wheel ? Wheel.GetContactNormal() : default;

        /// <summary>
        /// Returns longitudinal direction (direction along the wheel relative to floor) in world space (note by the time you call this the vehicle has moved)
        /// </summary>
        public float3 GetContactLongitudinal => Wheel ? Wheel.GetContactLongitudinal() : default;

        /// <summary>
        /// Returns lateral direction (sideways direction) in world space (note by the time you call this the vehicle has moved)
        /// </summary>
        public float3 GetContactLateral => Wheel ? Wheel.GetContactLateral() : default;

        /// <summary>
        /// Get the length of the suspension for a wheel (m) relative to the suspension attachment point (hard point)
        /// </summary>
        public float GetSuspensionLength => Wheel ? Wheel.GetSuspensionLength() : SuspensionMaxLength;

        /// <summary>Suspension compression. 0 is fully extended at max length and 1 is fully compressed at min length.</summary>
        public float SuspensionCompression
        {
            get
            {
                float range = SuspensionMaxLength - suspensionMinLength;
                return range > 0f ? Mathf.Clamp01((SuspensionMaxLength - GetSuspensionLength) / range) : 0f;
            }
        }

        /// <summary>
        /// Check if the suspension hit its upper limit
        /// </summary>
        public bool HasHitHardPoint => Wheel && Wheel.HasHitHardPoint();

        /// <summary>
        /// Get the total impulse (N s) that was applied by the suspension
        /// </summary>
        public float GetSuspensionLambda => Wheel ? Wheel.GetSuspensionLambda() : 0f;

        /// <summary>
        /// Get total impulse (N s) applied along the forward direction of the wheel
        /// </summary>
        public float GetLongitudinalLambda => Wheel ? Wheel.GetLongitudinalLambda() : 0f;

        /// <summary>
        /// Get total impulse (N s) applied along the sideways direction of the wheel
        /// </summary>
        public float GetLateralLambda => Wheel ? Wheel.GetLateralLambda() : 0f;

        /// <summary>Suspension force in N in the last step, which is the suspension impulse divided by the fixed time step.</summary>
        public float SuspensionForce => GetSuspensionLambda / Mathf.Max(Time.fixedDeltaTime, 1e-6f);

        /// <summary>Tire force in N along the wheel's forward direction in the last step.</summary>
        public float LongitudinalForce => GetLongitudinalLambda / Mathf.Max(Time.fixedDeltaTime, 1e-6f);

        /// <summary>Tire force in N along the wheel's sideways direction in the last step.</summary>
        public float LateralForce => GetLateralLambda / Mathf.Max(Time.fixedDeltaTime, 1e-6f);

        #endregion

        /// <summary>Called by the vehicle before it builds the wheel settings.</summary>
        internal void Bind(VehiclePhysicsConstraint vehicle) => vehicleConstraint = vehicle;

        /// <summary>
        /// Called by the vehicle while it is built. Stores <paramref name="index"/> as <see cref="WheelIndex"/> and copies
        /// the wheel shape, steering and suspension settings into the native wheel settings. The wheel position is taken
        /// relative to the chassis position and rotation, ignoring scale.
        /// </summary>
        public void ApplyToWheelSettings(int index, WheelSettings settings)
        {
            WheelIndex = index;

            if (!vehicleConstraint)
                vehicleConstraint = GetComponentInParent<VehiclePhysicsConstraint>();

            float3 sus = (suspensionDirection.sqrMagnitude > 0 ? suspensionDirection.normalized : Vector3.down);
            float3 steer = (steeringAxis.sqrMagnitude > 0 ? steeringAxis.normalized : Vector3.up);
            float3 wheelUpDir = (wheelUp.sqrMagnitude > 0 ? wheelUp.normalized : Vector3.up);
            float3 forwardDir = (wheelForward.sqrMagnitude > 0 ? wheelForward.normalized : Vector3.forward);

            // Body space has no scale, so use the chassis position and rotation only.
            Transform chassisTransform = vehicleConstraint.Chassis.transform;
            settings.Position = Quaternion.Inverse(chassisTransform.rotation) * (transform.position - chassisTransform.position);
            settings.SuspensionDirection = sus;
            settings.EnableSuspensionForcePoint = enableSuspensionForcePoint;
            settings.SuspensionForcePoint = suspensionForcePoint;
            settings.SteeringAxis = steer;
            settings.WheelUp = wheelUpDir;
            settings.WheelForward = forwardDir;

            settings.Radius = Mathf.Max(0.01f, radius);
            settings.Width = Mathf.Max(0.0f, width);
            settings.SuspensionMinLength = suspensionMinLength;
            settings.SuspensionMaxLength = Mathf.Max(suspensionMaxLength, suspensionMinLength);
            settings.SuspensionPreloadLength = suspensionPreloadLength;

            settings.SuspensionSpring = suspensionSpring.ToNative();
        }

        /// <summary>Called by the vehicle with the native wheel, which the vehicle owns, or null when it is destroyed.</summary>
        public void SetWheel(Wheel wheel) => Wheel = wheel;

        /// <summary>
        /// Drives the assigned <see cref="wheelTransform"/> from the simulated wheel transform, with suspension
        /// travel, roll and steer. Runs in LateUpdate, after PhysicsTransformSync wrote the chassis
        /// Transform for this frame. The wheel is placed relative to the chassis Transform rather than the chassis
        /// body, so it moves with the chassis' interpolated pose instead of stepping at the physics rate.
        /// </summary>
        private void LateUpdate()
        {
            if (!wheelTransform || !IsValid || !Wheel || !vehicleConstraint || !vehicleConstraint.Chassis)
                return;

            VehicleConstraint constraint = vehicleConstraint.Constraint;
            if (constraint == null)
                return;

            float4x4 local = constraint.GetWheelLocalTransform((uint)WheelIndex, wheelMeshRight, wheelMeshUp);
            quaternion localRotation = new quaternion(new float3x3(local.c0.xyz, local.c1.xyz, local.c2.xyz));

            // Body space has no scale, as in ApplyToWheelSettings.
            vehicleConstraint.Chassis.transform.GetPositionAndRotation(out Vector3 chassisPosition, out Quaternion chassisRotation);
            Vector3 position = chassisPosition + chassisRotation * (Vector3)local.c3.xyz;
            Quaternion rotation = chassisRotation * (Quaternion)localRotation;

            wheelTransform.SetPositionAndRotation(position, rotation);
        }

#if UNITY_EDITOR
        /// <summary>Draws the suspension travel and the wheel at full droop in the Scene view when the wheel is selected.</summary>
        protected virtual void OnDrawGizmosSelected()
        {
            // Suspension travel and the wheel at full droop, in the chassis frame.
            Transform frame = vehicleConstraint && vehicleConstraint.Chassis ? vehicleConstraint.Chassis.transform : transform.parent;
            Quaternion rotation = frame ? frame.rotation : transform.rotation;
            Vector3 direction = rotation * (suspensionDirection.sqrMagnitude > 0 ? suspensionDirection.normalized : Vector3.down);
            Vector3 top = transform.position + direction * suspensionMinLength;
            Vector3 bottom = transform.position + direction * SuspensionMaxLength;

            Gizmos.color = new Color(1f, 0.8f, 0.2f);
            Gizmos.DrawLine(transform.position, bottom);
            Gizmos.DrawWireSphere(top, 0.02f);

            Vector3 axle = rotation * Vector3.Cross(wheelUp.sqrMagnitude > 0 ? wheelUp.normalized : Vector3.up,
                                                    wheelForward.sqrMagnitude > 0 ? wheelForward.normalized : Vector3.forward);

            UnityEditor.Handles.color = Gizmos.color;
            UnityEditor.Handles.DrawWireDisc(bottom, axle, radius);
        }
#endif
    }
}
