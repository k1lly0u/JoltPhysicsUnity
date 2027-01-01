using System;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Decorator shape that applies a scale to an inner shape. The inner shape is best placed on a
    /// child GameObject so a parent compound treats this decorator as a single entry.
    /// </summary>
    [AddComponentMenu("Jolt/Shapes/Scaled Shape")]
    [JoltDocs("class_scaled_shape.html")]
    [JoltSource("Physics/Collision/Shape/ScaledShape.h")]
    [JoltWraps("ScaledShape", "ScaledShapeSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "ScaledPhysicsShape.html")]
    public class ScaledPhysicsShape : PhysicsShape
    {

        [SerializeField, Tooltip("Inner shape that is wrapped by this decorator.")]
        private PhysicsShape innerShape;

        [SerializeField, Tooltip("Scale applied to the inner shape.")]
        private Vector3 localScale = Vector3.one;

        /// <summary>Inner shape being decorated, or null if unset.</summary>
        public PhysicsShape InnerShape => innerShape;
        /// <summary>Scale applied to the inner shape's geometry.</summary>
        public Vector3 LocalScale => localScale;

        protected override Shape CreateShape()
        {
            if (!innerShape)
                throw new InvalidOperationException($"{nameof(ScaledPhysicsShape)} on '{name}' requires an inner shape.");

            Shape inner = innerShape.GetOrCreateShape()
                ?? throw new InvalidOperationException($"{nameof(ScaledPhysicsShape)} on '{name}': inner shape failed to create.");

            using ScaledShapeSettings settings = ScaledShapeSettings.Create(inner, localScale);

            ScaledShape shape = settings.CreateShape(out string error);

            if (shape != null && string.IsNullOrEmpty(error))
                return shape;

            Debug.LogError($"{nameof(ScaledPhysicsShape)} on '{name}' creation failed: {error}");

            shape?.Dispose();
            return null;
        }
    }
}
