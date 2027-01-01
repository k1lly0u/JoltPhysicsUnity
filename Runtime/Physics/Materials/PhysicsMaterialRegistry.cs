using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Runtime link between <see cref="PhysicsMaterialAsset"/>s and their native <see cref="CustomPhysicsMaterial"/>s,
    /// plus the contact hook that turns the materials into Jolt's combined friction and restitution.
    ///
    /// <para>Jolt only combines per-body friction and restitution, with friction as sqrt(f1 * f2) and restitution as
    /// the max. With materials, each contact uses the material of each sub shape through
    /// <c>Shape.GetMaterial(SubShapeID)</c>, so compound children and mesh triangles work. The materials' values are
    /// combined with the pair's mode. A side without a material uses its body's friction and restitution with
    /// <see cref="JoltMaterialCombine.Average"/>. Contacts where neither side has a material keep Jolt's values.</para>
    ///
    /// <para>The combine runs natively through <c>PhysicsSystem.SetMaterialCombineEnabled</c>, with the values pushed
    /// by <c>CustomPhysicsMaterial.SetSurface</c>, so it costs no managed call per contact. If the native library
    /// lacks those exports, a managed OnContactAdded and OnContactPersisted handler does the same work.
    /// Either way, contact handlers see the combined values in <see cref="ContactSettings"/> and can still change them.</para>
    /// </summary>
    public static class PhysicsMaterialRegistry
    {
        // Values read by contact callbacks on Jolt worker threads. Plain data, never a UnityEngine.Object.
        private sealed class Entry
        {
            public PhysicsMaterialAsset Asset;
            public CustomPhysicsMaterial Native;
            public float Friction;
            public float Restitution;
            public JoltMaterialCombine FrictionCombine;
            public JoltMaterialCombine BounceCombine;

            public void CopyFrom(PhysicsMaterialAsset asset)
            {
                Friction = asset.Friction;
                Restitution = asset.Bounciness;
                FrictionCombine = asset.FrictionCombine;
                BounceCombine = asset.BounceCombine;

                if (Native is { IsNull: false } && _hasNativeSurface)
                {
                    try
                    {
                        Native.SetSurface(Friction, Restitution, (int)FrictionCombine, (int)BounceCombine);
                    }
                    catch (EntryPointNotFoundException)
                    {
                        _hasNativeSurface = false;
                    }
                }
            }
        }

        // False once a native library without the surface and combine exports was detected.
        private static bool _hasNativeSurface = true;
        private static bool _nativeCombine;

        private static readonly Dictionary<PhysicsMaterialAsset, Entry> ByAsset = new();
        private static readonly Dictionary<string, Entry> ByName = new(StringComparer.Ordinal);
        private static readonly Dictionary<int, Entry> ByID = new();

        // Read lock-free from worker threads. Replaced on the main thread, never mutated.
        private static Dictionary<IntPtr, Entry> _byHandle = new();

        private static PhysicsSystem _hookedSystem;
        private static volatile bool _inUse;

        static PhysicsMaterialRegistry()
        {
            Jolt.OnShutdown += Shutdown;
        }

        #region Public API

        /// <summary>Number of materials registered with the running world.</summary>
        public static int Count => ByAsset.Count;

        /// <summary>
        /// True once a material has been handed to a shape through <see cref="PhysicsMaterialAsset.NativeMaterial"/>.
        /// Until then the contact hook does nothing.
        /// </summary>
        public static bool IsInUse => _inUse;

        /// <summary>True when the running world combines materials natively. False with the managed contact handler or without a world.</summary>
        public static bool UsesNativeCombine => _nativeCombine;

        /// <summary>
        /// Use the native combine when the library has it. When off, the managed contact handler always runs, with one
        /// managed call per contact. Takes effect for the next world, or the next material handed to a shape.
        /// </summary>
        public static bool AllowNativeCombine { get; set; } = true;

        /// <summary>
        /// Returns the native material for <paramref name="asset"/>, creating and registering it if needed.
        /// Returns null when the asset is null or Jolt is not running.
        /// </summary>
        public static CustomPhysicsMaterial GetOrCreate(PhysicsMaterialAsset asset) => GetOrCreate(asset, markInUse: true);

        /// <summary>Resolves a native material, for example from a query hit or <c>Shape.GetMaterial</c>, back to its asset.</summary>
        public static PhysicsMaterialAsset FindAsset(PhysicsMaterial material)
        {
            if (material is null || material.IsNull)
                return null;

            return Volatile.Read(ref _byHandle).TryGetValue(material.Handle, out Entry entry) ? entry.Asset : null;
        }

        /// <summary>Finds a registered material by <see cref="PhysicsMaterialAsset.UniqueName"/>.</summary>
        public static bool TryFindByName(string uniqueName, out CustomPhysicsMaterial material)
        {
            material = uniqueName != null && ByName.TryGetValue(uniqueName, out Entry entry) ? entry.Native : null;
            return material != null;
        }

        /// <summary>Finds a registered material by <see cref="PhysicsMaterialAsset.StableID"/>.</summary>
        public static bool TryFindByID(int stableID, out CustomPhysicsMaterial material)
        {
            material = ByID.TryGetValue(stableID, out Entry entry) ? entry.Native : null;
            return material != null;
        }

        /// <summary>
        /// Registers every <see cref="PhysicsMaterialAsset"/> that is currently loaded, so they can be found by
        /// name or ID before any shape uses them. Called when Jolt initializes.
        /// </summary>
        public static void RegisterLoadedAssets()
        {
            if (!Jolt.IsInitialized)
                return;

            foreach (PhysicsMaterialAsset asset in Resources.FindObjectsOfTypeAll<PhysicsMaterialAsset>())
                GetOrCreate(asset, markInUse: false);
        }

        #endregion

        #region Lifetime

        internal static CustomPhysicsMaterial GetOrCreate(PhysicsMaterialAsset asset, bool markInUse)
        {
            if (!asset || !Jolt.IsInitialized)
                return null;

            if (markInUse)
                _inUse = true;

            HookContacts();
            TryEnableNativeCombine();

            if (ByAsset.TryGetValue(asset, out Entry existing) && existing.Native is { IsNull: false })
                return existing.Native;

            string uniqueName = asset.UniqueName;
            int id = asset.StableID;

            CustomPhysicsMaterial native = CustomPhysicsMaterial.Create(id, uniqueName, asset.DebugColor);
            native.Initialize(asset);

            Entry entry = new Entry { Asset = asset, Native = native };
            entry.CopyFrom(asset); // Also pushes the values to the native material.
            ByAsset[asset] = entry;

            if (ByName.TryGetValue(uniqueName, out Entry other) && other.Asset != asset)
                Debug.LogWarning($"[Jolt] Physics materials '{NameOf(other.Asset)}' and '{asset.name}' share the unique name '{uniqueName}'. Finding by name returns the first one; give each material its own name.", asset);
            else
                ByName[uniqueName] = entry;

            if (ByID.TryGetValue(id, out other) && other.Asset != asset)
                Debug.LogWarning($"[Jolt] Physics materials '{NameOf(other.Asset)}' and '{asset.name}' have the same stable ID {id}. Rename one of them.", asset);
            else
                ByID[id] = entry;

            Dictionary<IntPtr, Entry> byHandle = new(Volatile.Read(ref _byHandle)) { [native.Handle] = entry };
            Volatile.Write(ref _byHandle, byHandle);

            return native;
        }

        /// <summary>Pushes an asset's current values to its native material and to running contacts.</summary>
        internal static void Refresh(PhysicsMaterialAsset asset)
        {
            if (!asset || !ByAsset.TryGetValue(asset, out Entry entry))
                return;

            entry.CopyFrom(asset);
            if (entry.Native is { IsNull: false })
                entry.Native.DebugColor = asset.DebugColor;
        }

        /// <summary>Subscribes the combine hook to the running world, once per world. Called when Jolt initializes.</summary>
        internal static void HookContacts()
        {
            if (!Jolt.IsInitialized)
                return;

            PhysicsSystem system = Jolt.PhysicsSystem;
            if (ReferenceEquals(system, _hookedSystem))
                return;

            UnhookContacts();
            _hookedSystem = system;

            // Subscribed first so later handlers see the combined values. It does nothing while the native
            // combine is on or no material is in use.
            system.OnContactAdded += ApplyMaterials;
            system.OnContactPersisted += ApplyMaterials;

            TryEnableNativeCombine();
        }

        // Turned on once a material is in use. Pairs without a custom material keep Jolt's defaults anyway.
        private static void TryEnableNativeCombine()
        {
            if (_nativeCombine || !_inUse || !_hasNativeSurface || !AllowNativeCombine || _hookedSystem == null)
                return;

            try
            {
                _hookedSystem.SetMaterialCombineEnabled(true);
                _nativeCombine = true;
            }
            catch (EntryPointNotFoundException)
            {
                _hasNativeSurface = false;
                Debug.LogWarning("[Jolt] The native library has no material combine exports; physics materials use the managed contact handler.");
            }
        }

        private static void UnhookContacts()
        {
            if (_hookedSystem == null)
                return;

            if (_nativeCombine && !_hookedSystem.IsNull)
                _hookedSystem.SetMaterialCombineEnabled(false);

            _hookedSystem.OnContactAdded -= ApplyMaterials;
            _hookedSystem.OnContactPersisted -= ApplyMaterials;

            _nativeCombine = false;
            _hookedSystem = null;
        }

        private static void Shutdown()
        {
            UnhookContacts();

            // Shapes hold their own references, so releasing ours never frees a material a shape still uses.
            foreach (Entry entry in ByAsset.Values)
                entry.Native?.Dispose();

            ByAsset.Clear();
            ByName.Clear();
            ByID.Clear();
            Volatile.Write(ref _byHandle, new Dictionary<IntPtr, Entry>());
            _inUse = false;
        }

        private static string NameOf(PhysicsMaterialAsset asset) => asset ? asset.name : "<destroyed>";

        #endregion

        #region Contact Hook

        // Runs on Jolt worker threads with all bodies locked, so use the no-lock body interface only.
        private static void ApplyMaterials(PhysicsSystem system, in BodyID body1, in BodyID body2, in ContactManifold manifold, ref ContactSettings settings)
        {
            if (!_inUse || _nativeCombine || settings.IsSensor)
                return;

            Dictionary<IntPtr, Entry> map = Volatile.Read(ref _byHandle);
            if (map.Count == 0)
                return;

            try
            {
                BodyInterface bodies = system.BodyInterfaceNoLock;
                Entry m1 = Resolve(map, bodies, body1, manifold.SubShapeID1);
                Entry m2 = Resolve(map, bodies, body2, manifold.SubShapeID2);

                if (m1 == null && m2 == null)
                    return;

                float friction1 = m1?.Friction ?? bodies.GetFriction(body1);
                float friction2 = m2?.Friction ?? bodies.GetFriction(body2);
                float restitution1 = m1?.Restitution ?? bodies.GetRestitution(body1);
                float restitution2 = m2?.Restitution ?? bodies.GetRestitution(body2);

                JoltMaterialCombine frictionMode = PhysicsMaterialAsset.CombineModes(
                    m1?.FrictionCombine ?? JoltMaterialCombine.Average,
                    m2?.FrictionCombine ?? JoltMaterialCombine.Average);

                JoltMaterialCombine bounceMode = PhysicsMaterialAsset.CombineModes(
                    m1?.BounceCombine ?? JoltMaterialCombine.Average,
                    m2?.BounceCombine ?? JoltMaterialCombine.Average);

                settings.CombinedFriction = PhysicsMaterialAsset.Combine(friction1, friction2, frictionMode);
                settings.CombinedRestitution = PhysicsMaterialAsset.Combine(restitution1, restitution2, bounceMode);
            }
            catch (Exception ex)
            {
                // Never let an exception unwind into native code.
                Debug.LogException(ex);
            }
        }

        private static Entry Resolve(Dictionary<IntPtr, Entry> map, BodyInterface bodies, BodyID bodyID, SubShapeID subShapeID)
        {
            Shape shape = bodies.GetShape(bodyID);
            if (shape is null || shape.IsNull)
                return null;

            PhysicsMaterial material = shape.GetMaterial(subShapeID);
            if (material is null || material.IsNull)
                return null;

            return map.TryGetValue(material.Handle, out Entry entry) ? entry : null;
        }

        #endregion
    }
}
