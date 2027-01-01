using System;
using System.Runtime.InteropServices;

namespace Jolt.Physics
{
    /// <summary>
    /// Base class for the managed side of a Jolt listener or filter, such as a contact listener or body filter.
    /// It pins itself with a GCHandle so native callbacks can find it again through their user data pointer.
    /// Call <see cref="Dispose"/> once the native object no longer calls back, or the listener is never collected.
    /// </summary>
    public abstract class NativeListener : IDisposable
    {
        private static class Registered<T> { public static bool Value; }

        private GCHandle _selfHandle;

        internal IntPtr UserData => GCHandle.ToIntPtr(_selfHandle);

        /// <summary>Pins this listener and makes sure its native callbacks are registered.</summary>
        protected NativeListener()
        {
            _selfHandle = GCHandle.Alloc(this);
            EnsureProcsRegistered();
        }

        /// <summary>
        /// Registers the static native callbacks for this listener type. Called from the constructor of every
        /// instance, so use <see cref="TryRegister{T}"/> to do the real work only once per type.
        /// </summary>
        protected abstract void EnsureProcsRegistered();

        /// <summary>
        /// Returns true the first time it is called for <typeparamref name="T"/> and false after that. Wrap
        /// one-time callback registration in it.
        /// </summary>
        protected static bool TryRegister<T>()
        {
            if (Registered<T>.Value) return false;

            Registered<T>.Value = true;
            return true;
        }

        /// <summary>Turns the user data pointer a native callback receives back into the listener that owns it.</summary>
        protected static T Recover<T>(IntPtr userData) where T : NativeListener 
            => (T)GCHandle.FromIntPtr(userData).Target;

        /// <summary>
        /// Calls every handler of a filter event and returns 1 only when all of them return true, or when there
        /// are no handlers. Returns 0 otherwise. The byte result is what the native side expects.
        /// </summary>
        protected static byte InvokeFilter<T>(Func<T, bool> evt, T arg)
        {
            if (evt == null) return 1;

            bool result = true;
            foreach (Func<T, bool> h in evt.GetInvocationList())
                result &= h(arg);

            return result ? (byte)1 : (byte)0;
        }

        /// <summary>Releases the GCHandle that keeps this listener alive for native callbacks.</summary>
        public virtual void Dispose()
        {
            if (_selfHandle.IsAllocated)
                _selfHandle.Free();
        }
    }
}