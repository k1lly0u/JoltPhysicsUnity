using Unity.Mathematics;

namespace Jolt.Physics
{
    /// <summary>
    /// Allocation-free access to a manifold handed to a soft body contact callback. The callback only gets a raw
    /// pointer that is valid for the duration of the call, so wrapping it in a managed object would be wasted work.
    /// </summary>
    public unsafe partial class SoftBodyManifold
    {
        internal static uint RawGetVertexCount(JPH_SoftBodyManifold* m) => Native_GetVertexCount(m);

        internal static bool RawHasContact(JPH_SoftBodyManifold* m, uint index) => Native_HasContact(m, index);

        internal static BodyID RawGetContactBodyID(JPH_SoftBodyManifold* m, uint index) => Native_GetContactBodyID(m, index);

        internal static float3 RawGetContactNormal(JPH_SoftBodyManifold* m, uint index)
        {
            JPH_Vec3 v = default;
            Native_GetContactNormal(m, index, &v);
            return v;
        }

        internal static float3 RawGetLocalContactPoint(JPH_SoftBodyManifold* m, uint index)
        {
            JPH_Vec3 v = default;
            Native_GetLocalContactPoint(m, index, &v);
            return v;
        }

        internal static uint RawGetNumSensorContacts(JPH_SoftBodyManifold* m) => Native_GetNumSensorContacts(m);

        internal static BodyID RawGetSensorContactBodyID(JPH_SoftBodyManifold* m, uint index) => Native_GetSensorContactBodyID(m, index);
    }
}
