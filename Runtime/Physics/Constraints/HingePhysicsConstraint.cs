using Unity.Mathematics;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Constrains two bodies so they share an anchor point and can only rotate around a single axis, like Unity's
    /// HingeJoint. <see cref="TwoBodyPhysicsConstraint.Axis"/> is the hinge axis and
    /// <see cref="TwoBodyPhysicsConstraint.SecondaryAxis"/> is the reference for the angle. Supports angular limits with
    /// an optional spring, friction, and a motor that drives to a target angle, a target angular velocity or both.
    /// Angles are in degrees.
    /// https://jrouwe.github.io/JoltPhysics/class_hinge_constraint.html
    /// </summary>
    [AddComponentMenu("Jolt/Constraint/Hinge Constraint")]
    [JoltDocs("class_hinge_constraint.html")]
    [JoltSource("Physics/Constraints/HingeConstraint.h")]
    [JoltWraps("HingeConstraint", "HingeConstraintSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "HingePhysicsConstraint.html")]
    public class HingePhysicsConstraint : TwoBodyPhysicsConstraint
    {
        [Header("Limits")]
        [SerializeField, Tooltip("Limit the rotation to [minLimit, maxLimit].")]
        private bool useLimits;

        [SerializeField, ShowIf(nameof(useLimits)), Range(-180f, 0f), Tooltip("Lower angular limit in degrees, relative to the rest pose.")]
        private float minLimit = -90f;

        [SerializeField, ShowIf(nameof(useLimits)), Range(0f, 180f), Tooltip("Upper angular limit in degrees, relative to the rest pose.")]
        private float maxLimit = 90f;

        [SerializeField, ShowIf(nameof(useLimits)), Tooltip("Spring that makes the limits soft. A frequency of 0 gives hard limits.")]
        private ConstraintSpringSettings limitsSpring = new ConstraintSpringSettings();

        [Header("Motor / Friction")]
        [SerializeField, Tooltip("Off turns the motor off. Velocity drives to Target Angular Velocity. Position drives to Target Angle with the motor spring. PositionAndVelocity does both.")]
        private MotorState motorState = MotorState.Off;

        [SerializeField, Range(-180f, 180f), Tooltip("Target angle in degrees for a Position motor.")]
        private float targetAngle;

        [SerializeField, Tooltip("Target angular velocity in degrees per second for a Velocity motor.")]
        private float targetAngularVelocity;

        [SerializeField, Tooltip("Torque limits of the motor and the spring used to reach the target angle.")]
        private ConstraintMotorSettings motor = new ConstraintMotorSettings();

        [SerializeField, Min(0f), Tooltip("Maximum friction torque (N m) applied around the hinge axis when the motor is off.")]
        private float maxFrictionTorque;

        #region Runtime API

        /// <summary>The native hinge constraint. Throws if it was not created.</summary>
        public new HingeConstraint Constraint => (HingeConstraint)base.Constraint;

        /// <summary>Current angle in degrees relative to the rest pose, or 0 when not created.</summary>
        public float Angle => NativeAs<HingeConstraint>() is { } c ? math.degrees(c.GetCurrentAngle()) : 0f;

        /// <summary>
        /// Whether the rotation is limited to <see cref="MinLimit"/> and <see cref="MaxLimit"/>. Like
        /// HingeJoint.useLimits. When off the hinge turns freely.
        /// </summary>
        public bool UseLimits
        {
            get => useLimits;
            set
            {
                useLimits = value;
                ApplyLimits();
            }
        }

        /// <summary>Lower limit in degrees, in [-180, 0].</summary>
        public float MinLimit
        {
            get => minLimit;
            set => SetLimits(value, maxLimit);
        }

        /// <summary>Upper limit in degrees, in [0, 180].</summary>
        public float MaxLimit
        {
            get => maxLimit;
            set => SetLimits(minLimit, value);
        }

        /// <summary>Sets both limits in degrees and turns <see cref="UseLimits"/> on.</summary>
        public void SetLimits(float minDegrees, float maxDegrees)
        {
            minLimit = Mathf.Clamp(minDegrees, -180f, 0f);
            maxLimit = Mathf.Clamp(maxDegrees, 0f, 180f);
            useLimits = true;
            ApplyLimits();
        }

        /// <summary>
        /// Spring that makes the limits soft. A frequency of 0 gives hard limits. Assign a new or modified instance to
        /// apply it to a running constraint.
        /// </summary>
        public ConstraintSpringSettings LimitsSpring
        {
            get => limitsSpring;
            set
            {
                limitsSpring = value ?? new ConstraintSpringSettings();
                if (NativeAs<HingeConstraint>() is { } c) c.LimitsSpringSettings = limitsSpring.ToNative();
            }
        }

        /// <summary>
        /// What the motor drives. Off turns it off, Velocity drives to <see cref="TargetAngularVelocity"/> and
        /// Position drives to <see cref="TargetAngle"/> with the motor spring. PositionAndVelocity does both.
        /// Like HingeJoint.useMotor.
        /// </summary>
        public MotorState MotorState
        {
            get => motorState;
            set
            {
                motorState = value;
                if (NativeAs<HingeConstraint>() is { } c) c.MotorState = value;
            }
        }

        /// <summary>Target angle in degrees for a position motor.</summary>
        public float TargetAngle
        {
            get => targetAngle;
            set
            {
                targetAngle = value;
                if (NativeAs<HingeConstraint>() is { } c) c.TargetAngle = math.radians(value);
            }
        }

        /// <summary>Target angular velocity in degrees per second for a velocity motor.</summary>
        public float TargetAngularVelocity
        {
            get => targetAngularVelocity;
            set
            {
                targetAngularVelocity = value;
                if (NativeAs<HingeConstraint>() is { } c) c.TargetAngularVelocity = math.radians(value);
            }
        }

        /// <summary>Motor torque limits and spring. Assign a new or modified instance to apply it to a running constraint.</summary>
        public ConstraintMotorSettings Motor
        {
            get => motor;
            set
            {
                motor = value ?? new ConstraintMotorSettings();
                if (NativeAs<HingeConstraint>() is { } c) c.MotorSettings = motor.ToNative();
            }
        }

        /// <summary>
        /// Maximum friction torque in newton metres applied around the hinge axis while the motor is off. Negative
        /// values become 0.
        /// </summary>
        public float MaxFrictionTorque
        {
            get => maxFrictionTorque;
            set
            {
                maxFrictionTorque = Mathf.Max(0f, value);
                if (NativeAs<HingeConstraint>() is { } c) c.MaxFrictionTorque = maxFrictionTorque;
            }
        }

        #endregion

        protected override unsafe Constraint CreateConstraint()
        {
            WorldFrame frame = ComputeWorldFrame();

            using HingeConstraintSettings settings = HingeConstraintSettings.Create();
            ApplyCommonSettings(settings);
            settings.Space = ConstraintSpace.WorldSpace;
            settings.Point1 = ToRVec3(frame.Point1);
            settings.HingeAxis1 = frame.AxisX1;
            settings.NormalAxis1 = frame.AxisY1;
            settings.Point2 = ToRVec3(frame.Point2);
            settings.HingeAxis2 = frame.AxisX2;
            settings.NormalAxis2 = frame.AxisY2;
            GetLimitsRadians(out float min, out float max);
            settings.SetLimits(min, max);
            settings.MaxFrictionTorque = maxFrictionTorque;
            limitsSpring.ApplyTo(settings.GetLimitsSpringSettings());
            motor.ApplyTo(settings.GetMotorSettings());

            return CreateTwoBodyConstraint((b1, b2) => HingeConstraint.Create(b1, b2, settings));
        }

        protected override void OnConstraintCreated()
        {
            base.OnConstraintCreated();
            ApplyMotor(Constraint);
        }

        protected override void ApplyRuntimeSettings()
        {
            base.ApplyRuntimeSettings();

            HingeConstraint c = Constraint;
            ApplyLimits();
            c.LimitsSpringSettings = limitsSpring.ToNative();
            c.MaxFrictionTorque = maxFrictionTorque;
            c.MotorSettings = motor.ToNative();
            ApplyMotor(c);
        }

        private void ApplyMotor(HingeConstraint c)
        {
            c.TargetAngle = math.radians(targetAngle);
            c.TargetAngularVelocity = math.radians(targetAngularVelocity);
            c.MotorState = motorState;
        }

        private void ApplyLimits()
        {
            if (NativeAs<HingeConstraint>() is not { } c)
                return;

            GetLimitsRadians(out float min, out float max);
            c.SetLimits(min, max);
        }

        // Jolt requires min in [-pi, 0] and max in [0, pi]. The range [-pi, pi] means no limits.
        private void GetLimitsRadians(out float min, out float max)
        {
            min = useLimits ? math.radians(Mathf.Clamp(minLimit, -180f, 0f)) : -math.PI;
            max = useLimits ? math.radians(Mathf.Clamp(maxLimit, 0f, 180f)) : math.PI;
        }

        protected override unsafe void GetLastStepImpulses(out float linear, out float angular)
        {
            HingeConstraint c = Constraint;
            linear = math.length(c.GetTotalLambdaPosition());

            float* rotation = stackalloc float[2];
            c.GetTotalLambdaRotation(rotation);
            angular = Length(rotation[0], rotation[1], c.GetTotalLambdaRotationLimits());
        }
    }
}
