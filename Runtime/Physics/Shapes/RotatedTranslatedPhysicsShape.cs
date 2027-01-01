using System;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Decorator shape that applies a local position and rotation to an inner shape. The inner
    /// shape is best placed on a child GameObject so a parent compound treats this decorator as a
    /// single entry.
    /// </summary>
    [AddComponentMenu("Jolt/Shapes/Rotated Translated Shape")]
    [JoltDocs("class_rotated_translated_shape.html")]
    [JoltSource("Physics/Collision/Shape/RotatedTranslatedShape.h")]
    [JoltWraps("RotatedTranslatedShape", "RotatedTranslatedShapeSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "RotatedTranslatedPhysicsShape.html")]
    public class RotatedTranslatedPhysicsShape : PhysicsShape
    {

        [SerializeField, Tooltip("Inner shape that is wrapped by this decorator.")]
        private PhysicsShape innerShape;

        [SerializeField, Tooltip("Local position offset applied to the inner shape.")]
        private Vector3 localPosition;

        [SerializeField, Tooltip("Local rotation offset applied to the inner shape.")]
        private Quaternion localRotation = Quaternion.identity;

        /// <summary>Inner shape being decorated, or null if unset.</summary>
        public PhysicsShape InnerShape => innerShape;
        /// <summary>Position offset applied to the inner shape in this decorator's local frame.</summary>
        public Vector3 LocalPosition => localPosition;
        /// <summary>Rotation offset applied to the inner shape in this decorator's local frame.</summary>
        public Quaternion LocalRotation => localRotation;

        protected override Shape CreateShape()
        {
            if (!innerShape)
                throw new InvalidOperationException($"{nameof(RotatedTranslatedPhysicsShape)} on '{name}' requires an inner shape.");

            Shape inner = innerShape.GetOrCreateShape()
                ?? throw new InvalidOperationException($"{nameof(RotatedTranslatedPhysicsShape)} on '{name}': inner shape failed to create.");

            return RotatedTranslatedShape.Create(localPosition, localRotation, inner);
        }
    }
}
