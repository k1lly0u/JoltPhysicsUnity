namespace Jolt.Physics
{
    /// <summary>
    /// A ragdoll instance in a PhysicsSystem, created from <see cref="RagdollSettings"/>. It owns one body per
    /// skeleton joint and the constraints between them. Most users drive ragdolls through PhysicsRagdoll instead.
    /// </summary>
    public unsafe partial class Ragdoll
    {
        /// <summary>
        /// Drops this wrapper's reference. The last reference destroys the ragdoll's bodies, so call
        /// <see cref="RemoveFromPhysicsSystem"/> first, on the main thread, while the PhysicsSystem is alive.
        /// </summary>
        protected override void DisposeNative()
        {
            // ~Ragdoll destroys bodies through its PhysicsSystem. From the GC thread that system may be stepping or
            // already gone, so a ragdoll that was never disposed is leaked instead.
            if (FromFinalizer)
                return;

            Native_Release(this);
        }
    }
}
