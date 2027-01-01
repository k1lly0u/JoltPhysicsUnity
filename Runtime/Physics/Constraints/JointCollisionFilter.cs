using System.Collections.Generic;

namespace Jolt.Physics
{
    /// <summary>
    /// Keeps pairs of jointed bodies from colliding with each other, like Unity's <c>Joint.enableCollision = false</c>.
    /// See <see cref="TwoBodyPhysicsConstraint.EnableCollision"/>.
    ///
    /// <para>Every body in at least one such pair gets the collision group <see cref="GroupID"/> with one shared
    /// <see cref="GroupFilterTable"/> and a sub group of its own. The table turns collision off for each pair. Bodies
    /// in that group still collide with every other body. A body that already has a collision group of its own, set
    /// with <see cref="PhysicsBody.SetCollisionGroup"/> or by a ragdoll, is never changed, so its pairs keep colliding.
    /// Main thread only, between physics steps.</para>
    /// </summary>
    public static unsafe class JointCollisionFilter
    {
        /// <summary>Collision group ID used for jointed bodies. Do not use it for your own collision groups.</summary>
        public const uint GroupID = 0x4A4F4C54; // "JOLT"

        private const uint InvalidGroup = 0xFFFFFFFF;
        private const uint InitialCapacity = 16;

        private sealed class Member
        {
            public uint SubGroup;
            public int Pairs;
        }

        private static GroupFilterTable _table;
        private static uint _capacity;
        private static uint _nextSubGroup;
        private static readonly Stack<uint> FreeSubGroups = new();
        private static readonly Dictionary<uint, Member> Members = new();
        private static readonly Dictionary<(uint, uint), int> IgnoredPairs = new();

        // Bumped on Jolt shutdown, so releases for a world that is gone are ignored.
        private static int _epoch = 1;

        static JointCollisionFilter()
        {
            Jolt.OnShutdown += Reset;
        }

        /// <summary>Changes whenever the world is torn down. Pass the value from <see cref="Ignore"/> to <see cref="Release"/>.</summary>
        public static int Epoch => _epoch;

        /// <summary>Number of bodies currently in the joint collision group.</summary>
        public static int BodyCount => Members.Count;

        /// <summary>
        /// Stops <paramref name="a"/> and <paramref name="b"/> from colliding. Calls are reference counted per pair.
        /// Returns false and changes nothing when either body has a collision group of its own.
        /// </summary>
        public static bool Ignore(BodyID a, BodyID b)
        {
            if (!Jolt.IsInitialized || a.Id == b.Id || a.Id == JoltBodyIDs.InvalidValue || b.Id == JoltBodyIDs.InvalidValue)
                return false;

            (uint, uint) key = Key(a, b);
            if (IgnoredPairs.TryGetValue(key, out int count))
            {
                IgnoredPairs[key] = count + 1;
                return true;
            }

            BodyInterface bodies = Jolt.PhysicsSystem.BodyInterface;
            if (!CanJoin(bodies, a) || !CanJoin(bodies, b))
                return false;

            Member ma = Join(bodies, a);
            Member mb = Join(bodies, b);
            _table.DisableCollision(ma.SubGroup, mb.SubGroup);
            IgnoredPairs[key] = 1;
            return true;
        }

        /// <summary>Undoes one <see cref="Ignore"/> of the pair. Bodies left in no pair get their collision group cleared.</summary>
        public static void Release(BodyID a, BodyID b, int epoch)
        {
            if (epoch != _epoch || !Jolt.IsInitialized)
                return;

            (uint, uint) key = Key(a, b);
            if (!IgnoredPairs.TryGetValue(key, out int count))
                return;

            if (count > 1)
            {
                IgnoredPairs[key] = count - 1;
                return;
            }

            IgnoredPairs.Remove(key);
            if (Members.TryGetValue(a.Id, out Member ma) && Members.TryGetValue(b.Id, out Member mb))
                _table.EnableCollision(ma.SubGroup, mb.SubGroup);

            BodyInterface bodies = Jolt.PhysicsSystem.BodyInterface;
            Leave(bodies, a);
            Leave(bodies, b);
        }

        /// <summary>True while the pair is kept from colliding.</summary>
        public static bool IsIgnored(BodyID a, BodyID b) => IgnoredPairs.ContainsKey(Key(a, b));

        private static (uint, uint) Key(BodyID a, BodyID b) => a.Id < b.Id ? (a.Id, b.Id) : (b.Id, a.Id);

        private static bool IsOurs(in CollisionGroup group)
            => _table != null && group.GroupID == GroupID && (System.IntPtr)group.GroupFilter == _table.Handle;

        private static bool CanJoin(BodyInterface bodies, BodyID id)
        {
            if (Members.ContainsKey(id.Id))
                return true;

            CollisionGroup group = bodies.GetCollisionGroup(id);
            return group.GroupFilter == null && group.GroupID == InvalidGroup;
        }

        private static Member Join(BodyInterface bodies, BodyID id)
        {
            if (Members.TryGetValue(id.Id, out Member member))
            {
                member.Pairs++;
                return member;
            }

            uint subGroup = FreeSubGroups.Count > 0 ? FreeSubGroups.Pop() : _nextSubGroup++;
            if (_table == null || subGroup >= _capacity)
                Grow(bodies, subGroup + 1);

            member = new Member { SubGroup = subGroup, Pairs = 1 };
            Members[id.Id] = member;
            bodies.SetCollisionGroup(id, new CollisionGroup((JPH_GroupFilter*)_table.Handle, GroupID, subGroup));
            return member;
        }

        private static void Leave(BodyInterface bodies, BodyID id)
        {
            if (!Members.TryGetValue(id.Id, out Member member) || --member.Pairs > 0)
                return;

            Members.Remove(id.Id);
            FreeSubGroups.Push(member.SubGroup);

            // Keep a group the user set on the body in the meantime.
            if (IsOurs(bodies.GetCollisionGroup(id)))
                bodies.SetCollisionGroup(id, new CollisionGroup((JPH_GroupFilter*)null, InvalidGroup, InvalidGroup));
        }

        // The table's size is fixed, so make a bigger one, copy the pairs and move every member to it.
        private static void Grow(BodyInterface bodies, uint needed)
        {
            uint capacity = _capacity == 0 ? InitialCapacity : _capacity;
            while (capacity < needed)
                capacity *= 2;

            GroupFilterTable old = _table;
            GroupFilterTable table = GroupFilterTable.Create(capacity);
            _table = table;
            _capacity = capacity;

            foreach (KeyValuePair<(uint, uint), int> pair in IgnoredPairs)
            {
                if (Members.TryGetValue(pair.Key.Item1, out Member m1) && Members.TryGetValue(pair.Key.Item2, out Member m2))
                    table.DisableCollision(m1.SubGroup, m2.SubGroup);
            }

            foreach (KeyValuePair<uint, Member> entry in Members)
            {
                BodyID id = new BodyID { Id = entry.Key };
                if (old == null || (System.IntPtr)bodies.GetCollisionGroup(id).GroupFilter == old.Handle)
                    bodies.SetCollisionGroup(id, new CollisionGroup((JPH_GroupFilter*)table.Handle, GroupID, entry.Value.SubGroup));
            }

            DisposeTable(old);
        }

        private static void DisposeTable(GroupFilterTable table)
        {
            if (table == null || table.IsNull)
                return;

            // Drop the reference Create returned. Releasing explicitly and then disposing without ownership is
            // correct whether or not the generated wrapper has a DisposeNative. Older bindings had none.
            table.Release();
            table.ReleaseOwnershipAndDispose();
        }

        private static void Reset()
        {
            // Bodies are destroyed with the world. They hold their own references to the table.
            DisposeTable(_table);
            _table = null;
            _capacity = 0;
            _nextSubGroup = 0;
            FreeSubGroups.Clear();
            Members.Clear();
            IgnoredPairs.Clear();
            _epoch++;
        }
    }
}
