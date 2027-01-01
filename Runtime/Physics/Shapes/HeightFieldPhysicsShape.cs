using System;
using Unity.Mathematics;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Height field shape generated from Unity TerrainData.
    /// </summary>
    [AddComponentMenu("Jolt/Shapes/Height Field Shape")]
    [JoltDocs("class_height_field_shape.html")]
    [JoltSource("Physics/Collision/Shape/HeightFieldShape.h")]
    [JoltWraps("HeightFieldShape", "HeightFieldShapeSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "HeightFieldPhysicsShape.html")]
    public class HeightFieldPhysicsShape : PhysicsShape
    {
        [SerializeField, Tooltip("TerrainData used to build the height field samples.")]
        private TerrainData terrainData;

        [SerializeField, Tooltip("Bits used for height quantization in the generated height field.")]
        private uint bitsPerSample = 8;

        [SerializeField, Tooltip("Block size used by the height field acceleration structure.")]
        private uint blockSize = 2;

        [SerializeField, Tooltip("Cosine threshold angle used for active edge generation.")]
        private float activeEdgeCosThresholdAngle = 0.9961947f;

        [SerializeField, Tooltip("Build the height field for a fixed height range instead of the lowest to highest sample of the TerrainData. " +
                                 "Heights changed at runtime with HeightFieldShape.SetHeights are clamped to the range the shape was built with, " +
                                 "so turn this on and reserve the range you will deform to. A wider range costs height precision, see Bits Per Sample.")]
        private bool reserveHeightRange;

        [SerializeField, ShowIf(nameof(reserveHeightRange)), Tooltip("Lowest height in meters the height field can hold, in the terrain's local space. 0 is the base of the TerrainData. Samples below it widen the range.")]
        private float minHeight;

        [SerializeField, ShowIf(nameof(reserveHeightRange)), Tooltip("Highest height in meters the height field can hold, in the terrain's local space. The TerrainData's own height is its size.y. Samples above it widen the range.")]
        private float maxHeight = 600f;

        /// <summary>TerrainData providing height samples for the shape.</summary>
        public TerrainData TerrainData => terrainData;

        /// <summary>True when the shape is built for <see cref="MinHeight"/> to <see cref="MaxHeight"/> instead of the sampled range.</summary>
        public bool ReserveHeightRange => reserveHeightRange;

        /// <summary>Lowest reserved height in meters, in local space. Used when <see cref="ReserveHeightRange"/> is on, from the next shape build.</summary>
        public float MinHeight => minHeight;

        /// <summary>Highest reserved height in meters, in local space. Used when <see cref="ReserveHeightRange"/> is on, from the next shape build.</summary>
        public float MaxHeight => maxHeight;

        protected override unsafe Shape CreateShape()
        {
            if (!terrainData)
            {
                throw new InvalidOperationException("HeightFieldPhysicsShape requires a TerrainData reference.");
            }

            int resolution = terrainData.heightmapResolution;
            if (resolution < 2)
            {
                throw new InvalidOperationException("TerrainData heightmap resolution must be at least 2.");
            }

            float[,] heights2D = terrainData.GetHeights(0, 0, resolution, resolution);
            float[] samples = new float[resolution * resolution];

            for (int z = 0; z < resolution; z++)
            {
                for (int x = 0; x < resolution; x++)
                {
                    samples[z * resolution + x] = heights2D[z, x];
                }
            }

            Vector3 terrainSize = terrainData.size;
            float scaleX = terrainSize.x / (resolution - 1);
            float scaleZ = terrainSize.z / (resolution - 1);
            float3 offset = float3.zero;
            float3 scale = new float3(scaleX, terrainSize.y, scaleZ);

            fixed (float* pSamples = samples)
            {
                using HeightFieldShapeSettings settings = HeightFieldShapeSettings.Create(pSamples, offset, scale, (uint)resolution);
                settings.BitsPerSample = bitsPerSample;
                settings.BlockSize = blockSize;
                settings.ActiveEdgeCosThresholdAngle = activeEdgeCosThresholdAngle;

                // Jolt's range is in sample units before Scale, and our samples are heights divided by size.y.
                if (reserveHeightRange && terrainSize.y > 0f)
                {
                    settings.MinHeightValue = Mathf.Min(minHeight, maxHeight) / terrainSize.y;
                    settings.MaxHeightValue = Mathf.Max(minHeight, maxHeight) / terrainSize.y;
                }

                HeightFieldShape shape = settings.CreateShape(out string error);

                if (shape != null && string.IsNullOrEmpty(error))
                    return shape;

                Debug.LogError($"{nameof(HeightFieldPhysicsShape)} on '{name}' creation failed: {error}");

                shape?.Dispose();
                return null;
            }
        }

        protected override void DrawGizmosSelected()
        {
            if (!terrainData)
            {
                return;
            }

            Vector3 size = terrainData.size;
            Vector3 center = new Vector3(size.x * 0.5f, size.y * 0.5f, size.z * 0.5f);
            WithGizmosMatrix(transform.localToWorldMatrix, () => Gizmos.DrawWireCube(center, size));
        }
    }
}