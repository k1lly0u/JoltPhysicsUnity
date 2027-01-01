using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Cylinder collision shape.
    /// </summary>
    [AddComponentMenu("Jolt/Shapes/Cylinder Shape")]
    [JoltDocs("class_cylinder_shape.html")]
    [JoltSource("Physics/Collision/Shape/CylinderShape.h")]
    [JoltWraps("CylinderShape", "CylinderShapeSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "CylinderPhysicsShape.html")]
    public class CylinderPhysicsShape : ConvexPhysicsShape
    {
        [SerializeField, Tooltip("Half height of the cylinder along local Y.")]
        private float halfHeight = 0.5f;

        [SerializeField, Tooltip("Radius of the cylinder in local XZ plane.")]
        private float radius = 0.25f;

        /// <summary>Half height of the cylinder along local Y. The full height is twice this.</summary>
        public float HalfHeight => halfHeight;
        /// <summary>Radius of the cylinder in local XZ.</summary>
        public float Radius => radius;

        protected override Shape CreateShape()
        {
            using CylinderShapeSettings settings = CylinderShapeSettings.Create(halfHeight, radius, DefaultConvexRadius);
            ApplyMaterial(settings);

            CylinderShape shape = settings.CreateShape(out string error);

            if (shape != null && string.IsNullOrEmpty(error))
                return shape;

            Debug.LogError($"{nameof(CylinderPhysicsShape)} on '{name}' creation failed: {error}");

            shape?.Dispose();
            return null;
        }
    }
}