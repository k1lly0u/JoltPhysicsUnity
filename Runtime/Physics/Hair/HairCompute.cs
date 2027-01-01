using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// The compute system every <see cref="PhysicsHair"/> runs on. It holds Jolt's CPU compute backend, which has the
    /// hair shaders compiled as C++ into the native library, one queue and the hair shaders. It is created on first
    /// use and released when Jolt shuts down. The simulation runs on the main thread inside the physics tick, so it
    /// needs no GPU and works on every platform.
    /// </summary>
    public static class HairCompute
    {
        private static ComputeSystem _system;
        private static ComputeQueue _queue;
        private static HairShaders _shaders;
        private static bool _failed;
        private static bool _hooked;

        /// <summary>True once the compute system exists and every hair shader is available.</summary>
        public static bool IsAvailable => _shaders != null && !_shaders.IsDisposed;

        /// <summary>Jolt's CPU compute system. Null until <see cref="EnsureCreated"/> succeeds and after Jolt shuts down.</summary>
        public static ComputeSystem System => _system;
        /// <summary>The compute queue every hair instance submits its work to. Null until <see cref="EnsureCreated"/> succeeds.</summary>
        public static ComputeQueue Queue => _queue;
        /// <summary>The compiled hair shaders shared by all hair instances. Null until <see cref="EnsureCreated"/> succeeds.</summary>
        public static HairShaders Shaders => _shaders;

        /// <summary>
        /// Creates the CPU compute system on first use. Returns false and logs once when Jolt is not running or the
        /// native library was built without CPU compute.
        /// </summary>
        public static bool EnsureCreated()
        {
            if (IsAvailable)
                return true;

            if (_failed || !Jolt.IsInitialized)
                return false;

            if (!_hooked)
            {
                Jolt.OnShutdown += Release;
                _hooked = true;
            }

            _system = ComputeSystem.CreateCPU();
            if (_system == null || _system.IsNull)
            {
                Fail("the native library was built without CPU compute (JPH_USE_CPU_COMPUTE)");
                return false;
            }

            _queue = _system.CreateComputeQueue();
            _shaders = HairShaders.Create(_system);

            if (_queue == null || _queue.IsNull || _shaders == null || !_shaders.AllValid())
            {
                Fail("the hair compute shaders could not be created");
                return false;
            }

            return true;
        }

        private static void Fail(string reason)
        {
            Debug.LogError($"[Jolt] Hair is unavailable: {reason}.");
            Release();
            _failed = true;
        }

        /// <summary>Releases the compute system. Hair instances keep their own references to their buffers.</summary>
        public static void Release()
        {
            _shaders?.Dispose();
            _queue?.Dispose();
            _system?.Dispose();
            _shaders = null;
            _queue = null;
            _system = null;
            _failed = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            // In play mode without domain reload the previous session's handles died with its native shutdown, so
            // drop the wrappers without touching native memory.
            _shaders?.ReleaseOwnershipAndDispose();
            _queue?.ReleaseOwnershipAndDispose();
            _system?.ReleaseOwnershipAndDispose();
            _shaders = null;
            _queue = null;
            _system = null;
            _failed = false;
            _hooked = false;
        }
    }
}
