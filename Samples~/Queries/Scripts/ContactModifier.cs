using UnityEngine;

namespace Jolt.Physics.Examples.Queries
{
    /// <summary>
    /// Base for scripts that change contacts before Jolt solves them, through PhysicsSystem.OnContactAdded and
    /// OnContactPersisted. Jolt rebuilds the contact settings every step, so the change is made in both.
    /// <para>The handlers run on Jolt's worker threads while the bodies are locked. Only compare body ids and write the
    /// settings. Do not call the Unity API or read bodies through the locking interface.</para>
    /// </summary>
    public abstract class ContactModifier : MonoBehaviour
    {
        private PhysicsSystem _system;

        /// <summary>
        /// Subscribes to the contact events. A subclass that overrides it should read its body ids first and then call
        /// the base method.
        /// </summary>
        protected virtual void Start()
        {
            _system = Jolt.PhysicsSystem;
            _system.OnContactAdded += OnContact;
            _system.OnContactPersisted += OnContact;
        }

        /// <summary>Unsubscribes from the contact events.</summary>
        protected virtual void OnDestroy()
        {
            if (_system == null)
                return;

            _system.OnContactAdded -= OnContact;
            _system.OnContactPersisted -= OnContact;
        }

        private void OnContact(PhysicsSystem system, in BodyID body1, in BodyID body2, in ContactManifold manifold, ref ContactSettings settings)
            => ModifyContact(body1.Id, body2.Id, ref settings);

        /// <summary>Runs on a worker thread. <paramref name="body1"/> and <paramref name="body2"/> are body ids from BodyID.Id.</summary>
        protected abstract void ModifyContact(uint body1, uint body2, ref ContactSettings settings);

        /// <summary>
        /// Returns the id of <paramref name="body"/> as <see cref="ModifyContact"/> receives it. Read it on the main
        /// thread, in Start.
        /// </summary>
        protected static uint IdOf(PhysicsBody body) => body.BodyID.Id;
    }
}
