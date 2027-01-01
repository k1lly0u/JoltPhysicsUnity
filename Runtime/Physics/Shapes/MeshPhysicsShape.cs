using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Triangle mesh shape generated from a Unity mesh.
    /// </summary>
    [AddComponentMenu("Jolt/Shapes/Mesh Shape")]
    [JoltDocs("class_mesh_shape.html")]
    [JoltSource("Physics/Collision/Shape/MeshShape.h")]
    [JoltWraps("MeshShape", "MeshShapeSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "MeshPhysicsShape.html")]
    public class MeshPhysicsShape : PhysicsShape
    {
        [SerializeField, Tooltip("Mesh used to build the triangle mesh shape.")]
        private Mesh sourceMesh;

        [SerializeField, Tooltip("Build quality hint used by Jolt mesh acceleration structure generation.")]
        private MeshShapeBuildQuality buildQuality = MeshShapeBuildQuality.FavorRuntimePerformance;

        [SerializeField, Tooltip("Maximum number of triangles per leaf node in mesh acceleration structure.")]
        private uint maxTrianglesPerLeaf = 8;

        [SerializeField, Tooltip("Store per-triangle user data in the built mesh shape. When enabled, the user data is set to each triangle's index in the source mesh, which PhysicsTrace surfaces via TraceResult.Triangle on a hit.")]
        private bool perTriangleUserData;

        [SerializeField, Tooltip("Cosine threshold angle used for active edge generation.")]
        private float activeEdgeCosThresholdAngle = 0.9961947f;

        [SerializeField, Tooltip("One material per submesh of the source mesh. Element i is for submesh i. An empty element, or a submesh past the end of the list, uses Material.")]
        private PhysicsMaterialAsset[] submeshMaterials = Array.Empty<PhysicsMaterialAsset>();

        /// <summary>Mesh whose triangles are fed to Jolt's mesh shape builder.</summary>
        public Mesh SourceMesh => sourceMesh;

        public override bool SupportsMaterial => true;

        /// <summary>
        /// Materials per submesh, where element i is for submesh i. Empty elements use <see cref="PhysicsShape.Material"/>.
        /// Each triangle's material index is its submesh index. Applies the next time the shape is built.
        /// </summary>
        public PhysicsMaterialAsset[] SubmeshMaterials
        {
            get => submeshMaterials;
            set => submeshMaterials = value ?? Array.Empty<PhysicsMaterialAsset>();
        }

        /// <summary>The material that submesh <paramref name="submesh"/> uses. That is its own entry, or else <see cref="PhysicsShape.Material"/>.</summary>
        public PhysicsMaterialAsset GetSubmeshMaterial(int submesh)
        {
            if (submeshMaterials != null && submesh >= 0 && submesh < submeshMaterials.Length && submeshMaterials[submesh])
                return submeshMaterials[submesh];

            return Material;
        }

        /// <summary>True when the built mesh shape stores each triangle's source index as its user data.</summary>
        public bool PerTriangleUserData => perTriangleUserData;

        protected override Shape CreateShape()
        {
            if (!sourceMesh)
            {
                throw new InvalidOperationException("MeshPhysicsShape requires a source mesh.");
            }

            Vector3[] vertices = sourceMesh.vertices;
            int submeshCount = sourceMesh.subMeshCount;

            // Triangles go submesh by submesh, in the same order as Mesh.triangles, so the per-triangle user data
            // stays the index into Mesh.triangles divided by 3, as it was before materials existed.
            bool anyMaterial = false;
            for (int submesh = 0; submesh < submeshCount; submesh++)
                if (GetSubmeshMaterial(submesh))
                    anyMaterial = true;

            List<IndexedTriangle> indexedTriangles = new();
            for (int submesh = 0; submesh < submeshCount; submesh++)
            {
                if (sourceMesh.GetTopology(submesh) != MeshTopology.Triangles)
                    continue;

                int[] triangles = sourceMesh.GetTriangles(submesh);
                for (int i = 0; i + 2 < triangles.Length; i += 3)
                {
                    // Store the source mesh triangle index in the per-triangle user data so hit queries can
                    // read it back with MeshShape.GetTriangleUserData. Jolt only keeps it when
                    // perTriangleUserData is set on the MeshShapeSettings below.
                    uint triangleIndex = (uint)indexedTriangles.Count;
                    indexedTriangles.Add(new IndexedTriangle(
                        (uint)triangles[i],
                        (uint)triangles[i + 1],
                        (uint)triangles[i + 2],
                        anyMaterial ? (uint)submesh : 0u,
                        triangleIndex));
                }
            }

            if (vertices.Length == 0 || indexedTriangles.Count == 0)
            {
                throw new InvalidOperationException("MeshPhysicsShape source mesh must contain vertices and triangles.");
            }

            float3[] joltVertices = new float3[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                joltVertices[i] = vertices[i];
            }

            // The material index is the submesh index. Submeshes without a material get a plain material with
            // Jolt's default surface, never a null entry.
            PhysicsMaterial[] materialList = Array.Empty<PhysicsMaterial>();
            PhysicsMaterial plain = null;

            if (anyMaterial)
            {
                materialList = new PhysicsMaterial[submeshCount];
                for (int submesh = 0; submesh < submeshCount; submesh++)
                {
                    PhysicsMaterialAsset asset = GetSubmeshMaterial(submesh);
                    PhysicsMaterial native = asset ? asset.NativeMaterial : null;
                    materialList[submesh] = native ?? (plain ??= PhysicsMaterial.Create());
                }
            }

            try
            {
                using MeshShapeSettings settings = MeshShapeSettings.CreateIndexed(joltVertices, indexedTriangles.ToArray(), materialList);
                settings.BuildQuality = buildQuality;
                settings.MaxTrianglesPerLeaf = maxTrianglesPerLeaf;
                settings.PerTriangleUserData = perTriangleUserData;
                settings.ActiveEdgeCosThresholdAngle = activeEdgeCosThresholdAngle;

                settings.Sanitize();

                MeshShape shape = MeshShape.Create(settings, out string error);
                return CheckCreated(shape, error);
            }
            finally
            {
                // The settings and the shape hold their own references.
                plain?.Dispose();
            }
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