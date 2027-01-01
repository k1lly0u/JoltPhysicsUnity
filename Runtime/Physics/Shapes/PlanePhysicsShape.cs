using System;
using System.Runtime.InteropServices;
using UnityEngine;

using Plane = Unity.Mathematics.Geometry.Plane;

namespace Jolt.Physics
{
    /// <summary>
    /// Infinite plane shape with a finite half extent that Jolt uses for bounds and drawing.
    /// </summary>
    [AddComponentMenu("Jolt/Shapes/Plane Shape")]
    [JoltDocs("class_plane_shape.html")]
    [JoltSource("Physics/Collision/Shape/PlaneShape.h")]
    [JoltWraps("PlaneShape", "PlaneShapeSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "PlanePhysicsShape.html")]
    public class PlanePhysicsShape : PhysicsShape
    {
        [SerializeField, Tooltip("Plane normal in local space.")]
        private Vector3 normal = Vector3.up;

        [SerializeField, Tooltip("Distance term of the plane equation n.x * x + n.y * y + n.z * z + distance = 0.")]
        private float distance;

        [SerializeField, Tooltip("Half extent used by Jolt for finite representation of the plane.")]
        private float halfExtent = 1000.0f;

        /// <summary>Plane normal in local space. It does not have to be unit length. It is normalized before it is passed to Jolt.</summary>
        public Vector3 Normal => normal;
        /// <summary>Plane distance term in the equation <c>n·p + distance = 0</c>.</summary>
        public float Distance => distance;
        /// <summary>Half extent of Jolt's finite representation of the plane.</summary>
        public float HalfExtent => halfExtent;

        protected override Shape CreateShape()
        {
            Vector3 normalized = normal.sqrMagnitude > 0.0f ? normal.normalized : Vector3.up;
            Plane plane = new Plane(normalized.x, normalized.y, normalized.z, distance);
            return PlaneShape.Create(in plane, NativeMaterial, halfExtent);
        }

        public override bool SupportsMaterial => true;
    }
}