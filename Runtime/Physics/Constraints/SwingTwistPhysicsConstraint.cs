using Unity.Mathematics;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Ball and socket joint with separate swing and twist limits, for ragdolls and shoulders, like Unity's
    /// CharacterJoint. <see cref="TwoBodyPhysicsConstraint.Axis"/> is the twist axis and
    /// <see cref="TwoBodyPhysicsConstraint.SecondaryAxis"/> the plane axis. The normal axis is plane x twist. In
    /// constraint space X is twist, Y is normal and Z is plane, which differs from the X, Y and X x Y of SixDOF.
    /// CurrentRotation and TargetRotation are in this space. Swing and twist motors drive to a target rotation, a
    /// target angular velocity or both, in constraint space. Angles are in degrees.
    /// https://jrouwe.github.io/JoltPhysics/class_swing_twist_constraint.html
    /// </summary>
    [AddComponentMenu("Jolt/Constraint/Swing Twist Constraint")]
    [JoltDocs("class_swing_twist_constraint.html")]
    [JoltSource("Physics/Constraints/SwingTwistConstraint.h")]
    [JoltWraps("SwingTwistConstraint", "SwingTwistConstraintSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "SwingTwistPhysicsConstraint.html")]
    public class SwingTwistPhysicsConstraint : TwoBodyPhysicsConstraint
    {
        [Header("Swing")]
        [SerializeField, Tooltip("With Cone the swing is limited by a symmetric elliptic cone. With Pyramid the swing is limited per axis.")]
        private SwingType swingType = SwingType.Cone;

        [SerializeField, Range(0.0f, 180f), Tooltip("Half angle in degrees that the twist axis may swing towards the normal axis. This is rotation around the plane axis.")]
        private float normalHalfConeAngle = 45f;

        [SerializeField, Range(0.0f, 180f), Tooltip("Half angle in degrees that the twist axis may swing towards the plane axis. This is rotation around the normal axis.")]
        private float planeHalfConeAngle = 45f;

        [Header("Twist")]
        [SerializeField, Range(-180f, 180f), Tooltip("Lower twist limit around the twist axis, in degrees.")]
        private float twistMinAngle = -45f;

        [SerializeField, Range(-180f, 180f), Tooltip("Upper twist limit around the twist axis, in degrees.")]
        private float twistMaxAngle = 45f;

        [Header("Motor / Friction")]
        [SerializeField, Tooltip("Motor state of the two swing axes.")]
        private MotorState swingMotorState = MotorState.Off;

        [SerializeField, Tooltip("Motor state of the twist axis.")]
        private MotorState twistMotorState = MotorState.Off;

        [SerializeField, Tooltip("Target rotation of the body relative to the connected body in constraint space, as Euler angles in degrees. Used by Position motors.")]
        private Vector3 targetRotation;

        [SerializeField, Tooltip("Target angular velocity of the body in its constraint space, in degrees per second. Used by Velocity motors.")]
        private Vector3 targetAngularVelocity;

        [SerializeField, Tooltip("Torque limits and spring of the swing motor.")]
        private ConstraintMotorSettings swingMotor = new ConstraintMotorSettings();

        [SerializeField, Tooltip("Torque limits and spring of the twist motor.")]
        private ConstraintMotorSettings twistMotor = new ConstraintMotorSettings();

        [SerializeField, Min(0f), Tooltip("Maximum friction torque (N m) applied when the motors are off.")]
        private float maxFrictionTorque;

        #region Runtime API

        /// <summary>The native swing-twist constraint. Throws if it was not created.</summary>
        public new SwingTwistConstraint Constraint => (SwingTwistConstraint)base.Constraint;

        /// <summary>Rotation of the body relative to the connected body in constraint space, or identity when not created.</summary>
        public Quaternion CurrentRotation => NativeAs<SwingTwistConstraint>() is { } c ? (Quaternion)c.GetRotationInConstraintSpace() : Quaternion.identity;

        /// <summary>
        /// Half angle in degrees that the twist axis may swing towards the normal axis, which is rotation around the
        /// plane axis. Clamped to 0 to 180. Like the swing 1 limit of Unity's CharacterJoint.
        /// </summary>
        public float NormalHalfConeAngle
        {
            get => normalHalfConeAngle;
            set
            {
                normalHalfConeAngle = Mathf.Clamp(value, 0f, 180f);
                if (NativeAs<SwingTwistConstraint>() is { } c) c.NormalHalfConeAngle = math.radians(normalHalfConeAngle);
            }
        }

        /// <summary>
        /// Half angle in degrees that the twist axis may swing towards the plane axis, which is rotation around the
        /// normal axis. Clamped to 0 to 180. Like the swing 2 limit of Unity's CharacterJoint.
        /// </summary>
        public float PlaneHalfConeAngle
        {
            get => planeHalfConeAngle;
            set
            {
                planeHalfConeAngle = Mathf.Clamp(value, 0f, 180f);
                if (NativeAs<SwingTwistConstraint>() is { } c) c.PlaneHalfConeAngle = math.radians(planeHalfConeAngle);
            }
        }

        /// <summary>Lower twist limit around the twist axis in degrees. Clamped to -180 to 180.</summary>
        public float TwistMinAngle
        {
            get => twistMinAngle;
            set
            {
                twistMinAngle = Mathf.Clamp(value, -180f, 180f);
                if (NativeAs<SwingTwistConstraint>() is { } c) c.TwistMinAngle = math.radians(twistMinAngle);
            }
        }

        /// <summary>Upper twist limit around the twist axis in degrees. Clamped to -180 to 180.</summary>
        public float TwistMaxAngle
        {
            get => twistMaxAngle;
            set
            {
                twistMaxAngle = Mathf.Clamp(value, -180f, 180f);
                if (NativeAs<SwingTwistConstraint>() is { } c) c.TwistMaxAngle = math.radians(twistMaxAngle);
            }
        }

        /// <summary>
        /// Motor state of the two swing axes. Position drives to <see cref="TargetRotation"/> and Velocity to
        /// <see cref="TargetAngularVelocity"/>.
        /// </summary>
        public MotorState SwingMotorState
        {
            get => swingMotorState;
            set
            {
                swingMotorState = value;
                if (NativeAs<SwingTwistConstraint>() is { } c) c.SwingMotorState = value;
            }
        }

        /// <summary>
        /// Motor state of the twist axis. Position drives to <see cref="TargetRotation"/> and Velocity to
        /// <see cref="TargetAngularVelocity"/>.
        /// </summary>
        public MotorState TwistMotorState
        {
            get => twistMotorState;
            set
            {
                twistMotorState = value;
                if (NativeAs<SwingTwistConstraint>() is { } c) c.TwistMotorState = value;
            }
        }

        /// <summary>Target rotation in constraint space for position motors.</summary>
        public Quaternion TargetRotation
        {
            get => Quaternion.Euler(targetRotation);
            set
            {
                targetRotation = value.eulerAngles;
                if (NativeAs<SwingTwistConstraint>() is { } c) c.TargetOrientationCS = value;
            }
        }

        /// <summary>Target angular velocity in degrees per second, in the constraint space of body 2, for velocity motors.</summary>
        public Vector3 TargetAngularVelocity
        {
            get => targetAngularVelocity;
            set
            {
                targetAngularVelocity = value;
                if (NativeAs<SwingTwistConstraint>() is { } c) c.TargetAngularVelocityCS = math.radians((float3)value);
            }
        }

        /// <summary>
        /// Torque limits and spring of the swing motor. Assign a new or modified instance to apply it to a running
        /// constraint.
        /// </summary>
        public ConstraintMotorSettings SwingMotor
        {
            get => swingMotor;
            set
            {
                swingMotor = value ?? new ConstraintMotorSettings();
                if (NativeAs<SwingTwistConstraint>() is { } c) c.SwingMotorSettings = swingMotor.ToNative();
            }
        }

        /// <summary>
        /// Torque limits and spring of the twist motor. Assign a new or modified instance to apply it to a running
        /// constraint.
        /// </summary>
        public ConstraintMotorSettings TwistMotor
        {
            get => twistMotor;
            set
            {
                twistMotor = value ?? new ConstraintMotorSettings();
                if (NativeAs<SwingTwistConstraint>() is { } c) c.TwistMotorSettings = twistMotor.ToNative();
            }
        }

        /// <summary>
        /// Maximum friction torque in newton metres applied while the motors are off. Negative values become 0.
        /// </summary>
        public float MaxFrictionTorque
        {
            get => maxFrictionTorque;
            set
            {
                maxFrictionTorque = Mathf.Max(0f, value);
                if (NativeAs<SwingTwistConstraint>() is { } c) c.MaxFrictionTorque = maxFrictionTorque;
            }
        }

        #endregion

        protected override unsafe Constraint CreateConstraint()
        {
            WorldFrame frame = ComputeWorldFrame();

            using SwingTwistConstraintSettings settings = SwingTwistConstraintSettings.Create();
            ApplyCommonSettings(settings);
            settings.Space = ConstraintSpace.WorldSpace;
            settings.Position1 = ToRVec3(frame.Point1);
            settings.TwistAxis1 = frame.AxisX1;
            settings.PlaneAxis1 = frame.AxisY1;
            settings.Position2 = ToRVec3(frame.Point2);
            settings.TwistAxis2 = frame.AxisX2;
            settings.PlaneAxis2 = frame.AxisY2;
            settings.SwingType = swingType;
            settings.NormalHalfConeAngle = math.radians(normalHalfConeAngle);
            settings.PlaneHalfConeAngle = math.radians(planeHalfConeAngle);
            settings.TwistMinAngle = math.radians(Mathf.Min(twistMinAngle, twistMaxAngle));
            settings.TwistMaxAngle = math.radians(Mathf.Max(twistMinAngle, twistMaxAngle));
            settings.MaxFrictionTorque = maxFrictionTorque;
            swingMotor.ApplyTo(settings.GetSwingMotorSettings());
            twistMotor.ApplyTo(settings.GetTwistMotorSettings());

            return CreateTwoBodyConstraint((b1, b2) => SwingTwistConstraint.Create(b1, b2, settings));
        }

        protected override void OnConstraintCreated()
        {
            base.OnConstraintCreated();
            ApplyMotors(Constraint);
        }

        protected override void ApplyRuntimeSettings()
        {
            base.ApplyRuntimeSettings();

            SwingTwistConstraint c = Constraint;
            c.NormalHalfConeAngle = math.radians(normalHalfConeAngle);
            c.PlaneHalfConeAngle = math.radians(planeHalfConeAngle);
            c.TwistMinAngle = math.radians(Mathf.Min(twistMinAngle, twistMaxAngle));
            c.TwistMaxAngle = math.radians(Mathf.Max(twistMinAngle, twistMaxAngle));
            c.MaxFrictionTorque = maxFrictionTorque;
            c.SwingMotorSettings = swingMotor.ToNative();
            c.TwistMotorSettings = twistMotor.ToNative();
            ApplyMotors(c);
        }

        private void ApplyMotors(SwingTwistConstraint c)
        {
            c.TargetOrientationCS = Quaternion.Euler(targetRotation);
            c.TargetAngularVelocityCS = math.radians((float3)targetAngularVelocity);
            c.SwingMotorState = swingMotorState;
            c.TwistMotorState = twistMotorState;
        }

        protected override void GetLastStepImpulses(out float linear, out float angular)
        {
            SwingTwistConstraint c = Constraint;
            linear = math.length(c.GetTotalLambdaPosition());
            angular = Length(c.GetTotalLambdaSwingY(), c.GetTotalLambdaSwingZ(), c.GetTotalLambdaTwist());
        }
    }
}
