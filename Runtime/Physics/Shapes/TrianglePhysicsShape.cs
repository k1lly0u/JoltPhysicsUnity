using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Triangle collision shape.
    /// </summary>
    [AddComponentMenu("Jolt/Shapes/Triangle Shape")]
    [JoltDocs("class_triangle_shape.html")]
    [JoltSource("Physics/Collision/Shape/TriangleShape.h")]
    [JoltWraps("TriangleShape", "TriangleShapeSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "TrianglePhysicsShape.html")]
    public class TrianglePhysicsShape : ConvexPhysicsShape
    {
        [SerializeField, Tooltip("First triangle vertex in local space.")]
        private Vector3 vertex1 = new(-0.5f, 0.0f, -0.5f);

        [SerializeField, Tooltip("Second triangle vertex in local space.")]
        private Vector3 vertex2 = new(0.5f, 0.0f, -0.5f);

        [SerializeField, Tooltip("Third triangle vertex in local space.")]
        private Vector3 vertex3 = new(0.0f, 0.0f, 0.5f);

        [SerializeField, Tooltip("Convex radius used to slightly round triangle edges.")]
        private float convexRadius = 0.0f;

        /// <summary>First triangle vertex in local space.</summary>
        public Vector3 Vertex1 => vertex1;
        /// <summary>Second triangle vertex in local space.</summary>
        public Vector3 Vertex2 => vertex2;
        /// <summary>Third triangle vertex in local space.</summary>
        public Vector3 Vertex3 => vertex3;
        /// <summary>Convex radius that rounds the triangle edges.</summary>
        public float ConvexRadius => convexRadius;

        protected override Shape CreateShape()
        {
            if (!Material)
                return TriangleShape.Create(vertex1, vertex2, vertex3, convexRadius);

            using TriangleShapeSettings settings = TriangleShapeSettings.Create(vertex1, vertex2, vertex3, convexRadius);
            ApplyMaterial(settings);
            return CheckCreated(settings.CreateShape(out string error), error);
        }
    }
}