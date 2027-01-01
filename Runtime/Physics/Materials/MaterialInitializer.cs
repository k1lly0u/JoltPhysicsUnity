using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Registers the loaded <see cref="PhysicsMaterialAsset"/>s and hooks the material combine into every new
    /// physics world. Assets loaded later register themselves the first time a shape uses them.
    /// </summary>
    public static class MaterialInitializer
    {
        // Runs every play session. With domain reload disabled the static event keeps its subscribers, so
        // unsubscribe first to subscribe exactly once.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            Jolt.OnInitialized -= FindAndRegisterMaterialAssets;
            Jolt.OnInitialized += FindAndRegisterMaterialAssets;

            // A world created before this ran, for example by Jolt.Initialize from an earlier load hook.
            if (Jolt.IsInitialized)
                FindAndRegisterMaterialAssets();
        }

        private static void FindAndRegisterMaterialAssets()
        {
            // Subscribe before any user code so later contact handlers see the combined values and can override them.
            PhysicsMaterialRegistry.HookContacts();
            PhysicsMaterialRegistry.RegisterLoadedAssets();
        }
    }
}
