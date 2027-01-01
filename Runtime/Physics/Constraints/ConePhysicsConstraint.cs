using Unity.Mathematics;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Keeps the anchor points together and limits the angle between the twist axes of the two bodies to a cone.
    /// The twist axis is <see cref="TwoBodyPhysicsConstraint.Axis"/>. Twisting around the axis is free.
    /// https://jrouwe.github.io/JoltPhysics/class_cone_constraint.html
    /// </summary>
    [AddComponentMenu("Jolt/Constraint/Cone Constraint")]
    [JoltDocs("class_cone_constraint.html")]
    [JoltSource("Physics/Constraints/ConeConstraint.h")]
    [JoltWraps("ConeConstraint", "ConeConstraintSettings")]
    [HideInheritedFields("secondaryAxis")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "ConePhysicsConstraint.html")]
    public class ConePhysicsConstraint : TwoBodyPhysicsConstraint
    {
        [Header("Limits")]
        [SerializeField, Range(0f, 180f), Tooltip("Half angle of the cone in degrees. This is the largest angle allowed between the two twist axes.")]
        private float halfConeAngle = 45f;

        /// <summary>The native cone constraint. Throws if it was not created.</summary>
        public new ConeConstraint Constraint => (ConeConstraint)base.Constraint;

        /// <summary>Half angle of the cone in degrees.</summary>
        public float HalfConeAngle
        {
            get => halfConeAngle;
            set
            {
                halfConeAngle = Mathf.Clamp(value, 0f, 180f);
                if (NativeAs<ConeConstraint>() is { } c) c.SetHalfConeAngle(math.radians(halfConeAngle));
            }
        }

        protected override Constraint CreateConstraint()
        {
            WorldFrame frame = ComputeWorldFrame();

            using ConeConstraintSettings settings = ConeConstraintSettings.Create();
            ApplyCommonSettings(settings);
            settings.Space = ConstraintSpace.WorldSpace;
            settings.Point1 = ToRVec3(frame.Point1);
            settings.TwistAxis1 = frame.AxisX1;
            settings.Point2 = ToRVec3(frame.Point2);
            settings.TwistAxis2 = frame.AxisX2;
            settings.HalfConeAngle = math.radians(halfConeAngle);

            return CreateTwoBodyConstraint((b1, b2) => ConeConstraint.Create(b1, b2, settings));
        }

        protected override void ApplyRuntimeSettings()
        {
            base.ApplyRuntimeSettings();
            Constraint.SetHalfConeAngle(math.radians(halfConeAngle));
        }

        protected override void GetLastStepImpulses(out float linear, out float angular)
        {
            ConeConstraint c = Constraint;
            linear = math.length(c.GetTotalLambdaPosition());
            angular = Mathf.Abs(c.GetTotalLambdaRotation());
        }
    }
}
