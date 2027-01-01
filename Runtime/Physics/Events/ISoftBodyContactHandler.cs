namespace Jolt.Physics
{
    /// <summary>
    /// Per soft body hooks into Jolt's SoftBodyContactListener, registered with
    /// <see cref="PhysicsSystem.RegisterSoftBodyContactHandler"/>. Both methods run on Jolt worker threads while
    /// bodies are locked, so use only the NoLock body interfaces and do not call Unity APIs. Queue what you need and
    /// raise main-thread callbacks later, for example through <see cref="JoltContactDispatch"/>.
    /// </summary>
    public unsafe interface ISoftBodyContactHandler
    {
        /// <summary>Called before the soft body collides with <paramref name="otherBody"/>. Edit the mass and inertia
        /// scales or the sensor flag in <paramref name="settings"/>, or reject the contact.</summary>
        SoftBodyValidateResult OnSoftBodyContactValidate(BodyID softBody, BodyID otherBody, ref SoftBodyContactSettings settings);

        /// <summary>Called after the soft body's vertices were collided. <paramref name="manifold"/> says which
        /// vertices touch which body and is only valid during the call.</summary>
        void OnSoftBodyContactAdded(BodyID softBody, JPH_SoftBodyManifold* manifold);
    }
}
