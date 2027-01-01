using Unity.Mathematics;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Constrains two bodies so that two points, one on each body, coincide. This is a ball and socket joint that
    /// allows free rotation around the anchor.
    /// https://jrouwe.github.io/JoltPhysics/class_point_constraint.html
    /// </summary>
    [AddComponentMenu("Jolt/Constraint/Point Constraint")]
    [JoltDocs("class_point_constraint.html")]
    [JoltSource("Physics/Constraints/PointConstraint.h")]
    [JoltWraps("PointConstraint", "PointConstraintSettings")]
    [HideInheritedFields("axis", "secondaryAxis")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "PointPhysicsConstraint.html")]
    public class PointPhysicsConstraint : TwoBodyPhysicsConstraint
    {
        /// <summary>The native point constraint. Throws if it was not created.</summary>
        public new PointConstraint Constraint => (PointConstraint)base.Constraint;

        protected override Constraint CreateConstraint()
        {
            WorldFrame frame = ComputeWorldFrame();

            using PointConstraintSettings settings = PointConstraintSettings.Create();
            ApplyCommonSettings(settings);
            settings.Space = ConstraintSpace.WorldSpace;
            settings.Point1 = ToRVec3(frame.Point1);
            settings.Point2 = ToRVec3(frame.Point2);

            return CreateTwoBodyConstraint((b1, b2) => PointConstraint.Create(b1, b2, settings));
        }

        protected override void GetLastStepImpulses(out float linear, out float angular)
        {
            linear = math.length(Constraint.GetTotalLambdaPosition());
            angular = 0f;
        }
    }
}
