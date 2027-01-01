using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Couples a rotating pinion to a translating rack. The pinion is body 1 and rotates around
    /// <see cref="TwoBodyPhysicsConstraint.Axis"/> in its local space. The rack is the connected body and moves along
    /// <see cref="ConnectedAxis"/> in its local space. Usually the pinion has a <see cref="HingePhysicsConstraint"/> and
    /// the rack a <see cref="SliderPhysicsConstraint"/>. Link them so the solver can correct drift.
    /// https://jrouwe.github.io/JoltPhysics/class_rack_and_pinion_constraint.html
    /// </summary>
    [AddComponentMenu("Jolt/Constraint/Rack and Pinion Constraint")]
    [JoltDocs("class_rack_and_pinion_constraint.html")]
    [JoltSource("Physics/Constraints/RackAndPinionConstraint.h")]
    [JoltWraps("RackAndPinionConstraint", "RackAndPinionConstraintSettings")]
    [HideInheritedFields("anchor", "secondaryAxis", "autoConfigureConnectedAnchor", "connectedAnchor")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "RackAndPinionPhysicsConstraint.html")]
    public class RackAndPinionPhysicsConstraint : TwoBodyPhysicsConstraint
    {
        [SerializeField, Tooltip("Translation axis of the rack, in the connected body's local space.")]
        private Vector3 connectedAxis = Vector3.right;

        [Header("Ratio")]
        [SerializeField, HideIf(nameof(ratioOverride)), Min(1), Tooltip("Number of teeth on the rack.")]
        private int numTeethRack = 1;

        [SerializeField, HideIf(nameof(ratioOverride)), Min(1), Tooltip("Number of teeth on the pinion.")]
        private int numTeethPinion = 1;

        [SerializeField, HideIf(nameof(ratioOverride)), Min(0.0001f), Tooltip("Length of the rack (m).")]
        private float rackLength = 1f;

        [SerializeField, Tooltip("Pinion rotation per metre of rack travel, in radians per metre. Pinion rotation is ratio * rack translation. At 0 the ratio comes from the teeth counts and rack length.")]
        private float ratioOverride;

        [Header("Hinge / Slider (optional)")]
        [SerializeField, Tooltip("Hinge of the pinion. Linking it and the rack's slider lets the solver correct drift.")]
        private HingePhysicsConstraint pinionHingeConstraint;

        [SerializeField, Tooltip("Slider of the rack. Linking it and the pinion's hinge lets the solver correct drift.")]
        private SliderPhysicsConstraint rackSliderConstraint;

        private bool _linked;

        /// <summary>The native rack-and-pinion constraint. Throws if it was not created.</summary>
        public new RackAndPinionConstraint Constraint => (RackAndPinionConstraint)base.Constraint;

        /// <summary>Translation axis of the rack, in the connected body's local space.</summary>
        public Vector3 ConnectedAxis => connectedAxis;

        // Jolt's body 1 is the pinion, body 2 the rack.
        protected override bool OwnBodyIsJoltBody2 => false;

        /// <summary>Links the pinion's hinge and the rack's slider, which must both exist. This happens automatically when they are assigned.</summary>
        public void SetConstraints(HingePhysicsConstraint pinionHinge, SliderPhysicsConstraint rackSlider)
        {
            pinionHingeConstraint = pinionHinge;
            rackSliderConstraint = rackSlider;
            _linked = false;
            TryLink();
        }

        protected override Constraint CreateConstraint()
        {
            GetBodyPose(Body, out _, out Quaternion rotation1);
            GetBodyPose(body2, out _, out Quaternion rotation2);

            using RackAndPinionConstraintSettings settings = RackAndPinionConstraintSettings.Create();
            ApplyCommonSettings(settings);
            settings.Space = ConstraintSpace.WorldSpace;
            settings.HingeAxis = rotation1 * PrimaryAxisLocal;
            settings.SliderAxis = rotation2 * (connectedAxis.sqrMagnitude > 1e-12f ? connectedAxis.normalized : Vector3.right);

            if (ratioOverride != 0f)
                settings.SetRatioValue(ratioOverride);
            else
                settings.SetRatio(Mathf.Max(1, numTeethRack), Mathf.Max(0.0001f, rackLength), Mathf.Max(1, numTeethPinion));

            return CreateTwoBodyConstraint((b1, b2) => RackAndPinionConstraint.Create(b1, b2, settings));
        }

        protected override void OnConstraintCreated()
        {
            base.OnConstraintCreated();
            _linked = false;
            TryLink();
        }

        protected override void Start()
        {
            base.Start();
            TryLink();
        }

        protected override void OnPrePhysicsStep()
        {
            base.OnPrePhysicsStep();
            if (!_linked)
                TryLink();
        }

        private void TryLink()
        {
            if (_linked || !HasConstraint || !pinionHingeConstraint || !rackSliderConstraint || !pinionHingeConstraint.HasConstraint || !rackSliderConstraint.HasConstraint)
                return;

            Constraint.SetConstraints(pinionHingeConstraint.Constraint, rackSliderConstraint.Constraint);
            _linked = true;
        }

        protected override void GetLastStepImpulses(out float linear, out float angular)
        {
            linear = Mathf.Abs(Constraint.GetTotalLambda());
            angular = 0f;
        }
    }
}
