using System;
using System.Diagnostics;

namespace Jolt.Physics
{
    /// <summary>
    /// A <see cref="NativeHandle{T}"/> whose instances live for one scope. Acquire it, use it
    /// briefly and dispose it. The generator roots scope objects such as body locks here, as listed in
    /// <c>JoltCAPI-Temporary.json</c>, instead of on plain <see cref="NativeHandle{T}"/>. That way the
    /// type itself says it must be disposed promptly, and an application-owned tracker can observe
    /// leaks.
    /// This base deliberately knows nothing about trackers. It owns no lifetime policy, clock, logging
    /// or registry. Its only coupling to a tracker is the single static
    /// <see cref="TemporaryHandles.Constructed"/> notification, raised once per construction.
    /// Write your own tracker with whatever storage, expiry policy, logging and sweeping you need, and
    /// subscribe to that event. Nothing here dictates its design. Disposal is always the caller's
    /// responsibility, through a <c>using</c> scope or an explicit <see cref="NativeHandle.Dispose()"/>.
    /// </summary>
    public abstract unsafe class TemporaryHandle<T> : NativeHandle<T>, ITemporaryHandle
        where T : unmanaged
    {
        /// <summary>Monotonic <see cref="Stopwatch.GetTimestamp()"/> stamp captured at
        /// construction. Unlike a frame counter it works on any thread, which matters because Jolt
        /// touches handles off the main thread. Convert deltas with <see cref="Stopwatch.Frequency"/>.
        /// The tracker defines the expiry policy.</summary>
        public long CreatedTimestamp { get; }

        /// <summary>Creates the handle with no native pointer yet, stamps it and notifies trackers.</summary>
        protected TemporaryHandle()
        {
            CreatedTimestamp = Stopwatch.GetTimestamp();
            TemporaryHandles.NotifyConstructed(this);
        }

        /// <summary>Wraps a native pointer, stamps it and notifies trackers.</summary>
        /// <param name="handle">The native pointer.</param>
        /// <param name="ownsHandle">True when disposing this wrapper should free the native object.</param>
        protected TemporaryHandle(IntPtr handle, bool ownsHandle = true) : base(handle, ownsHandle)
        {
            CreatedTimestamp = Stopwatch.GetTimestamp();
            TemporaryHandles.NotifyConstructed(this);
        }

        /// <summary>A short label for leak reports, the type name and native address by default.</summary>
        public virtual string Describe() => $"{GetType().Name}(0x{Handle.ToInt64():X})";
    }

    /// <summary>Minimal abstraction a tracker can hold without referencing the generic type.
    /// <see cref="NativeHandle.IsDisposed"/> is inherited and satisfies this implicitly.</summary>
    public interface ITemporaryHandle
    {
        /// <summary>True once the handle has been disposed.</summary>
        bool IsDisposed { get; }

        /// <summary>The <see cref="Stopwatch.GetTimestamp()"/> value taken when the handle was created.</summary>
        long CreatedTimestamp { get; }

        /// <summary>A short label for leak reports.</summary>
        string Describe();
    }

    /// <summary>
    /// The only link between <see cref="TemporaryHandle{T}"/> and an application-owned tracker.
    /// It is non-generic on purpose, so a single subscription observes every closed generic such as
    /// <c>TemporaryHandle&lt;JPH_BodyLockRead&gt;</c> and <c>TemporaryHandle&lt;JPH_BodyLockWrite&gt;</c>.
    /// It holds no state and makes no policy decisions. Subscribe your own tracker to
    /// <see cref="Constructed"/> from your bootstrapper. With no subscriber it costs nothing and does nothing.
    /// </summary>
    public static class TemporaryHandles
    {
        /// <summary>Raised once, on the constructing thread, for every TemporaryHandle created.
        /// Keep handlers cheap and make sure they do not throw. Your tracker decides what to store, when
        /// something has expired, and whether and how to warn. Use weak references and never keep a handle
        /// or its native memory alive. Never dispose automatically. Freeing a native handle that is still
        /// referenced is a use after free, which is strictly worse than the leak it would hide.</summary>
        public static event Action<ITemporaryHandle> Constructed;

        internal static void NotifyConstructed(ITemporaryHandle handle) =>
            Constructed?.Invoke(handle);
    }
}
