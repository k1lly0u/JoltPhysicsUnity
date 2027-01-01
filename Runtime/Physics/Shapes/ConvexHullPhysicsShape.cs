#nullable enable
using System;
using Unity.Mathematics;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Convex hull shape generated from a Unity mesh.
    /// </summary>
    [AddComponentMenu("Jolt/Shapes/Convex Hull Shape")]
    [JoltDocs("class_convex_hull_shape.html")]
    [JoltSource("Physics/Collision/Shape/ConvexHullShape.h")]
    [JoltWraps("ConvexHullShape", "ConvexHullShapeSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "ConvexHullPhysicsShape.html")]
    public class ConvexHullPhysicsShape : ConvexPhysicsShape
    {
        [SerializeField, Tooltip("Mesh used as input point cloud for convex hull generation.")]
        private Mesh sourceMesh = null!; // Set by Unity serialization. It may still be unassigned in the Inspector.

        [SerializeField, Tooltip("Maximum convex radius used during hull generation.")]
        private float maxConvexRadius = 0.05f;

        /// <summary>Mesh whose vertices are fed to Jolt's convex hull builder.</summary>
        public Mesh SourceMesh => sourceMesh;
        /// <summary>Maximum convex radius used during hull generation.</summary>
        public float MaxConvexRadius => maxConvexRadius;

        protected override Shape? CreateShape()
        {
            if (!sourceMesh)
            {
                throw new InvalidOperationException("ConvexHullPhysicsShape requires a source mesh.");
            }

            Vector3[] vertices = sourceMesh.vertices;
            if (vertices.Length == 0)
            {
                throw new InvalidOperationException("ConvexHullPhysicsShape source mesh has no vertices.");
            }

            float3[] points = new float3[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                points[i] = vertices[i];
            }

            using ConvexHullShapeSettings settings = ConvexHullShapeSettings.Create(points, maxConvexRadius);
            ApplyMaterial(settings);

            ConvexHullShape? shape = settings.CreateShape(out string error);

            if (shape != null && string.IsNullOrEmpty(error))
                return shape;

            Debug.LogError($"{nameof(ConvexHullPhysicsShape)} on '{name}' creation failed: {error}");

            shape?.Dispose();
            return null;
        }

        protected override void DrawGizmosSelected()
        {
            if (!sourceMesh)
            {
                return;
            }

            WithGizmosMatrix(transform.localToWorldMatrix, () => Gizmos.DrawWireMesh(sourceMesh));
        }
    }
}