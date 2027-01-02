using System;
using System.Threading;

namespace Jolt.Physics
{
    /// <summary>
    /// A <see cref="NativeHandle"/> for a native object of type <typeparamref name="T"/>. Every Jolt wrapper class,
    /// such as Shape, Body settings or PhysicsSystem, derives from it.
    /// </summary>
    public abstract unsafe class NativeHandle<T> : NativeHandle where T : unmanaged
    {
        /// <summary>Creates the wrapper with no native pointer yet. The derived class sets <see cref="NativeHandle.Handle"/>.</summary>
        protected NativeHandle() : base()
        {
        }

        /// <summary>Wraps an existing native pointer.</summary>
        /// <param name="handle">The native pointer.</param>
        /// <param name="ownsHandle">True when disposing this wrapper should free the native object.</param>
        protected NativeHandle(IntPtr handle, bool ownsHandle = true) : base(handle, ownsHandle)
        {
        }

        /// <summary>Gives the typed native pointer, for passing straight to native calls.</summary>
        public static implicit operator T*(NativeHandle<T> h) => (T*)h.Handle;
    }

    /// <summary>
    /// Base class for every managed wrapper around a native Jolt object. It holds the native pointer, frees the
    /// object on <see cref="Dispose"/> when it owns it, and registers the pointer so the same native object always
    /// maps back to the same wrapper. Dispose wrappers you create. The finalizer is only a safety net.
    /// </summary>
    public abstract class NativeHandle : IDisposable
    {
        private IntPtr _handle;
        private int _isDisposed;

        /// <summary>
        /// The native pointer, or IntPtr.Zero once disposed. Setting it registers the new pointer in the handle cache,
        /// and setting zero removes the old one.
        /// </summary>
        public IntPtr Handle
        {
            get => _handle;
            protected set
            {
                if (value == IntPtr.Zero)
                {
                    NativeHandleCache.Remove(_handle, this);
                    _handle = value;
                }
                else
                {
                    _handle = value;
                    NativeHandleCache.Register(_handle, this);
                }
            }
        }

        /// <summary>
        /// True when this wrapper frees the native object on dispose. Wrappers for objects borrowed from Jolt, such
        /// as a shape returned by a getter, do not own them.
        /// </summary>
        public bool OwnsHandle { get; private set; } = true;

        /// <summary>True when there is no native pointer.</summary>
        public bool IsNull => Handle == IntPtr.Zero;

        /// <summary>True once <see cref="Dispose"/> has run or the finalizer has cleaned up.</summary>
        public bool IsDisposed => _isDisposed != 0;

        /// <summary>
        /// True while the finalizer is running. Native cleanup can check it to skip work that is only safe on the
        /// main thread.
        /// </summary>
        public bool FromFinalizer { get; private set; }

        /// <summary>Creates the wrapper with no native pointer yet. The derived class sets <see cref="Handle"/>.</summary>
        protected NativeHandle(){}

        /// <summary>Wraps an existing native pointer.</summary>
        /// <param name="handle">The native pointer.</param>
        /// <param name="ownsHandle">True when disposing this wrapper should free the native object.</param>
        protected NativeHandle(IntPtr handle, bool ownsHandle = true)
        {
            OwnsHandle = ownsHandle;
            Handle = handle;
        }

        ~NativeHandle()
        {
            FromFinalizer = true;
            Dispose(disposing: false);
        }

        /// <summary>
        /// Stops this wrapper from freeing the native object. Use it after handing ownership to Jolt or to another
        /// wrapper. The wrapper stays usable.
        /// </summary>
        public void ReleaseOwnership()
        {
            OwnsHandle = false;
        }

        /// <summary>Gives up ownership, then disposes the wrapper without freeing the native object.</summary>
        public void ReleaseOwnershipAndDispose()
        {
            OwnsHandle = false;
            Dispose();
        }

        /// <summary>
        /// Frees the native object if this wrapper owns it and clears <see cref="Handle"/>. Safe to call more than once.
        /// </summary>
        public void Dispose()
        {
            DisposeInternal();
        }

        private void DisposeInternal()
        {
            Dispose(disposing: true);
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Runs the dispose logic once. Calls <see cref="DisposeManaged"/> when <paramref name="disposing"/> is true,
        /// then removes the wrapper from the handle cache, then calls <see cref="DisposeNative"/> when there is a pointer
        /// this wrapper owns.
        /// </summary>
        /// <param name="disposing">True from <see cref="Dispose"/>, false from the finalizer.</param>
        protected virtual void Dispose(bool disposing)
        {
            if (Interlocked.Exchange(ref _isDisposed, 1) != 0)
                return;

            if (disposing)
                DisposeManaged();

            // Leave the cache before the native object goes. Another thread may get the same address for a new object as
            // soon as it is freed, and must not find this wrapper there.
            NativeHandleCache.Remove(_handle, this);

            if (_handle != IntPtr.Zero && OwnsHandle)
                DisposeNative();

            // Not through Handle: the cache entry for this address may already belong to another wrapper.
            _handle = IntPtr.Zero;
        }

        /// <summary>Override to release managed resources. Not called from the finalizer.</summary>
        protected virtual void DisposeManaged()
        {
        }

        /// <summary>
        /// Override to free the native object. Only called when the wrapper owns a non-null pointer, and possibly
        /// from the finalizer thread, so check <see cref="FromFinalizer"/> before doing anything thread-sensitive.
        /// </summary>
        protected virtual void DisposeNative()
        {
        }

        /// <summary>
        /// True when the wrapper exists, is not disposed and has a native pointer, so you can write <c>if (shape)</c>
        /// as you would with a Unity object.
        /// </summary>
        public static implicit operator bool(NativeHandle h) => h is not null && !h.IsDisposed && !h.IsNull;
    }

    /// <summary>Extension methods for <see cref="NativeHandle"/>.</summary>
    public static class NativeHandleExtensions
    {
        /// <summary>Reinterprets the wrapper's native pointer as a pointer to <typeparamref name="TNative"/>.</summary>
        public static unsafe TNative* As<TNative>(this NativeHandle h) where TNative : unmanaged => (TNative*)h.Handle;
    }
}
