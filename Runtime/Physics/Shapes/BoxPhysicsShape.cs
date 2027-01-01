using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Box collision shape.
    /// </summary>
    [AddComponentMenu("Jolt/Shapes/Box Shape")]
    [JoltDocs("class_box_shape.html")]
    [JoltSource("Physics/Collision/Shape/BoxShape.h")]
    [JoltWraps("BoxShape", "BoxShapeSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "BoxPhysicsShape.html")]
    public class BoxPhysicsShape : ConvexPhysicsShape
    {
        [SerializeField, Tooltip("Half extents of the box along local X, Y, and Z.")]
        private Vector3 halfExtent = new(0.5f, 0.5f, 0.5f);

        [SerializeField, Tooltip("Convex radius used to slightly round sharp edges.")]
        private float convexRadius = 0.05f;

        /// <summary>Half extents of the box along local X, Y, and Z. The full size is twice this.</summary>
        public Vector3 HalfExtent => halfExtent;
        /// <summary>Convex radius that rounds the box edges.</summary>
        public float ConvexRadius => convexRadius;

        protected override Shape CreateShape()
        {
            if (!Material)
                return BoxShape.Create(halfExtent, convexRadius);

            using BoxShapeSettings settings = BoxShapeSettings.Create(halfExtent, convexRadius);
            ApplyMaterial(settings);
            return CheckCreated(settings.CreateShape(out string error), error);
        }
    }
}