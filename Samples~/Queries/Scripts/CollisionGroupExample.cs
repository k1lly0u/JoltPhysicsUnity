using UnityEngine;

namespace Jolt.Physics.Examples.Queries
{
    /// <summary>
    /// Puts bodies in one Jolt collision group. Member i gets sub group i, and a <see cref="GroupFilterTable"/> turns
    /// collision off for the listed pairs. The bodies still collide with everything outside the group.
    /// </summary>
    public class CollisionGroupExample : MonoBehaviour
    {
        /// <summary>The bodies in the group. Member i gets sub group i.</summary>
        public RigidPhysicsBody[] members = new RigidPhysicsBody[0];

        /// <summary>Pairs of member indices that pass through each other.</summary>
        [Tooltip("Pairs of member indices that pass through each other.")]
        public Vector2Int[] ignoredPairs = new Vector2Int[0];

        /// <summary>Group id shared by every member.</summary>
        public uint groupID = 1;

        private void Start()
        {
            using GroupFilterTable table = GroupFilterTable.Create((uint)members.Length);
            foreach (Vector2Int pair in ignoredPairs)
                table.DisableCollision((uint)pair.x, (uint)pair.y);

            // Each body keeps its own reference to the table, so ours can be released afterwards.
            for (int i = 0; i < members.Length; i++)
                members[i].SetCollisionGroup(new CollisionGroup(table, groupID, (uint)i));
        }
    }
}
