namespace Jolt.Physics
{
    /// <summary>
    /// Decides which bodies skip collision with each other through a group filter, a group ID and a sub group ID.
    /// Use it for things the layer matrix cannot express, such as stopping neighbouring ragdoll limbs from colliding.
    /// </summary>
    public unsafe partial struct CollisionGroup
    {
        /// <summary>
        /// A collision group with a group filter such as a <see cref="GroupFilterTable"/>, or with no filter when
        /// <paramref name="filter"/> is null.
        /// <para>This struct holds only a pointer and takes no reference. Whatever it is assigned to, a body through
        /// <c>SetCollisionGroup</c> or body creation settings, takes its own reference to the filter. Keep the
        /// <paramref name="filter"/> wrapper alive until the group has been assigned. After that you may dispose it,
        /// and the filter lives on as long as a body or settings object uses it.</para>
        /// </summary>
        public CollisionGroup(GroupFilter filter, uint groupID, uint subGroupID)
        {
            this = default;
            GroupFilter = filter is null ? null : (JPH_GroupFilter*)filter.Handle;
            GroupID = groupID;
            SubGroupID = subGroupID;
        }
    }
}
