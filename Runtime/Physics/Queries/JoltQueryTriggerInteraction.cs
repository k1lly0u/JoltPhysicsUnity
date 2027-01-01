namespace Jolt.Physics
{
    /// <summary>
    /// Whether a query hits sensor bodies, which Unity calls triggers. Same members and meaning as
    /// <c>UnityEngine.QueryTriggerInteraction</c>.
    /// </summary>
    public enum JoltQueryTriggerInteraction
    {
        /// <summary>Use <see cref="JoltPhysics.queriesHitTriggers"/>.</summary>
        UseGlobal = 0,

        /// <summary>Never report sensor bodies.</summary>
        Ignore = 1,

        /// <summary>Always report sensor bodies.</summary>
        Collide = 2,
    }
}
