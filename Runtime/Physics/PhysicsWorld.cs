using System;
using Jolt.Physics.Configuration;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

#if JOLT_DOUBLE_PRECISION
using JoltRVec3 = Unity.Mathematics.double4;
#else
using JoltRVec3 = Unity.Mathematics.float4;
#endif

namespace Jolt.Physics
{
    /// <summary>
    /// One running Jolt simulation. It owns the native physics system, job system and temp allocator, steps the
    /// simulation from Unity's FixedUpdate and writes the results back to Transforms. <see cref="Jolt.Initialize"/>
    /// creates it and <see cref="Jolt.PhysicsWorld"/> returns the running one, so you rarely create one yourself.
    /// </summary>
    public class PhysicsWorld : IDisposable
    {
        private readonly JoltConfiguration _configuration;

        private PhysicsSystem _physicsSystem;
        private JobSystem _jobSystem;
        private TempAllocator _tempAllocator;

        // Bodies whose transform is written from the simulation, such as dynamic and kinematic bodies, characters
        // and ragdolls.
        private PhysicsTransformSync _transformSync;

        // Static bodies and implicit static colliders. They are never written, only checked for script moves.
        private PhysicsTransformSync _staticSync;

        private static int _lastGeneration;

        /// <summary>
        /// Called before the physics update, right after the <see cref="IPhysicsTick"/> objects got their pre call.
        /// Handlers are removed whenever the world is disposed. For scripts, <see cref="PhysicsTickBehaviour"/> is
        /// simpler.
        /// </summary>
        public static event Action<float> OnPrePhysicsTick;

        /// <summary>
        /// Called directly after Jolt's physics update, before the <see cref="IPhysicsTick"/> objects. Handlers are
        /// removed whenever the world is disposed.
        /// </summary>
        public static event Action<float> OnPhysicsTick;

        /// <summary>
        /// Called after Jolt's physics update, once the changed transforms have been applied, before the
        /// <see cref="IPhysicsTick"/> objects. Handlers are removed whenever the world is disposed.
        /// </summary>
        public static event Action<float> OnPostPhysicsTick;

        /// <summary>True while the world has a physics system and job system, which means it has not been disposed.</summary>
        public bool IsInitialized => _physicsSystem != null && _jobSystem != null;

        /// <summary>The native physics system this world steps. Null after <see cref="Dispose"/>.</summary>
        public PhysicsSystem PhysicsSystem => _physicsSystem;

        /// <summary>
        /// The scratch allocator handed to Jolt for each step. Its size comes from the configuration. Pass it to Jolt
        /// calls that ask for a temp allocator.
        /// </summary>
        public TempAllocator TempAllocator => _tempAllocator;

        /// <summary>The configuration this world was created from.</summary>
        public JoltConfiguration Configuration => _configuration;

        /// <summary>
        /// Unique, increasing number of this world, never 0. Components remember the generation they created
        /// their native objects in and ignore those objects once a different world is running.
        /// </summary>
        public int Generation { get; }

        /// <summary>Generation of the running world, or 0 when no world is running.</summary>
        public static int CurrentGeneration => Jolt.IsInitialized ? Jolt.PhysicsWorld.Generation : 0;

        /// <summary>True when <paramref name="generation"/> is the generation of the running world.</summary>
        public static bool IsCurrentGeneration(int generation) => generation != 0 && generation == CurrentGeneration;

        static PhysicsWorld()
        {
            // Handlers left on these static events would point into a destroyed world, for example in play mode
            // without domain reload, or after Jolt.Shutdown followed by a new world.
            Jolt.OnShutdown += ClearStaticEvents;
        }

        /// <summary>
        /// Creates the native physics system from <paramref name="configuration"/> and hooks the world into Unity's
        /// player loop so it steps every FixedUpdate. Each new world gets a new <see cref="Generation"/>.
        /// </summary>
        public PhysicsWorld(JoltConfiguration configuration)
        {
            Generation = ++_lastGeneration;

            _configuration = configuration;
            _jobSystem = JobSystemThreadPool.Create(configuration.MaxJobs, configuration.MaxBarriers, -1);

            // Jolt's plain TempAllocatorImpl aborts the process when a step needs more than its size. This one uses
            // malloc for the overflow instead, which is slower but keeps the game running.
            _tempAllocator = TempAllocatorImplWithMallocFallback.Create(configuration.TempAllocatorSize);

            _physicsSystem = PhysicsSystem.Create();
            _physicsSystem.Initialize(configuration);

            _transformSync = new PhysicsTransformSync(readsBodies: true);
            _staticSync = new PhysicsTransformSync(readsBodies: false, initialCapacity: 64);

            InjectPlayerLoop();
        }

        /// <summary>
        /// Takes the world out of the player loop, clears the static tick events and frees every native object it owns.
        /// </summary>
        public void Dispose()
        {
            RemoveFromPlayerLoop();
            ClearStaticEvents();

            _transformSync?.Dispose();
            _staticSync?.Dispose();
            _physicsSystem?.Dispose();
            _jobSystem?.Dispose();
            _tempAllocator?.Dispose();

            _transformSync = null;
            _staticSync = null;
            _physicsSystem = null;
            _jobSystem = null;
            _tempAllocator = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearStaticEvents()
        {
            OnPrePhysicsTick = null;
            OnPhysicsTick = null;
            OnPostPhysicsTick = null;
        }

        #region Physics Tick Registration

        /// <summary>
        /// Calls the methods of <paramref name="tick"/> at every physics step until <see cref="UnregisterTick"/>. Use
        /// it for classes that cannot inherit from <see cref="PhysicsTickBehaviour"/>, which does this for you. A
        /// MonoBehaviour usually registers in OnEnable and unregisters in OnDisable. The order comes from the
        /// DefaultExecutionOrder attribute of the tick's class, 0 without one. Unlike the static tick events, the
        /// registration is kept when <see cref="Jolt.Reinitialize"/> replaces the world, and it works before any world
        /// is running. Registering an object twice does nothing.
        /// </summary>
        public static void RegisterTick(IPhysicsTick tick) => PhysicsTickRegistry.Register(tick, null);

        /// <summary>
        /// Like <see cref="RegisterTick(IPhysicsTick)"/>, with an explicit order. Lower orders are called first, and
        /// ticks with the same order are called in the order they were registered. Registering an object again with a
        /// different order moves it.
        /// </summary>
        public static void RegisterTick(IPhysicsTick tick, int order) => PhysicsTickRegistry.Register(tick, order);

        /// <summary>
        /// Stops the calls to <paramref name="tick"/>. Takes effect at once, also in the middle of a step. Does nothing
        /// when it is not registered.
        /// </summary>
        public static void UnregisterTick(IPhysicsTick tick) => PhysicsTickRegistry.Unregister(tick);

        /// <summary>True while <paramref name="tick"/> is registered for physics tick calls.</summary>
        public static bool IsTickRegistered(IPhysicsTick tick) => PhysicsTickRegistry.IsRegistered(tick);

        #endregion

        #region Transform Sync

        /// <summary>
        /// Registers a body whose Transform is written from the simulation every physics step, in
        /// <see cref="BodySyncMode.WriteOnly"/> without interpolation.
        /// </summary>
        public void RegisterBody(IBodyTransformSync physicsBody) => RegisterBody(physicsBody, BodySyncMode.WriteOnly, false);

        /// <summary>Registers a body with the transform sync in <paramref name="mode"/>. Re-registering changes its mode.</summary>
        public void RegisterBody(IBodyTransformSync physicsBody, BodySyncMode mode, bool interpolate)
        {
            if (physicsBody == null || _transformSync == null)
                return;

            // Registering again in the same set updates the mode in place and keeps the per-body state.
            if (mode == BodySyncMode.Static)
            {
                _transformSync.Unregister(physicsBody);
                _staticSync.Register(physicsBody, mode, false);
            }
            else
            {
                _staticSync.Unregister(physicsBody);
                _transformSync.Register(physicsBody, mode, interpolate);
            }
        }

        /// <summary>Stops writing the body's Transform from the simulation. Does nothing when it is not registered.</summary>
        public void UnregisterBody(IBodyTransformSync physicsBody)
        {
            if (physicsBody == null || _transformSync == null)
                return;

            _transformSync.Unregister(physicsBody);
            _staticSync.Unregister(physicsBody);
        }

        /// <summary>
        /// Turns on the scale watch for a body registered as <see cref="BodySyncMode.Static"/>. When its Transform's
        /// world scale changes, the body is passed to <see cref="PhysicsShape"/> before the next step to rebuild its shape.
        /// </summary>
        internal void WatchStaticScale(IBodyTransformSync physicsBody, bool watch)
        {
            if (physicsBody != null && _staticSync != null)
                _staticSync.SetWatchScale(physicsBody.BodyID, watch);
        }

        /// <summary>Queues a kinematic target that the body moves to during the next physics step, like MovePosition and MoveRotation.</summary>
        public void SetKinematicTarget(BodyID bodyID, in JoltRVec3 position, in quaternion rotation)
            => _transformSync?.SetKinematicTarget(bodyID, position, rotation);

        /// <summary>Queues a kinematic target position, like MovePosition. The target rotation is kept.</summary>
        public void SetKinematicTargetPosition(BodyID bodyID, in JoltRVec3 position)
            => _transformSync?.SetKinematicTargetPosition(bodyID, position);

        /// <summary>Queues a kinematic target rotation, like MoveRotation. The target position is kept.</summary>
        public void SetKinematicTargetRotation(BodyID bodyID, in quaternion rotation)
            => _transformSync?.SetKinematicTargetRotation(bodyID, rotation);

        /// <summary>True when the body is registered with the transform sync in a non-static mode.</summary>
        public bool IsSyncedBody(BodyID bodyID) => _transformSync != null && _transformSync.IsRegistered(bodyID);

        /// <summary>Turns render interpolation on or off for a registered body.</summary>
        public void SetInterpolation(BodyID bodyID, bool interpolate) => _transformSync?.SetInterpolation(bodyID, interpolate);

        /// <summary>
        /// Number of bodies whose Transform gets an interpolated pose every frame. The inner bodies of interpolated
        /// virtual characters count too.
        /// </summary>
        internal int InterpolatedBodyCount => (_transformSync?.InterpolatedCount ?? 0) + Characters.PhysicsCharacterVirtual.InterpolatedInnerBodyCount;

        /// <summary>True when the body's Transform, or the virtual character owning this inner body, gets an interpolated pose every frame.</summary>
        internal bool IsInterpolated(BodyID bodyID)
            => (_transformSync != null && _transformSync.IsInterpolated(bodyID)) || Characters.PhysicsCharacterVirtual.IsInnerBodyInterpolated(bodyID);

        /// <summary>
        /// Gets the interpolated pose written to the Transform of a body with interpolation, for the blend factor
        /// <paramref name="alpha"/>. <see cref="PhysicsTransformSync.InterpolationAlpha"/> gives this frame's factor.
        /// For the inner body of an interpolated virtual character it is where the inner body sits at the character's
        /// blended pose. Returns false for bodies without interpolation.
        /// </summary>
        internal bool TryGetInterpolatedPose(BodyID bodyID, float alpha, out float3 position, out quaternion rotation)
        {
            if (_transformSync != null && _transformSync.TryGetInterpolatedPose(bodyID, alpha, out position, out rotation))
                return true;

            return Characters.PhysicsCharacterVirtual.TryGetInterpolatedInnerBodyPose(bodyID, alpha, out position, out rotation);
        }

        /// <summary>
        /// Tells the sync that a body was teleported from script, so interpolation restarts at the new pose. When
        /// <paramref name="transformMoved"/> is true the Transform was set to the same pose, so it is not seen as a
        /// script move on the next step.
        /// </summary>
        public void NotifyTeleported(BodyID bodyID, in JoltRVec3 position, in quaternion rotation, bool transformMoved)
        {
            _transformSync?.NotifyTeleported(bodyID, position, rotation, transformMoved);
            _staticSync?.NotifyTeleported(bodyID, position, rotation, transformMoved);
        }

        #endregion

        private void PrePhysicsTick()
        {
            if (!IsInitialized)
                return;

            float deltaTime = Time.fixedDeltaTime;

            // Structural changes come first, such as shapes enabled or disabled and implicit colliders gained or lost.
            // Then Transforms are copied to bodies for script teleports, kinematic follow and MovePosition targets.
            PhysicsShape.FlushPendingColliderUpdates();
            RigidPhysicsBody.FlushPendingShapeRebuilds();

            _staticSync.ApplyTransformsToBodies(deltaTime);
            PhysicsShape.RebuildScaledStaticColliders(_staticSync.ScaleChangedBodies);
            _transformSync.ApplyTransformsToBodies(deltaTime);

            // Scripts run before the package's own pre-step work, so input they set reaches characters this step.
            PhysicsTickRegistry.PreStep(deltaTime);

            // A script may have shut the world down.
            if (!IsInitialized)
                return;

            OnPrePhysicsTick?.Invoke(deltaTime);
        }

        private void PhysicsTick()
        {
            if (!IsInitialized)
                return;

            _physicsSystem.Update(Time.fixedDeltaTime, _configuration.CollisionSteps, _tempAllocator, _jobSystem);

            OnPhysicsTick?.Invoke(Time.fixedDeltaTime);
            PhysicsTickRegistry.Step(Time.fixedDeltaTime);
        }

        private void PostPhysicsTick()
        {
            if (!IsInitialized)
                return;

            _transformSync.ScheduleSync();
            OnPostPhysicsTick?.Invoke(Time.fixedDeltaTime);
            PhysicsTickRegistry.PostStep(Time.fixedDeltaTime);
        }

        private void RenderUpdate()
        {
            if (!IsInitialized)
                return;

            _transformSync.ApplyInterpolation();
            Characters.PhysicsCharacterVirtual.ApplyInterpolationToAll();
        }

        #region Player Loop Injection

        private struct JoltPrePhysicsTick { }

        private struct JoltPhysicsTick { }

        private struct JoltPostPhysicsTick { }

        private struct JoltInterpolation { }

        private void InjectPlayerLoop()
        {
            PlayerLoopExtensions.Inject(typeof(FixedUpdate),
                new PlayerLoopSystem
                {
                    type = typeof(JoltPrePhysicsTick),
                    updateDelegate = PrePhysicsTick,
                },
                new PlayerLoopSystem
                {
                    type = typeof(JoltPhysicsTick),
                    updateDelegate = PhysicsTick,
                },
                new PlayerLoopSystem
                {
                    type = typeof(JoltPostPhysicsTick),
                    updateDelegate = PostPhysicsTick,
                });

            // After every fixed step of the frame and before Update, so scripts see the interpolated pose.
            PlayerLoopExtensions.Inject(typeof(PreUpdate),
                new PlayerLoopSystem
                {
                    type = typeof(JoltInterpolation),
                    updateDelegate = RenderUpdate,
                });
        }

        private void RemoveFromPlayerLoop()
        {
            PlayerLoopExtensions.Remove(typeof(FixedUpdate), typeof(JoltPrePhysicsTick), typeof(JoltPhysicsTick), typeof(JoltPostPhysicsTick));
            PlayerLoopExtensions.Remove(typeof(PreUpdate), typeof(JoltInterpolation));
        }

        #endregion
    }
}
