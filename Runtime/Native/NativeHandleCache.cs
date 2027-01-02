#nullable enable annotations
using System;
using System.Collections.Generic;

namespace Jolt.Physics
{
    internal static class NativeHandleCache
    {
        private static readonly object Sync = new();
        private static readonly Dictionary<IntPtr, WeakReference> Cache = new();

        internal static void Register(IntPtr handle, NativeHandle instance)
        {
            if (instance is null || instance.Handle == IntPtr.Zero)
            {
                return;
            }

            NativeHandle? objectToDispose = null;

            IntPtr key = instance.Handle;
            lock (Sync)
            {
                try
                {
                    if (Cache.TryGetValue(key, out WeakReference weak) && weak.Target is NativeHandle { IsDisposed: false } obj)
                    {
                        #if DEBUG
                        if (obj.OwnsHandle)
                        {
                            // A mostly recoverable error. A managed object still exists, so maybe the native object is dead.
                            throw new InvalidOperationException(
                                $"A managed object already exists for the specified native object. " +
                                $"H: {handle.ToString("x")} Type: ({obj.GetType()}, {instance.GetType()})");
                        }
                        #endif

                        objectToDispose = obj;
                    }

                    Cache[key] = new WeakReference(instance);
                }
                finally{}
            }

            objectToDispose?.Dispose();
        }

        internal static void Remove(IntPtr handle, NativeHandle instance)
        {
            if (handle == IntPtr.Zero)
            {
                return;
            }

            lock (Sync)
            {
                try
                {
                    bool exists = Cache.TryGetValue(handle, out WeakReference weak);
                    if (exists && (!weak!.IsAlive || weak.Target == instance))
                    {
                        Cache.Remove(handle);
                    }
                    #if DEBUG
                    else
                    {
                        InvalidOperationException? ex = null;
                        if (!exists)
                        {
                            // The object may have been replaced.
                            if (!instance.IsDisposed)
                            {
                                // A recoverable error. There was no object there, but this one is still alive.
                                ex = new InvalidOperationException(
                                    $"A managed object did not exist for the specified native object. " +
                                    $"H: {handle.ToString("x")} Type: {instance.GetType()}");
                            }
                        }
                        else if (weak.Target! is NativeHandle o && o != instance)
                        {
                            // There was an object in the dictionary, but it was not this object.
                            if (!instance.IsDisposed)
                            {
                                // A recoverable error. A new living object is there, but this one is still alive.
                                ex = new InvalidOperationException(
                                    $"Trying to remove a different object with the same native handle. " +
                                    $"H: {handle.ToString("x")} Type: ({o.GetType()}, {instance.GetType()})");
                            }
                        }

                        if (ex != null)
                        {
                            if (!instance.FromFinalizer)
                                throw ex;
                        }
                    }
                    #endif
                }
                finally{}
            }
        }

        internal static T FromHandle<T>(IntPtr handle, Func<IntPtr, T> factory) where T : NativeHandle
        {
            if (handle == IntPtr.Zero)
            {
                return default!;
            }

            if (factory is null)
            {
                throw new ArgumentNullException(nameof(factory));
            }

            lock (Sync)
            {
                try
                {
                    if (TryGetAlive<T>(handle, out T existing) && existing != null)
                    {
                        return existing;
                    }

                    T created = factory(handle);
                    if (created is null)
                    {
                        throw new InvalidOperationException($"Factory for {typeof(T).Name} returned null for handle {handle}.");
                    }

                    if (created.Handle != IntPtr.Zero && created.Handle != handle)
                    {
                        throw new InvalidOperationException($"Factory created {created.GetType().Name} for mismatched handle {created.Handle} (expected {handle}).");
                    }

                    Cache[handle] = new WeakReference(created);
                    return created;
                }
                finally{}
            }
        }

        private static bool TryGetAlive<T>(IntPtr handle, out T instance) where T : NativeHandle
        {
            if (Cache.TryGetValue(handle, out WeakReference weak) && weak.IsAlive)
            {
                // A wrapper that is being disposed is about to lose its pointer, so it counts as gone.
                if (weak.Target is T { IsDisposed: false } t)
                {
                    instance = t;
                    return true;
                }

                #if DEBUG
                if (weak.Target is NativeHandle obj)
                {
                    if (!obj.IsDisposed && obj.OwnsHandle)
                    {
                        throw new InvalidOperationException(
                            $"A managed object exists for the handle, but is not the expected type. " +
                            $"H: {handle.ToString("x")} Type: ({obj.GetType()}, {typeof(T)})");
                    }
                }
                else if (weak.Target is { } o)
                {
                    throw new InvalidOperationException(
                        $"An unknown object exists for the handle when trying to fetch an instance. " +
                        $"H: {handle:x} Type: ({o.GetType()}, {typeof(T)})");
                }
                #endif
            }

            Cache.Remove(handle);
            instance = default!;
            return false;
        }
    }
}
