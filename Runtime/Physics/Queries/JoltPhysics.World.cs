using System;
using Jolt.Physics.Configuration;
using UnityEngine;

namespace Jolt.Physics
{
    // World lifecycle and settings, forwarded from the Jolt component class. In scripts outside the Jolt namespaces
    // `Jolt` names the root namespace, so `Jolt.IsInitialized` does not compile there but `JoltPhysics.IsInitialized` does.
    public static partial class JoltPhysics
    {
        /// <summary>True while the physics world is running. Same as <see cref="Jolt.IsInitialized"/>.</summary>
        public static bool IsInitialized => Jolt.IsInitialized;

        /// <summary>
        /// Starts the physics world without a <see cref="Jolt"/> component, from <paramref name="config"/> or the project
        /// configuration when null. Returns true when a world is running afterwards. Same as <see cref="Jolt.Initialize"/>.
        /// </summary>
        public static bool Initialize(JoltConfiguration config = null) => Jolt.Initialize(config);

        /// <summary>Destroys the physics world and everything in it. Same as <see cref="Jolt.Shutdown"/>.</summary>
        public static void Shutdown() => Jolt.Shutdown();

        /// <summary>
        /// <see cref="Shutdown"/> then <see cref="Initialize"/>, with <paramref name="config"/> or the configuration of the
        /// world being replaced when null. Same as <see cref="Jolt.Reinitialize"/>.
        /// </summary>
        public static bool Reinitialize(JoltConfiguration config = null) => Jolt.Reinitialize(config);

        /// <summary>Raised when a physics world has been created. Same as <see cref="Jolt.OnInitialized"/>.</summary>
        public static event Action OnInitialized
        {
            add => Jolt.OnInitialized += value;
            remove => Jolt.OnInitialized -= value;
        }

        /// <summary>Raised at the start of <see cref="Shutdown"/>, before the world is destroyed. Same as <see cref="Jolt.OnShutdown"/>.</summary>
        public static event Action OnShutdown
        {
            add => Jolt.OnShutdown += value;
            remove => Jolt.OnShutdown -= value;
        }

        /// <summary>The configuration of the running world, or the one the next world would use. Same as <see cref="Jolt.Configuration"/>.</summary>
        public static JoltConfiguration Configuration => Jolt.Configuration;

        /// <summary>The running world, or null when none is running. Same as <see cref="Jolt.PhysicsWorld"/>.</summary>
        public static PhysicsWorld World => Jolt.PhysicsWorld;

        /// <summary>The native Jolt physics system of the running world. Throws when no world is running. Same as <see cref="Jolt.PhysicsSystem"/>.</summary>
        public static PhysicsSystem PhysicsSystem => Jolt.PhysicsSystem;

        /// <summary>
        /// World gravity, like <c>Physics.gravity</c>. Reads the running world's gravity, or the configuration's when no
        /// world is running. Setting it changes the running world only and throws when none is running. A new world
        /// starts from the configuration's gravity again.
        /// </summary>
        public static Vector3 gravity
        {
            get => Jolt.IsInitialized ? (Vector3)Jolt.PhysicsSystem.Gravity : Jolt.Configuration.Gravity;
            set => Jolt.PhysicsSystem.Gravity = value;
        }
    }
}
