namespace Jolt.Physics
{
    /// <summary>
    /// One Jolt object layer as it is stored in <see cref="PhysicsLayerMatrix"/>. Object layers play the part of
    /// Unity's physics layers. Every body is on one, and the collision matrix decides which layers collide.
    /// </summary>
    [System.Serializable]
    public struct PhysicsObjectLayer
    {
        /// <summary>The display name shown in layer dropdowns.</summary>
        public string Name;

        /// <summary>
        /// Index of the broad phase layer this object layer maps to. Jolt groups object layers into broad phase
        /// layers to build its spatial trees, so layers that behave alike, such as all moving objects, should share one.
        /// </summary>
        public byte BroadPhaseLayer;
    }

    /// <summary>
    /// One Jolt broad phase layer as it is stored in <see cref="PhysicsLayerMatrix"/>. Each broad phase layer gets
    /// its own bounding volume tree. A common split is one layer for static geometry and one for moving bodies.
    /// </summary>
    [System.Serializable]
    public struct PhysicsBroadphaseLayer
    {
        /// <summary>The display name of the layer.</summary>
        public string Name;
    }
}