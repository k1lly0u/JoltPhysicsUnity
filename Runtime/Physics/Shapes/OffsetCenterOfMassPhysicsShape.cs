using System;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Decorator shape that shifts the center of mass of an inner shape. The inner shape is best
    /// placed on a child GameObject so a parent compound treats this decorator as a single entry.
    /// </summary>
    [AddComponentMenu("Jolt/Shapes/Offset Center Of Mass Shape")]
    [JoltDocs("class_offset_center_of_mass_shape.html")]
    [JoltSource("Physics/Collision/Shape/OffsetCenterOfMassShape.h")]
    [JoltWraps("OffsetCenterOfMassShape", "OffsetCenterOfMassShapeSettings")]
    // Hide the inherited centerOfMassOffset. This component wraps the center of mass with its own offset
    // field, so showing both would look like two fields that do the same thing.
    [HideInheritedFields("centerOfMassOffset")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "OffsetCenterOfMassPhysicsShape.html")]
    public class OffsetCenterOfMassPhysicsShape : PhysicsShape
    {
        [SerializeField, Tooltip("Inner shape that is wrapped by this decorator.")]
        private PhysicsShape innerShape;

        [SerializeField, Tooltip("Center of mass offset applied to the inner shape.")]
        private Vector3 offset;

        /// <summary>Inner shape being decorated, or null if unset.</summary>
        public PhysicsShape InnerShape => innerShape;
        /// <summary>Center of mass offset applied to the inner shape, in local space.</summary>
        public Vector3 Offset => offset;

        protected override Shape CreateShape()
        {
            if (!innerShape)
                throw new InvalidOperationException($"{nameof(OffsetCenterOfMassPhysicsShape)} on '{name}' requires an inner shape.");

            Shape inner = innerShape.GetOrCreateShape()
                ?? throw new InvalidOperationException($"{nameof(OffsetCenterOfMassPhysicsShape)} on '{name}': inner shape failed to create.");

            using OffsetCenterOfMassShapeSettings settings = OffsetCenterOfMassShapeSettings.Create(offset, inner);

            OffsetCenterOfMassShape shape = settings.CreateShape(out string error);

            if (shape != null && string.IsNullOrEmpty(error))
                return shape;

            Debug.LogError($"{nameof(OffsetCenterOfMassPhysicsShape)} on '{name}' creation failed: {error}");

            shape?.Dispose();
            return null;
        }
    }
}
