using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Couples the rotation of two bodies around their own axes by a gear ratio. Body 1 rotates around
    /// <see cref="TwoBodyPhysicsConstraint.Axis"/> and body 2 around <see cref="ConnectedAxis"/>, each in its own
    /// local space. Usually each gear also has a <see cref="HingePhysicsConstraint"/>. Link them so the solver can
    /// correct drift.
    /// https://jrouwe.github.io/JoltPhysics/class_gear_constraint.html
    /// </summary>
    [AddComponentMenu("Jolt/Constraint/Gear Constraint")]
    [JoltDocs("class_gear_constraint.html")]
    [JoltSource("Physics/Constraints/GearConstraint.h")]
    [JoltWraps("GearConstraint", "GearConstraintSettings")]
    [HideInheritedFields("anchor", "secondaryAxis", "autoConfigureConnectedAnchor", "connectedAnchor")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "GearPhysicsConstraint.html")]
    public class GearPhysicsConstraint : TwoBodyPhysicsConstraint
    {
        [SerializeField, Tooltip("Rotation axis of the connected body's gear, in the connected body's local space.")]
        private Vector3 connectedAxis = Vector3.right;

        [Header("Gear")]
        [SerializeField, HideIf(nameof(ratioOverride)), Min(1), Tooltip("Number of teeth on gear 1, the gear of body 1.")]
        private int numTeethGear1 = 1;

        [SerializeField, HideIf(nameof(ratioOverride)), Min(1), Tooltip("Number of teeth on gear 2, the gear of the connected body.")]
        private int numTeethGear2 = 1;

        [SerializeField, Tooltip("Gear ratio, the rotation of gear 2 per rotation of gear 1. At 0 the ratio comes from the teeth counts.")]
        private float ratioOverride;

        [Header("Hinges (optional)")]
        [SerializeField, Tooltip("Hinge of gear 1. Linking both hinges lets the solver correct drift.")]
        private HingePhysicsConstraint hingeConstraint1;

        [SerializeField, Tooltip("Hinge of gear 2. Linking both hinges lets the solver correct drift.")]
        private HingePhysicsConstraint hingeConstraint2;

        private bool _linked;

        /// <summary>The native gear constraint. Throws if it was not created.</summary>
        public new GearConstraint Constraint => (GearConstraint)base.Constraint;

        /// <summary>Rotation axis of the connected body's gear, in the connected body's local space.</summary>
        public Vector3 ConnectedAxis => connectedAxis;

        // Gear 1, gear 2 and the ratio are per side.
        protected override bool OwnBodyIsJoltBody2 => false;

        /// <summary>Rotation ratio used by the constraint.</summary>
        public float Ratio => ratioOverride != 0f ? ratioOverride : (float)Mathf.Max(1, numTeethGear2) / Mathf.Max(1, numTeethGear1);

        /// <summary>Links the two hinges, which must both exist. This happens automatically when they are assigned.</summary>
        public void SetHinges(HingePhysicsConstraint hinge1, HingePhysicsConstraint hinge2)
        {
            hingeConstraint1 = hinge1;
            hingeConstraint2 = hinge2;
            _linked = false;
            TryLinkHinges();
        }

        protected override Constraint CreateConstraint()
        {
            GetBodyPose(Body, out _, out Quaternion rotation1);
            GetBodyPose(body2, out _, out Quaternion rotation2);

            using GearConstraintSettings settings = GearConstraintSettings.Create();
            ApplyCommonSettings(settings);
            settings.Space = ConstraintSpace.WorldSpace;
            settings.HingeAxis1 = rotation1 * PrimaryAxisLocal;
            settings.HingeAxis2 = rotation2 * (connectedAxis.sqrMagnitude > 1e-12f ? connectedAxis.normalized : Vector3.right);

            if (ratioOverride != 0f)
                settings.SetRatioValue(ratioOverride);
            else
                settings.SetRatio(Mathf.Max(1, numTeethGear1), Mathf.Max(1, numTeethGear2));

            return CreateTwoBodyConstraint((b1, b2) => GearConstraint.Create(b1, b2, settings));
        }

        protected override void OnConstraintCreated()
        {
            base.OnConstraintCreated();
            _linked = false;
            TryLinkHinges();
        }

        protected override void Start()
        {
            base.Start();
            TryLinkHinges();
        }

        protected override void OnPrePhysicsStep()
        {
            base.OnPrePhysicsStep();
            if (!_linked)
                TryLinkHinges();
        }

        private void TryLinkHinges()
        {
            if (_linked || !HasConstraint || !hingeConstraint1 || !hingeConstraint2 || !hingeConstraint1.HasConstraint || !hingeConstraint2.HasConstraint)
                return;

            Constraint.SetConstraints(hingeConstraint1.Constraint, hingeConstraint2.Constraint);
            _linked = true;
        }

        protected override void GetLastStepImpulses(out float linear, out float angular)
        {
            linear = 0f;
            angular = Mathf.Abs(Constraint.GetTotalLambda());
        }
    }
}
