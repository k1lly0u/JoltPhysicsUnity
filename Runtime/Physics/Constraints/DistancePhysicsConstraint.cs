using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Keeps the anchor on body 1 and the connected anchor on body 2, or a world point, within a distance range.
    /// The limits can be soft, like a spring in Unity's SpringJoint. Set the minimum equal to the maximum for a rigid
    /// rod. A minimum of 0 makes a rope. Negative values use the distance at creation.
    /// https://jrouwe.github.io/JoltPhysics/class_distance_constraint.html
    /// </summary>
    [AddComponentMenu("Jolt/Constraint/Distance Constraint")]
    [JoltDocs("class_distance_constraint.html")]
    [JoltSource("Physics/Constraints/DistanceConstraint.h")]
    [JoltWraps("DistanceConstraint", "DistanceConstraintSettings")]
    [HideInheritedFields("axis", "secondaryAxis", "autoConfigureConnectedAnchor")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "DistancePhysicsConstraint.html")]
    public class DistancePhysicsConstraint : TwoBodyPhysicsConstraint
    {
        [Header("Limits")]
        [SerializeField, Tooltip("Minimum distance between the two anchors (m). A negative value uses the distance at creation.")]
        private float minDistance = -1.0f;

        [SerializeField, Tooltip("Maximum distance between the two anchors (m). A negative value uses the distance at creation.")]
        private float maxDistance = -1.0f;

        [Header("Spring")]
        [SerializeField, Tooltip("Spring used when the distance is outside its limits. A frequency of 0 gives hard limits.")]
        private ConstraintSpringSettings limitsSpring = new ConstraintSpringSettings();

        /// <summary>
        /// Creates the component with automatic connected anchor turned off. The two anchors are apart by design, so
        /// the connected anchor is set by hand and defaults to the origin of body 2.
        /// </summary>
        public DistancePhysicsConstraint()
        {
            autoConfigureConnectedAnchor = false;
        }

        protected override bool SupportsAutoConfigure => false;

        #region Runtime API

        /// <summary>The native distance constraint. Throws if it was not created.</summary>
        public new DistanceConstraint Constraint => (DistanceConstraint)base.Constraint;

        /// <summary>Current distance between the two attachment points (m).</summary>
        public float CurrentDistance
        {
            get
            {
                GetWorldAttachmentPoints(out Vector3 p1, out Vector3 p2);
                return Vector3.Distance(p1, p2);
            }
        }

        /// <summary>Minimum distance (m). While running this is the resolved value, which is never negative.</summary>
        public float MinDistance
        {
            get => NativeAs<DistanceConstraint>() is { } c ? c.GetMinDistance() : minDistance;
            set => SetDistance(value, MaxDistance);
        }

        /// <summary>Maximum distance (m). While running this is the resolved value, which is never negative.</summary>
        public float MaxDistance
        {
            get => NativeAs<DistanceConstraint>() is { } c ? c.GetMaxDistance() : maxDistance;
            set => SetDistance(MinDistance, value);
        }

        /// <summary>Sets the distance range (m).</summary>
        public void SetDistance(float min, float max)
        {
            minDistance = min;
            maxDistance = max;

            if (NativeAs<DistanceConstraint>() is { } c && min >= 0f && max >= 0f)
                c.SetDistance(Mathf.Min(min, max), Mathf.Max(min, max));
        }

        /// <summary>
        /// Spring used when the distance is outside its limits. A frequency of 0 gives hard limits. Assign a new or
        /// modified instance to apply it to a running constraint. Null is replaced by a default spring.
        /// </summary>
        public ConstraintSpringSettings LimitsSpring
        {
            get => limitsSpring;
            set
            {
                limitsSpring = value ?? new ConstraintSpringSettings();
                if (NativeAs<DistanceConstraint>() is { } c) c.LimitsSpringSettings = limitsSpring.ToNative();
            }
        }

        #endregion

        protected override unsafe Constraint CreateConstraint()
        {
            WorldFrame frame = ComputeWorldFrame();

            using DistanceConstraintSettings settings = DistanceConstraintSettings.Create();
            ApplyCommonSettings(settings);
            settings.Space = ConstraintSpace.WorldSpace;
            settings.Point1 = ToRVec3(frame.Point1);
            settings.Point2 = ToRVec3(frame.Point2);
            settings.MinDistance = minDistance;
            settings.MaxDistance = maxDistance;
            limitsSpring.ApplyTo(settings.GetLimitsSpringSettings());

            return CreateTwoBodyConstraint((b1, b2) => DistanceConstraint.Create(b1, b2, settings));
        }

        protected override void ApplyRuntimeSettings()
        {
            base.ApplyRuntimeSettings();

            DistanceConstraint c = Constraint;
            if (minDistance >= 0f && maxDistance >= 0f)
                c.SetDistance(Mathf.Min(minDistance, maxDistance), Mathf.Max(minDistance, maxDistance));

            c.LimitsSpringSettings = limitsSpring.ToNative();
        }

        protected override void GetLastStepImpulses(out float linear, out float angular)
        {
            linear = Mathf.Abs(Constraint.GetTotalLambdaPosition());
            angular = 0f;
        }
    }
}
