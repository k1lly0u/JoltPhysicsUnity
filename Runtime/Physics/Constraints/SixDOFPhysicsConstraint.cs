using System;
using Unity.Mathematics;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Generic six degree of freedom constraint, like Unity's ConfigurableJoint. The X axis of the frame is
    /// <see cref="TwoBodyPhysicsConstraint.Axis"/>, its Y axis is <see cref="TwoBodyPhysicsConstraint.SecondaryAxis"/>
    /// and its Z axis is X × Y. Each translation and rotation axis is Free, Limited or Locked, with its own friction and
    /// motor. Translation axes also have a limit spring. Translation is in metres, rotation in degrees.
    /// https://jrouwe.github.io/JoltPhysics/class_six_d_o_f_constraint.html
    /// </summary>
    [AddComponentMenu("Jolt/Constraint/Six DOF Constraint")]
    [JoltDocs("class_six_d_o_f_constraint.html")]
    [JoltSource("Physics/Constraints/SixDOFConstraint.h")]
    [JoltWraps("SixDOFConstraint", "SixDOFConstraintSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "SixDOFPhysicsConstraint.html")]
    public class SixDOFPhysicsConstraint : TwoBodyPhysicsConstraint
    {
        [Header("Swing")]
        [SerializeField, Tooltip("With Cone the rotation Y and Z limits form a symmetric cone and only the max is used. With Pyramid, Y and Z are limited independently.")]
        private SwingType swingType = SwingType.Cone;

        [Header("Axes")]
        [SerializeField] private SixDOFAxisSettings translationX = new SixDOFAxisSettings();
        [SerializeField] private SixDOFAxisSettings translationY = new SixDOFAxisSettings();
        [SerializeField] private SixDOFAxisSettings translationZ = new SixDOFAxisSettings();
        [SerializeField] private SixDOFAxisSettings rotationX = new SixDOFAxisSettings();
        [SerializeField] private SixDOFAxisSettings rotationY = new SixDOFAxisSettings();
        [SerializeField] private SixDOFAxisSettings rotationZ = new SixDOFAxisSettings();

        [Header("Motor Targets")]
        [SerializeField, Tooltip("Target position (m) of the body in the connected body's constraint space, for translation Position motors.")]
        private Vector3 targetPosition;

        [SerializeField, Tooltip("Target velocity (m/s) in the connected body's constraint space, for translation Velocity motors.")]
        private Vector3 targetVelocity;

        [SerializeField, Tooltip("Target rotation of the body relative to the connected body in constraint space, as Euler angles in degrees, for rotation Position motors.")]
        private Vector3 targetRotation;

        [SerializeField, Tooltip("Target angular velocity in degrees per second in the body's constraint space, for rotation Velocity motors.")]
        private Vector3 targetAngularVelocity;

        #region Runtime API

        /// <summary>The native six-DOF constraint. Throws if it was not created.</summary>
        public new SixDOFConstraint Constraint => (SixDOFConstraint)base.Constraint;

        /// <summary>
        /// How the rotation Y and Z limits combine. Cone makes a symmetric cone that only uses the max limit, and
        /// Pyramid limits Y and Z independently. Set in the Inspector before the constraint is created.
        /// </summary>
        public SwingType SwingType => swingType;

        /// <summary>
        /// The settings object of an axis. Changes to it reach a running constraint after <see cref="ApplyAxisSettings"/>.
        /// The setters below apply their change right away.
        /// </summary>
        public SixDOFAxisSettings GetAxisSettings(SixDOFAxis axis)
        {
            switch (axis)
            {
                case SixDOFAxis.TranslationX: return translationX ??= new SixDOFAxisSettings();
                case SixDOFAxis.TranslationY: return translationY ??= new SixDOFAxisSettings();
                case SixDOFAxis.TranslationZ: return translationZ ??= new SixDOFAxisSettings();
                case SixDOFAxis.RotationX: return rotationX ??= new SixDOFAxisSettings();
                case SixDOFAxis.RotationY: return rotationY ??= new SixDOFAxisSettings();
                case SixDOFAxis.RotationZ: return rotationZ ??= new SixDOFAxisSettings();
                default: throw new ArgumentOutOfRangeException(nameof(axis));
            }
        }

        /// <summary>Whether an axis is free, limited or locked.</summary>
        public SixDOFAxisMode GetAxisMode(SixDOFAxis axis) => GetAxisSettings(axis).mode;

        /// <summary>
        /// Makes an axis free, limited or locked, and applies the limits to a running constraint at once. Like
        /// setting ConfigurableJoint.xMotion.
        /// </summary>
        public void SetAxisMode(SixDOFAxis axis, SixDOFAxisMode mode)
        {
            GetAxisSettings(axis).mode = mode;
            ApplyLimits();
        }

        /// <summary>Limits an axis to [min, max] in m or degrees and sets its mode to Limited.</summary>
        public void SetLimits(SixDOFAxis axis, float min, float max)
        {
            SixDOFAxisSettings a = GetAxisSettings(axis);
            a.mode = SixDOFAxisMode.Limited;
            a.min = Mathf.Min(min, max);
            a.max = Mathf.Max(min, max);
            ApplyLimits();
        }

        /// <summary>The motor state of an axis.</summary>
        public MotorState GetMotorState(SixDOFAxis axis) => GetAxisSettings(axis).motorState;

        /// <summary>Turns the motor of an axis off, or makes it drive to a velocity, a position or both. Applies at once.</summary>
        public void SetMotorState(SixDOFAxis axis, MotorState state)
        {
            GetAxisSettings(axis).motorState = state;
            if (NativeAs<SixDOFConstraint>() is { } c) c.SetMotorState((uint)axis, state);
        }

        /// <summary>
        /// Sets the force or torque limits and spring of an axis' motor. Null uses default settings. Applies at once.
        /// </summary>
        public void SetMotorSettings(SixDOFAxis axis, ConstraintMotorSettings motor)
        {
            SixDOFAxisSettings a = GetAxisSettings(axis);
            a.motor = motor ?? new ConstraintMotorSettings();

            if (NativeAs<SixDOFConstraint>() is { } c) c.SetMotorSettings((uint)axis, a.motor.ToNative());
        }

        /// <summary>
        /// Sets the friction of an axis while its motor is off. A force in newtons for translation, or a torque in
        /// newton metres for rotation. Negative values become 0. Applies at once.
        /// </summary>
        public void SetMaxFriction(SixDOFAxis axis, float maxFriction)
        {
            SixDOFAxisSettings a = GetAxisSettings(axis);
            a.maxFriction = Mathf.Max(0f, maxFriction);

            if (NativeAs<SixDOFConstraint>() is { } c) c.SetMaxFriction((uint)axis, a.maxFriction);
        }

        /// <summary>Spring for the limits of a translation axis. Jolt has no rotation limit springs.</summary>
        public void SetLimitsSpring(SixDOFAxis axis, ConstraintSpringSettings spring)
        {
            if (axis > SixDOFAxis.TranslationZ)
                throw new ArgumentException("Limit springs exist for translation axes only.", nameof(axis));

            SixDOFAxisSettings a = GetAxisSettings(axis);
            a.limitsSpring = spring ?? new ConstraintSpringSettings();

            if (NativeAs<SixDOFConstraint>() is { } c) c.SetLimitsSpringSettings((uint)axis, a.limitsSpring.ToNative());
        }

        /// <summary>Pushes everything in <see cref="GetAxisSettings"/> for one axis to the running constraint.</summary>
        public void ApplyAxisSettings(SixDOFAxis axis)
        {
            if (NativeAs<SixDOFConstraint>() is not { } c)
                return;

            ApplyLimits();
            ApplyAxis(c, (uint)axis, GetAxisSettings(axis));
        }

        /// <summary>Target position (m) in the connected body's constraint space.</summary>
        public Vector3 TargetPosition
        {
            get => targetPosition;
            set
            {
                targetPosition = value;
                if (NativeAs<SixDOFConstraint>() is { } c) c.TargetPositionCS = value;
            }
        }

        /// <summary>Target velocity (m/s) in the connected body's constraint space.</summary>
        public Vector3 TargetVelocity
        {
            get => targetVelocity;
            set
            {
                targetVelocity = value;
                if (NativeAs<SixDOFConstraint>() is { } c) c.TargetVelocityCS = value;
            }
        }

        /// <summary>Target rotation in constraint space.</summary>
        public Quaternion TargetRotation
        {
            get => Quaternion.Euler(targetRotation);
            set
            {
                targetRotation = value.eulerAngles;
                if (NativeAs<SixDOFConstraint>() is { } c) c.TargetOrientationCS = value;
            }
        }

        /// <summary>Target angular velocity in degrees per second, in the body's constraint space.</summary>
        public Vector3 TargetAngularVelocity
        {
            get => targetAngularVelocity;
            set
            {
                targetAngularVelocity = value;
                if (NativeAs<SixDOFConstraint>() is { } c) c.TargetAngularVelocityCS = math.radians((float3)value);
            }
        }

        /// <summary>Rotation of the body relative to the connected body in constraint space, or identity when not created.</summary>
        public Quaternion CurrentRotation => NativeAs<SixDOFConstraint>() is { } c ? (Quaternion)c.GetRotationInConstraintSpace() : Quaternion.identity;

        /// <summary>Position in m of the body's attachment point relative to the connected body's, in constraint space. Zero when not created.</summary>
        public Vector3 CurrentTranslation
        {
            get
            {
                if (NativeAs<SixDOFConstraint>() is not { } c)
                    return Vector3.zero;

                GetWorldAttachmentPoints(out Vector3 own, out Vector3 connected);
                Quaternion constraintToBody1 = new quaternion(new float3x3(c.GetConstraintToBody1Matrix()));
                GetBodyPose(JoltBody1, out _, out Quaternion body1Rotation);
                return Quaternion.Inverse(body1Rotation * constraintToBody1) * (own - connected);
            }
        }

        #endregion

        protected override Constraint CreateConstraint()
        {
            WorldFrame frame = ComputeWorldFrame();

            using SixDOFConstraintSettings settings = SixDOFConstraintSettings.Create();
            ApplyCommonSettings(settings);
            settings.Space = ConstraintSpace.WorldSpace;
            settings.Position1 = ToRVec3(frame.Point1);
            settings.AxisX1 = frame.AxisX1;
            settings.AxisY1 = frame.AxisY1;
            settings.Position2 = ToRVec3(frame.Point2);
            settings.AxisX2 = frame.AxisX2;
            settings.AxisY2 = frame.AxisY2;
            settings.SwingType = swingType;

            for (uint i = 0; i < 6; i++)
            {
                SixDOFAxisSettings a = GetAxisSettings((SixDOFAxis)i);
                switch (a.mode)
                {
                    case SixDOFAxisMode.Free:
                        settings.MakeFreeAxis(i);
                        break;
                    case SixDOFAxisMode.Locked:
                        settings.MakeFixedAxis(i);
                        break;
                    default:
                        GetLimitedRange(i, a, out float min, out float max);
                        settings.SetLimitedAxis(i, min, max);
                        break;
                }

                settings.SetMaxFriction(i, Mathf.Max(0f, a.maxFriction));
                settings.SetMotorSettings(i, a.motor.ToNative());

                if (i < 3)
                    settings.SetLimitsSpringSettings(i, a.limitsSpring.ToNative());
            }

            return CreateTwoBodyConstraint((b1, b2) => SixDOFConstraint.Create(b1, b2, settings));
        }

        protected override void OnConstraintCreated()
        {
            base.OnConstraintCreated();
            ApplyMotors(Constraint);
        }

        protected override void ApplyRuntimeSettings()
        {
            base.ApplyRuntimeSettings();

            SixDOFConstraint c = Constraint;
            ApplyLimits();
            for (uint i = 0; i < 6; i++)
                ApplyAxis(c, i, GetAxisSettings((SixDOFAxis)i));
            ApplyMotors(c);
        }

        private static void ApplyAxis(SixDOFConstraint c, uint i, SixDOFAxisSettings a)
        {
            c.SetMaxFriction(i, Mathf.Max(0f, a.maxFriction));
            c.SetMotorSettings(i, a.motor.ToNative());

            if (i < 3)
                c.SetLimitsSpringSettings(i, a.limitsSpring.ToNative());

            c.SetMotorState(i, a.motorState);
        }

        private void ApplyMotors(SixDOFConstraint c)
        {
            c.TargetPositionCS = targetPosition;
            c.TargetVelocityCS = targetVelocity;
            c.TargetOrientationCS = Quaternion.Euler(targetRotation);
            c.TargetAngularVelocityCS = math.radians((float3)targetAngularVelocity);

            for (uint i = 0; i < 6; i++)
                c.SetMotorState(i, GetAxisSettings((SixDOFAxis)i).motorState);
        }

        private void ApplyLimits()
        {
            if (NativeAs<SixDOFConstraint>() is not { } c)
                return;

            float3 translationMin = default, translationMax = default, rotationMin = default, rotationMax = default;
            for (uint i = 0; i < 6; i++)
            {
                GetRuntimeRange(i, GetAxisSettings((SixDOFAxis)i), out float min, out float max);
                if (i < 3)
                {
                    translationMin[(int)i] = min;
                    translationMax[(int)i] = max;
                }
                else
                {
                    rotationMin[(int)i - 3] = min;
                    rotationMax[(int)i - 3] = max;
                }
            }

            c.SetTranslationLimits(translationMin, translationMax);
            c.SetRotationLimits(rotationMin, rotationMax);
        }

        // Jolt treats min >= max as locked. A translation range of [-FLT_MAX, FLT_MAX] or a rotation range of [-pi, pi]
        // is free.
        private static void GetRuntimeRange(uint axis, SixDOFAxisSettings a, out float min, out float max)
        {
            bool rotation = axis >= 3;
            switch (a.mode)
            {
                case SixDOFAxisMode.Free:
                    min = rotation ? -math.PI : -float.MaxValue;
                    max = rotation ? math.PI : float.MaxValue;
                    break;
                case SixDOFAxisMode.Locked:
                    min = max = 0f;
                    break;
                default:
                    GetLimitedRange(axis, a, out min, out max);
                    break;
            }
        }

        private static void GetLimitedRange(uint axis, SixDOFAxisSettings a, out float min, out float max)
        {
            float scale = axis >= 3 ? Mathf.Deg2Rad : 1f;
            min = Mathf.Min(a.min, a.max) * scale;
            max = Mathf.Max(a.min, a.max) * scale;
        }

        protected override void GetLastStepImpulses(out float linear, out float angular)
        {
            SixDOFConstraint c = Constraint;
            linear = math.length(c.GetTotalLambdaPosition());
            angular = math.length(c.GetTotalLambdaRotation());
        }
    }
}
