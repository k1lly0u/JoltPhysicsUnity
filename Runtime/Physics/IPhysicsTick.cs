namespace Jolt.Physics
{
    /// <summary>
    /// Callbacks for the three points of every physics step, like FixedUpdate but tied to the Jolt step. Every method
    /// has an empty default body, so implement only the ones you need.
    /// <para>The simplest way to get these calls is to inherit from <see cref="PhysicsTickBehaviour"/>, which
    /// registers itself while it is enabled. A class that cannot inherit from it registers itself with
    /// <see cref="PhysicsWorld.RegisterTick(IPhysicsTick)"/> and unregisters with
    /// <see cref="PhysicsWorld.UnregisterTick"/>, usually from OnEnable and OnDisable. Registrations survive
    /// <see cref="Jolt.Reinitialize"/>, so a new world keeps calling the same objects.</para>
    /// <para>Ticks are called in the order of their DefaultExecutionOrder attribute, lowest first, and in the order
    /// they were registered when that is the same. A tick registered during a step is first called at the start of
    /// the next step, so it always sees whole steps. A tick that is unregistered or disabled during a step is not
    /// called again, not even later in that step. Destroy disables a component at the end of the frame, as it does
    /// for Unity messages. An exception thrown by one tick is logged and the others still run.</para>
    /// </summary>
    public interface IPhysicsTick
    {
        /// <summary>
        /// Called before Jolt steps the simulation, after FixedUpdate and after moved Transforms have been copied to
        /// their bodies. Forces, velocities and character input set here are used by this step. Runs before the
        /// package's own pre-step work such as the character updates, and before <see cref="PhysicsWorld.OnPrePhysicsTick"/>.
        /// </summary>
        /// <param name="deltaTime">The length of the step in seconds, Time.fixedDeltaTime.</param>
        void OnPrePhysicsTick(float deltaTime) { }

        /// <summary>
        /// Called right after Jolt has stepped the simulation, before the new poses are written to Transforms. Bodies
        /// already report their new positions and velocities. Runs after <see cref="PhysicsWorld.OnPhysicsTick"/>.
        /// </summary>
        /// <param name="deltaTime">The length of the step in seconds, Time.fixedDeltaTime.</param>
        void OnPhysicsTick(float deltaTime) { }

        /// <summary>
        /// Called at the end of the step, once the new poses are on the Transforms and the collision and trigger
        /// messages of this step have been sent. Bodies with interpolation get their blended pose later in the frame.
        /// Runs after <see cref="PhysicsWorld.OnPostPhysicsTick"/>.
        /// </summary>
        /// <param name="deltaTime">The length of the step in seconds, Time.fixedDeltaTime.</param>
        void OnPostPhysicsTick(float deltaTime) { }
    }
}
