using UnityEngine;

namespace Jolt.Physics.Examples.Constraints
{
    /// <summary>
    /// Shows a joint's live readout, such as its angle, position or force, in the <see cref="ExampleLabel"/> on this
    /// GameObject.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Constraints/Joint Readout")]
    public class JointReadout : MonoBehaviour
    {
        /// <summary>The joint to read.</summary>
        public PhysicsConstraint joint;

        /// <summary>Which value of the joint to show.</summary>
        public JointQuantity quantity = JointQuantity.Value;

        /// <summary>Text shown before the value.</summary>
        public string prefix = "";

        /// <summary>Text shown after the value, such as a unit.</summary>
        public string unit = "";

        private ExampleLabel _label;

        private void Start() => _label = GetComponent<ExampleLabel>();

        private void Update()
        {
            if (!_label)
                return;

            if (!joint || !joint.HasConstraint)
                return;

            float value = quantity switch
            {
                JointQuantity.Force => joint is TwoBodyPhysicsConstraint f ? f.CurrentForce : float.NaN,
                JointQuantity.Torque => joint is TwoBodyPhysicsConstraint t ? t.CurrentTorque : float.NaN,
                JointQuantity.Twist when JointMath.TryCurrentRotation(joint, out Quaternion q) => JointMath.TwistAngle(q, Vector3.right),
                JointQuantity.Swing when JointMath.TryCurrentRotation(joint, out Quaternion q) => JointMath.SwingAngle(q, Vector3.right),
                JointQuantity.TranslationX or JointQuantity.TranslationY or JointQuantity.TranslationZ when joint is SixDOFPhysicsConstraint s
                    => s.CurrentTranslation[quantity - JointQuantity.TranslationX],
                _ => JointMath.Value(joint),
            };

            _label.text = $"{prefix}{value:0.##}{unit}";
        }
    }
}
