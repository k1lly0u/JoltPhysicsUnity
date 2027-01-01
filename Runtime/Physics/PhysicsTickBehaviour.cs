using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Base class for scripts that run code at fixed points of every physics step. Override
    /// <see cref="OnPrePhysicsTick"/>, <see cref="OnPhysicsTick"/> or <see cref="OnPostPhysicsTick"/>. They are called
    /// while the component is enabled, with no registration of your own, like FixedUpdate but tied to the Jolt step.
    /// <para>The component registers itself in OnEnable and unregisters in OnDisable. If your class needs those
    /// messages too, override them and call the base method. Order between scripts follows their DefaultExecutionOrder
    /// attribute, lowest first. See <see cref="IPhysicsTick"/> for the exact timing of each call.</para>
    /// </summary>
    public abstract class PhysicsTickBehaviour : MonoBehaviour, IPhysicsTick
    {
        /// <summary>Starts the physics tick calls. Call base.OnEnable() when you override it.</summary>
        protected virtual void OnEnable() => PhysicsWorld.RegisterTick(this);

        /// <summary>Stops the physics tick calls. Call base.OnDisable() when you override it.</summary>
        protected virtual void OnDisable() => PhysicsWorld.UnregisterTick(this);

        /// <summary>
        /// Called before Jolt steps the simulation. Forces, velocities and character input set here are used by this
        /// step. Same timing as <see cref="IPhysicsTick.OnPrePhysicsTick"/>.
        /// </summary>
        /// <param name="deltaTime">The length of the step in seconds, Time.fixedDeltaTime.</param>
        protected virtual void OnPrePhysicsTick(float deltaTime) { }

        /// <summary>
        /// Called right after Jolt has stepped the simulation, before the new poses are written to Transforms. Same
        /// timing as <see cref="IPhysicsTick.OnPhysicsTick"/>.
        /// </summary>
        /// <param name="deltaTime">The length of the step in seconds, Time.fixedDeltaTime.</param>
        protected virtual void OnPhysicsTick(float deltaTime) { }

        /// <summary>
        /// Called at the end of the step, after the Transforms are updated and the collision messages are sent. Same
        /// timing as <see cref="IPhysicsTick.OnPostPhysicsTick"/>.
        /// </summary>
        /// <param name="deltaTime">The length of the step in seconds, Time.fixedDeltaTime.</param>
        protected virtual void OnPostPhysicsTick(float deltaTime) { }

        void IPhysicsTick.OnPrePhysicsTick(float deltaTime) => OnPrePhysicsTick(deltaTime);

        void IPhysicsTick.OnPhysicsTick(float deltaTime) => OnPhysicsTick(deltaTime);

        void IPhysicsTick.OnPostPhysicsTick(float deltaTime) => OnPostPhysicsTick(deltaTime);
    }
}
