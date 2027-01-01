using Unity.Mathematics;
using UnityEngine;

#if JOLT_DOUBLE_PRECISION
using JoltRVec3 = Unity.Mathematics.double4;
#else
using JoltRVec3 = Unity.Mathematics.float4;
#endif

namespace Jolt.Physics
{
    /// <summary>
    /// Converts between Unity vectors and Jolt's world positions. A Jolt RVec3 is a double4 when
    /// <c>JOLT_DOUBLE_PRECISION</c> is defined and a float4 otherwise. Use these instead of a <c>(Vector4)</c> cast,
    /// which only compiles in single precision.
    /// </summary>
    public static class JoltMath
    {
        /// <summary>Converts a Unity vector to a Jolt world position, with w set to 0.</summary>
        public static JoltRVec3 ToRVec3(Vector3 v) => new JoltRVec3(v.x, v.y, v.z, 0);

        /// <summary>Converts a float3 to a Jolt world position, with w set to 0.</summary>
        public static JoltRVec3 ToRVec3(float3 v) => new JoltRVec3(v.x, v.y, v.z, 0);

        /// <summary>Converts a Jolt world position to a Unity vector. In double precision the values are rounded to float.</summary>
        public static Vector3 ToVector3(in JoltRVec3 v) => new Vector3((float)v.x, (float)v.y, (float)v.z);

        /// <summary>Converts a Jolt world position to a float3. In double precision the values are rounded to float.</summary>
        public static float3 ToFloat3(in JoltRVec3 v) => new float3((float)v.x, (float)v.y, (float)v.z);
    }
}
