namespace Jolt.Physics
{
    /// <summary>
    /// Hand-written extensions to the generated <see cref="CustomPhysicsMaterial"/>. Instances made from a
    /// <see cref="PhysicsMaterialAsset"/> are owned by <see cref="PhysicsMaterialRegistry"/>.
    /// </summary>
    public partial class CustomPhysicsMaterial
    {
        private PhysicsMaterialAsset _materialAsset;

        /// <summary>The asset this material was created from, or null for a material created in code.</summary>
        public PhysicsMaterialAsset Properties => _materialAsset;

        internal void Initialize(PhysicsMaterialAsset materialAsset)
        {
            _materialAsset = materialAsset;
        }

        /// <summary>Finds a registered material by <see cref="PhysicsMaterialAsset.StableID"/>.</summary>
        public static bool FindByID(int index, out CustomPhysicsMaterial material)
            => PhysicsMaterialRegistry.TryFindByID(index, out material);

        /// <summary>Finds a registered material by <see cref="PhysicsMaterialAsset.UniqueName"/>.</summary>
        public static bool FindByName(string name, out CustomPhysicsMaterial material)
            => PhysicsMaterialRegistry.TryFindByName(name, out material);
    }
}
