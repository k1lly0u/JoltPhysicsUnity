using System;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Base class for components that own a native Jolt object, such as bodies, shapes and constraints. It ties the
    /// native object to the Unity lifecycle. The object is created in Awake, enabled and disabled with the component
    /// and destroyed in OnDestroy. An object left over from a physics world that has since shut down is never used
    /// again.
    /// </summary>
    /// <typeparam name="T">The native wrapper type this component owns.</typeparam>
    public abstract class NativeBehaviour<T> : MonoBehaviour where T : NativeHandle
    {
        private T _t;

        // Generation of the world the native object was created in. A component can outlive its world, through
        // Jolt.Shutdown while it is alive or play mode without domain reload. It must never use its handle in the
        // next world, so every access checks this against the running world.
        private int _worldGeneration;

        internal T NativeObject => IsValid ? _t : null;

        /// <summary>True when the native object exists and belongs to the physics world that is running now.</summary>
        protected bool IsValid => _t is { IsNull: false } && PhysicsWorld.IsCurrentGeneration(_worldGeneration);

        /// <summary>Generation of the world the native object belongs to, or 0 when there is none.</summary>
        protected int WorldGeneration => _t != null ? _worldGeneration : 0;

        #region Unity

        /// <summary>
        /// When true the native object is not created in Awake. It is created lazily on the
        /// first <see cref="GetOrCreateNative"/> call. Used by types such as shapes whose
        /// creation order is driven by their consumers rather than by Unity's lifecycle.
        /// </summary>
        protected virtual bool DeferNativeCreation => false;

        private bool _creating;

        /// <summary>
        /// Creates the native object, unless creation is deferred, it already exists or Jolt is not initialized.
        /// Call the base when you override it.
        /// </summary>
        protected virtual void Awake()
        {
            ForgetStaleNative();

            if (DeferNativeCreation || IsValid || !Jolt.IsInitialized)
                return;

            CreateNative();
        }

        /// <summary>Calls <see cref="NativeEnable"/> when the native object is valid. Call the base when you override it.</summary>
        protected virtual void OnEnable()
        {
            ForgetStaleNative();

            if (!IsValid || !Jolt.IsInitialized)
                return;

            NativeEnable();
        }

        /// <summary>Calls <see cref="NativeDisable"/> when the native object is valid. Call the base when you override it.</summary>
        protected virtual void OnDisable()
        {
            if (!IsValid || !Jolt.IsInitialized)
                return;

            NativeDisable();
        }

        /// <summary>
        /// Calls <see cref="NativeDestroy"/> and forgets the native object. When its world is already gone the object
        /// is dropped without any native call. Call the base when you override it.
        /// </summary>
        protected virtual void OnDestroy()
        {
            if (!IsValid || !Jolt.IsInitialized)
            {
                // Its world is gone, so drop the wrapper without releasing anything natively.
                ForgetStaleNative(force: true);
                return;
            }

            NativeDestroy();
            _t = null;
            _worldGeneration = 0;
        }

        #endregion

        #region Native Factory

        /// <summary>
        /// Creates and returns the native object. Return null when it cannot be created, for example because a
        /// required setting is missing.
        /// </summary>
        protected abstract T NativeCreate();

        /// <summary>
        /// Returns the native object, creating it on first access. For deferred-creation types
        /// the first consumer triggers creation, which may recursively create dependencies.
        /// Returns null if Jolt is not initialized.
        /// </summary>
        protected T GetOrCreateNative()
        {
            if (IsValid)
                return _t;

            ForgetStaleNative();

            if (!Jolt.IsInitialized)
                return null;

            if (_creating)
                throw new InvalidOperationException($"{GetType().Name} on '{name}': cyclic native creation detected.");

            CreateNative();
            return _t;
        }

        private void CreateNative()
        {
            _creating = true;
            try
            {
                _worldGeneration = PhysicsWorld.CurrentGeneration;
                _t = NativeCreate();

                if (_t == null)
                    _worldGeneration = 0;

                OnPostCreate();
            }
            finally
            {
                _creating = false;
            }

            if (_t != null && this is not PhysicsShape)
                PhysicsShape.RefreshCollidersUnder(this);
        }

        /// <summary>
        /// Drops a native object that belongs to a world that is no longer running. Its native memory is
        /// leaked rather than released, because releasing it could free whatever the new world placed there.
        /// </summary>
        private void ForgetStaleNative(bool force = false)
        {
            if (_t == null || (!force && IsValid))
                return;

            if (!force && _t.IsNull)
            {
                _t = null;
                _worldGeneration = 0;
                return;
            }

            T stale = _t;
            _t = null;
            _worldGeneration = 0;
            OnNativeForgotten();
            stale.ReleaseOwnership();
            stale.Dispose();
        }

        /// <summary>Called when a native object from a world that is gone is dropped without being destroyed.</summary>
        protected virtual void OnNativeForgotten()
        {
        }

        /// <summary>Called right after <see cref="NativeCreate"/>, even when it returned null.</summary>
        protected virtual void OnPostCreate()
        {
        }

        /// <summary>Puts the native object into the simulation, for example by adding a body to the world.</summary>
        protected abstract void NativeEnable();

        /// <summary>Takes the native object out of the simulation without destroying it.</summary>
        protected abstract void NativeDisable();

        /// <summary>Destroys the native object. Called from OnDestroy while its world is still running.</summary>
        protected abstract void NativeDestroy();

        #endregion
    }
}
