using Unity.Mathematics;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Constrains two bodies so that they can only translate along a single axis, like a prismatic joint.
    /// <see cref="TwoBodyPhysicsConstraint.Axis"/> is the slide axis. Supports translational limits with an optional
    /// spring, friction, and a motor that drives to a target position, a target velocity or both. Distances are in
    /// metres.
    /// https://jrouwe.github.io/JoltPhysics/class_slider_constraint.html
    /// </summary>
    [AddComponentMenu("Jolt/Constraint/Slider Constraint")]
    [JoltDocs("class_slider_constraint.html")]
    [JoltSource("Physics/Constraints/SliderConstraint.h")]
    [JoltWraps("SliderConstraint", "SliderConstraintSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "SliderPhysicsConstraint.html")]
    public class SliderPhysicsConstraint : TwoBodyPhysicsConstraint
    {
        [Header("Limits")]
        [SerializeField, Tooltip("Limit the position along the axis to [minLimit, maxLimit].")]
        private bool useLimits;

        [SerializeField, ShowIf(nameof(useLimits)), Tooltip("Lower limit in metres along the axis, relative to the rest pose. It is never above 0.")]
        private float minLimit = -1f;

        [SerializeField, ShowIf(nameof(useLimits)), Tooltip("Upper limit in metres along the axis, relative to the rest pose. It is never below 0.")]
        private float maxLimit = 1f;

        [SerializeField, ShowIf(nameof(useLimits)), Tooltip("Spring that makes the limits soft. A frequency of 0 gives hard limits.")]
        private ConstraintSpringSettings limitsSpring = new ConstraintSpringSettings();

        [Header("Motor / Friction")]
        [SerializeField, Tooltip("Off turns the motor off. Velocity drives to Target Velocity. Position drives to Target Position with the motor spring. PositionAndVelocity does both.")]
        private MotorState motorState = MotorState.Off;

        [SerializeField, Tooltip("Target position in metres along the axis for a Position motor.")]
        private float targetPosition;

        [SerializeField, Tooltip("Target velocity in metres per second for a Velocity motor.")]
        private float targetVelocity;

        [SerializeField, Tooltip("Force limits of the motor and the spring used to reach the target position.")]
        private ConstraintMotorSettings motor = new ConstraintMotorSettings();

        [SerializeField, Min(0f), Tooltip("Maximum friction force (N) applied along the axis when the motor is off.")]
        private float maxFrictionForce;

        #region Runtime API

        /// <summary>The native slider constraint. Throws if it was not created.</summary>
        public new SliderConstraint Constraint => (SliderConstraint)base.Constraint;

        /// <summary>Current position in metres along the axis, relative to the rest pose, or 0 when not created.</summary>
        public float Position => NativeAs<SliderConstraint>() is { } c ? c.GetCurrentPosition() : 0f;

        /// <summary>
        /// Whether the position along the axis is limited to <see cref="MinLimit"/> and <see cref="MaxLimit"/>.
        /// When off the body slides freely.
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

        /// <summary>
        /// Lower limit in metres along the axis, relative to the rest pose. It is never above 0. Setting it turns
        /// <see cref="UseLimits"/> on.
        /// </summary>
        public float MinLimit
        {
            get => minLimit;
            set => SetLimits(value, maxLimit);
        }

        /// <summary>
        /// Upper limit in metres along the axis, relative to the rest pose. It is never below 0. Setting it turns
        /// <see cref="UseLimits"/> on.
        /// </summary>
        public float MaxLimit
        {
            get => maxLimit;
            set => SetLimits(minLimit, value);
        }

        /// <summary>Sets both limits in metres, with min &lt;= 0 &lt;= max, and turns <see cref="UseLimits"/> on.</summary>
        public void SetLimits(float min, float max)
        {
            minLimit = Mathf.Min(0f, min);
            maxLimit = Mathf.Max(0f, max);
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
                if (NativeAs<SliderConstraint>() is { } c) c.LimitsSpringSettings = limitsSpring.ToNative();
            }
        }

        /// <summary>
        /// What the motor drives. Off turns it off, Velocity drives to <see cref="TargetVelocity"/> and Position
        /// drives to <see cref="TargetPosition"/> with the motor spring. PositionAndVelocity does both.
        /// </summary>
        public MotorState MotorState
        {
            get => motorState;
            set
            {
                motorState = value;
                if (NativeAs<SliderConstraint>() is { } c) c.MotorState = value;
            }
        }

        /// <summary>Target position in metres along the axis for a position motor, relative to the rest pose.</summary>
        public float TargetPosition
        {
            get => targetPosition;
            set
            {
                targetPosition = value;
                if (NativeAs<SliderConstraint>() is { } c) c.TargetPosition = value;
            }
        }

        /// <summary>Target velocity along the axis in metres per second for a velocity motor.</summary>
        public float TargetVelocity
        {
            get => targetVelocity;
            set
            {
                targetVelocity = value;
                if (NativeAs<SliderConstraint>() is { } c) c.TargetVelocity = value;
            }
        }

        /// <summary>
        /// Motor force limits and spring. Assign a new or modified instance to apply it to a running constraint.
        /// </summary>
        public ConstraintMotorSettings Motor
        {
            get => motor;
            set
            {
                motor = value ?? new ConstraintMotorSettings();
                if (NativeAs<SliderConstraint>() is { } c) c.MotorSettings = motor.ToNative();
            }
        }

        /// <summary>
        /// Maximum friction force in newtons along the axis while the motor is off. Negative values become 0.
        /// </summary>
        public float MaxFrictionForce
        {
            get => maxFrictionForce;
            set
            {
                maxFrictionForce = Mathf.Max(0f, value);
                if (NativeAs<SliderConstraint>() is { } c) c.MaxFrictionForce = maxFrictionForce;
            }
        }

        #endregion

        protected override Constraint CreateConstraint()
        {
            WorldFrame frame = ComputeWorldFrame();

            using SliderConstraintSettings settings = SliderConstraintSettings.Create();
            ApplyCommonSettings(settings);
            settings.Space = ConstraintSpace.WorldSpace;
            settings.AutoDetectPoint = false;
            settings.Point1 = ToRVec3(frame.Point1);
            settings.SliderAxis1 = frame.AxisX1;
            settings.NormalAxis1 = frame.AxisY1;
            settings.Point2 = ToRVec3(frame.Point2);
            settings.SliderAxis2 = frame.AxisX2;
            settings.NormalAxis2 = frame.AxisY2;
            GetLimits(out float min, out float max);
            settings.SetLimits(min, max);
            settings.MaxFrictionForce = maxFrictionForce;

            unsafe
            {
                limitsSpring.ApplyTo(settings.GetLimitsSpringSettings());
                motor.ApplyTo(settings.GetMotorSettings());
            }

            return CreateTwoBodyConstraint((b1, b2) => SliderConstraint.Create(b1, b2, settings));
        }

        protected override void OnConstraintCreated()
        {
            base.OnConstraintCreated();
            ApplyMotor(Constraint);
        }

        protected override void ApplyRuntimeSettings()
        {
            base.ApplyRuntimeSettings();

            SliderConstraint c = Constraint;
            ApplyLimits();
            c.LimitsSpringSettings = limitsSpring.ToNative();
            c.MaxFrictionForce = maxFrictionForce;
            c.MotorSettings = motor.ToNative();
            ApplyMotor(c);
        }

        private void ApplyMotor(SliderConstraint c)
        {
            c.TargetPosition = targetPosition;
            c.TargetVelocity = targetVelocity;
            c.MotorState = motorState;
        }

        private void ApplyLimits()
        {
            if (NativeAs<SliderConstraint>() is not { } c)
                return;

            GetLimits(out float min, out float max);
            c.SetLimits(min, max);
        }

        // Jolt requires min <= 0 <= max. Limits of -FLT_MAX and FLT_MAX mean no limits.
        private void GetLimits(out float min, out float max)
        {
            min = useLimits ? Mathf.Min(0f, minLimit) : -float.MaxValue;
            max = useLimits ? Mathf.Max(0f, maxLimit) : float.MaxValue;
        }

        protected override unsafe void GetLastStepImpulses(out float linear, out float angular)
        {
            SliderConstraint c = Constraint;

            float* position = stackalloc float[2];
            c.GetTotalLambdaPosition(position);
            linear = Length(position[0], position[1], c.GetTotalLambdaPositionLimits());
            angular = math.length(c.GetTotalLambdaRotation());
        }
    }
}
