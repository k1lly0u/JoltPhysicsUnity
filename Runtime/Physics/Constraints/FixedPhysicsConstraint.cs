using Unity.Mathematics;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Locks two bodies together so they cannot translate or rotate relative to each other, like Unity's FixedJoint.
    /// The relative pose at creation is kept.
    /// https://jrouwe.github.io/JoltPhysics/class_fixed_constraint.html
    /// </summary>
    [AddComponentMenu("Jolt/Constraint/Fixed Constraint")]
    [JoltDocs("class_fixed_constraint.html")]
    [JoltSource("Physics/Constraints/FixedConstraint.h")]
    [JoltWraps("FixedConstraint", "FixedConstraintSettings")]
    [HideInheritedFields("axis", "secondaryAxis")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "FixedPhysicsConstraint.html")]
    public class FixedPhysicsConstraint : TwoBodyPhysicsConstraint
    {
        /// <summary>The native fixed constraint. Throws if it was not created.</summary>
        public new FixedConstraint Constraint => (FixedConstraint)base.Constraint;

        protected override Constraint CreateConstraint()
        {
            WorldFrame frame = ComputeWorldFrame();

            using FixedConstraintSettings settings = FixedConstraintSettings.Create();
            ApplyCommonSettings(settings);
            settings.Space = ConstraintSpace.WorldSpace;
            settings.AutoDetectPoint = false;
            settings.Point1 = ToRVec3(frame.Point1);
            settings.AxisX1 = frame.AxisX1;
            settings.AxisY1 = frame.AxisY1;
            settings.Point2 = ToRVec3(frame.Point2);
            settings.AxisX2 = frame.AxisX2;
            settings.AxisY2 = frame.AxisY2;

            return CreateTwoBodyConstraint((b1, b2) => FixedConstraint.Create(b1, b2, settings));
        }

        protected override void GetLastStepImpulses(out float linear, out float angular)
        {
            FixedConstraint c = Constraint;
            linear = math.length(c.GetTotalLambdaPosition());
            angular = math.length(c.GetTotalLambdaRotation());
        }
    }
}
