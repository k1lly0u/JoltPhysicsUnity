using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Models a pulley. A cable runs from the anchor on body 1 over fixed point 1, then over fixed point 2 to the
    /// connected anchor on body 2, so that length1 + ratio * length2 stays within [min length, max length].
    /// The fixed points are in world space.
    /// https://jrouwe.github.io/JoltPhysics/class_pulley_constraint.html
    /// </summary>
    [AddComponentMenu("Jolt/Constraint/Pulley Constraint")]
    [JoltDocs("class_pulley_constraint.html")]
    [JoltSource("Physics/Constraints/PulleyConstraint.h")]
    [JoltWraps("PulleyConstraint", "PulleyConstraintSettings")]
    [HideInheritedFields("axis", "secondaryAxis", "autoConfigureConnectedAnchor")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "PulleyPhysicsConstraint.html")]
    public class PulleyPhysicsConstraint : TwoBodyPhysicsConstraint
    {
        [Header("Pulley")]
        [SerializeField, Tooltip("World position of the pulley wheel the cable from body 1 runs over.")]
        private Vector3 fixedPoint1 = new Vector3(0f, 2f, 0f);

        [SerializeField, Tooltip("World position of the pulley wheel the cable from body 2 runs over.")]
        private Vector3 fixedPoint2 = new Vector3(1f, 2f, 0f);

        [Header("Cable")]
        [SerializeField, Min(0.0001f), Tooltip("Ratio between the two cable segments. The constrained length is length1 + ratio * length2.")]
        private float ratio = 1.0f;

        [SerializeField, Tooltip("Minimum total cable length (m). A negative value uses the length at creation.")]
        private float minLength;

        [SerializeField, Tooltip("Maximum total cable length (m). A negative value uses the length at creation.")]
        private float maxLength = -1.0f;

        /// <summary>
        /// Creates the component with automatic connected anchor turned off. The cable ends are apart by design, so
        /// the connected anchor is set by hand and defaults to the origin of body 2.
        /// </summary>
        public PulleyPhysicsConstraint()
        {
            autoConfigureConnectedAnchor = false;
        }

        protected override bool SupportsAutoConfigure => false;

        // Fixed points 1 and 2 and the ratio are per side.
        protected override bool OwnBodyIsJoltBody2 => false;

        #region Runtime API

        /// <summary>The native pulley constraint. Throws if it was not created.</summary>
        public new PulleyConstraint Constraint => (PulleyConstraint)base.Constraint;

        /// <summary>World position of the pulley wheel the cable from body 1 runs over.</summary>
        public Vector3 FixedPoint1 => fixedPoint1;

        /// <summary>World position of the pulley wheel the cable from body 2 runs over.</summary>
        public Vector3 FixedPoint2 => fixedPoint2;

        /// <summary>Ratio between the two cable segments. The constrained length is length1 + ratio * length2.</summary>
        public float Ratio => ratio;

        /// <summary>Current length1 + ratio * length2 (m).</summary>
        public float CurrentLength => NativeAs<PulleyConstraint>() is { } c ? c.GetCurrentLength() : 0f;

        /// <summary>Minimum length (m). While running this is the resolved value.</summary>
        public float MinLength
        {
            get => NativeAs<PulleyConstraint>() is { } c ? c.GetMinLength() : minLength;
            set => SetLength(value, MaxLength);
        }

        /// <summary>Maximum length (m). While running this is the resolved value.</summary>
        public float MaxLength
        {
            get => NativeAs<PulleyConstraint>() is { } c ? c.GetMaxLength() : maxLength;
            set => SetLength(MinLength, value);
        }

        /// <summary>
        /// Sets the range of the total cable length in metres. A running constraint only picks it up when both values
        /// are 0 or more. Negative values use the length at creation the next time the constraint is created.
        /// </summary>
        public void SetLength(float min, float max)
        {
            minLength = min;
            maxLength = max;

            if (NativeAs<PulleyConstraint>() is { } c && min >= 0f && max >= 0f)
                c.SetLength(Mathf.Min(min, max), Mathf.Max(min, max));
        }

        #endregion

        protected override Constraint CreateConstraint()
        {
            WorldFrame frame = ComputeWorldFrame();

            using PulleyConstraintSettings settings = PulleyConstraintSettings.Create();
            ApplyCommonSettings(settings);
            settings.Space = ConstraintSpace.WorldSpace;
            settings.BodyPoint1 = ToRVec3(frame.Point1);
            settings.FixedPoint1 = ToRVec3(fixedPoint1);
            settings.BodyPoint2 = ToRVec3(frame.Point2);
            settings.FixedPoint2 = ToRVec3(fixedPoint2);
            settings.Ratio = Mathf.Max(0.0001f, ratio);
            settings.MinLength = minLength;
            settings.MaxLength = maxLength;

            return CreateTwoBodyConstraint((b1, b2) => PulleyConstraint.Create(b1, b2, settings));
        }

        protected override void ApplyRuntimeSettings()
        {
            base.ApplyRuntimeSettings();

            if (minLength >= 0f && maxLength >= 0f)
                Constraint.SetLength(Mathf.Min(minLength, maxLength), Mathf.Max(minLength, maxLength));
        }

        protected override void GetLastStepImpulses(out float linear, out float angular)
        {
            linear = Mathf.Abs(Constraint.GetTotalLambdaPosition());
            angular = 0f;
        }
    }
}
