using System;
using Unity.Mathematics;

namespace Jolt.Physics
{
    /// <summary>Bulk particle access for <see cref="SoftBodyMotionProperties"/> with one native call per body.</summary>
    internal static class SoftBodyNativeBatch
    {
        /// <summary>Copies up to <paramref name="count"/> particle positions, relative to the center of mass, and returns the number copied.</summary>
        public static int GetVertexPositions(SoftBodyMotionProperties mp, float3[] buffer, int count)
        {
            int capacity = math.min(count, buffer.Length);
            int total = (int)mp.GetVertexPositions(new Span<float3>(buffer, 0, capacity));
            return math.min(total, capacity);
        }
    }
}
