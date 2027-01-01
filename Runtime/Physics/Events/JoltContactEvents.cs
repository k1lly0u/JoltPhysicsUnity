using System;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Settings and per-object C# events for the main-thread collision and trigger callbacks.
    /// <para>After every physics step, contacts gathered on Jolt's worker threads are turned into Enter, Stay and
    /// Exit callbacks per body pair. They are sent to the scripts on the collider's GameObject and on the body's
    /// GameObject that implement <see cref="IJoltCollisionEnterHandler"/> or the other handler interfaces, and to the
    /// events returned by <see cref="For(GameObject)"/>.</para>
    /// <para>Like Unity, contacts removed because a body went to sleep do not cause Exit. Exit follows when the body
    /// wakes up away from the other object, or when either object is removed, disabled or destroyed. A body that is
    /// enabled again gets Enter for what it touches, like a re-enabled Unity collider. Also like Unity, scripts that are
    /// disabled still receive the callbacks, so disabling and enabling a receiver script changes nothing.</para>
    /// </summary>
    public static class JoltContactEvents
    {
        private static bool _enabled = true;

        /// <summary>Turns the main-thread callbacks on or off. The synchronous <see cref="PhysicsSystem.OnContactAdded"/>
        /// family is not affected. While off nothing is sent, not even Exit for pairs that stop touching. Turning it back
        /// on sends Enter at the next step for every pair that still touches, then Stay as usual. A pair that is asleep
        /// at that point gets its Enter without contact points.</summary>
        public static bool Enabled
        {
            get => _enabled;
            set
            {
                _enabled = value;
                if (Jolt.IsInitialized)
                    Jolt.PhysicsSystem.ContactDispatcher?.SetMuted(!value);
            }
        }

        /// <summary>When true, the default, the <see cref="JoltCollision"/> passed to callbacks is pooled and reused so
        /// no garbage is created. Do not keep references to it, use <see cref="JoltCollision.Clone"/> instead. When false
        /// a new instance is created per callback, like Unity's <c>Physics.reuseCollisionCallbacks = false</c>.</summary>
        public static bool ReuseCollisionObjects { get; set; } = true;

        /// <summary>Also run Jolt's impulse estimate for persisting contacts, so <see cref="JoltCollision.impulse"/> is
        /// set on Stay. Costs one estimate per persisting contact of an object that has Stay callbacks.</summary>
        public static bool EstimateImpulseOnStay { get; set; }

        /// <summary>
        /// C# events raised for every contact callback delivered to <paramref name="gameObject"/>. For a body's
        /// GameObject these fire for all contacts of that body, including those of its child shapes. Main thread only.
        /// </summary>
        public static JoltCollisionEvents For(GameObject gameObject)
        {
            if (!gameObject)
                throw new ArgumentNullException(nameof(gameObject));

            ContactReceiverSet set = JoltContactDispatch.GetOrCreateSet(gameObject);
            return set.Events ??= new JoltCollisionEvents(set);
        }

        /// <summary>Same as <see cref="For(GameObject)"/> for the component's GameObject, for example <c>For(body)</c>.</summary>
        public static JoltCollisionEvents For(Component component)
        {
            if (!component)
                throw new ArgumentNullException(nameof(component));

            return For(component.gameObject);
        }

        /// <summary>
        /// Scripts are looked up when a new contact begins. Call this after adding or removing a handler script on an
        /// object that is already touching something, so its Stay and Exit callbacks are updated at the next step.
        /// </summary>
        public static void RefreshReceivers(GameObject gameObject)
        {
            if (!gameObject)
                return;

            JoltContactDispatch.MarkDirty(gameObject);
        }

        /// <summary>
        /// Excludes a body from the main-thread callbacks, for example a character's inner body whose contacts the
        /// character reports itself. Main thread, outside the physics step. Does nothing when Jolt is not running.
        /// </summary>
        public static void SetIgnored(BodyID bodyID, bool ignored)
        {
            if (Jolt.IsInitialized)
                Jolt.PhysicsSystem.ContactDispatcher?.SetIgnored(bodyID, ignored);
        }

        /// <summary>
        /// Reports the contacts of a body that has no <see cref="PhysicsBody"/>, such as a character's body, as
        /// contacts of <paramref name="owner"/>. Callbacks go to <paramref name="owner"/>, and the other side sees
        /// <c>body = null</c>, <c>collider = <paramref name="collider"/></c> and <c>gameObject = owner</c>. The collider
        /// may be null. With <paramref name="sensorContactsOnly"/> only contacts with sensors are reported, which suits a
        /// virtual character's inner body whose solid contacts the character reports itself. Main thread, outside the
        /// physics step. Call <see cref="ClearBodyOwner"/> when the body is destroyed.
        /// </summary>
        public static void SetBodyOwner(BodyID bodyID, GameObject owner, PhysicsShape collider, bool sensorContactsOnly = false)
        {
            if (!owner)
                throw new ArgumentNullException(nameof(owner));

            if (Jolt.IsInitialized)
                Jolt.PhysicsSystem.ContactDispatcher?.SetBodyOwner(bodyID, owner, collider, sensorContactsOnly);
        }

        /// <summary>Undoes <see cref="SetBodyOwner"/>. Main thread.</summary>
        public static void ClearBodyOwner(BodyID bodyID)
        {
            if (Jolt.IsInitialized)
                Jolt.PhysicsSystem.ContactDispatcher?.ClearBodyOwner(bodyID);
        }
    }

    /// <summary>Per-GameObject contact events, from <see cref="JoltContactEvents.For(GameObject)"/>. Main thread only.</summary>
    public sealed class JoltCollisionEvents
    {
        private readonly ContactReceiverSet _set;

        private Action<JoltCollision> _collisionEnter, _collisionStay, _collisionExit;
        private Action<JoltCollision> _triggerEnter, _triggerStay, _triggerExit;

        internal JoltCollisionEvents(ContactReceiverSet set) => _set = set;

        /// <summary>The GameObject these events belong to.</summary>
        public GameObject gameObject => _set.GameObject;

        /// <summary>Raised on the step this GameObject starts touching a solid object, like OnCollisionEnter.</summary>
        public event Action<JoltCollision> CollisionEnter { add { _collisionEnter += value; Changed(true); } remove { _collisionEnter -= value; Changed(false); } }

        /// <summary>Raised on every step while this GameObject keeps touching a solid object, like OnCollisionStay.</summary>
        public event Action<JoltCollision> CollisionStay  { add { _collisionStay  += value; Changed(true); } remove { _collisionStay  -= value; Changed(false); } }

        /// <summary>Raised when this GameObject stops touching a solid object, like OnCollisionExit.</summary>
        public event Action<JoltCollision> CollisionExit  { add { _collisionExit  += value; Changed(true); } remove { _collisionExit  -= value; Changed(false); } }

        /// <summary>Raised on the step this GameObject starts overlapping a sensor or trigger, like OnTriggerEnter.</summary>
        public event Action<JoltCollision> TriggerEnter   { add { _triggerEnter   += value; Changed(true); } remove { _triggerEnter   -= value; Changed(false); } }

        /// <summary>Raised on every step while this GameObject keeps overlapping a sensor or trigger, like OnTriggerStay.</summary>
        public event Action<JoltCollision> TriggerStay    { add { _triggerStay    += value; Changed(true); } remove { _triggerStay    -= value; Changed(false); } }

        /// <summary>Raised when this GameObject stops overlapping a sensor or trigger, like OnTriggerExit.</summary>
        public event Action<JoltCollision> TriggerExit    { add { _triggerExit    += value; Changed(true); } remove { _triggerExit    -= value; Changed(false); } }

        internal HandlerMask Mask
        {
            get
            {
                HandlerMask m = HandlerMask.None;
                if (_collisionEnter != null) m |= HandlerMask.CollisionEnter;

                if (_collisionStay  != null) m |= HandlerMask.CollisionStay;

                if (_collisionExit  != null) m |= HandlerMask.CollisionExit;

                if (_triggerEnter   != null) m |= HandlerMask.TriggerEnter;

                if (_triggerStay    != null) m |= HandlerMask.TriggerStay;

                if (_triggerExit    != null) m |= HandlerMask.TriggerExit;

                return m;
            }
        }

        private void Changed(bool added)
        {
            _set.RecomputeMask();
            // Contact data and persisting contacts are only gathered for bodies known to have receivers.
            if (added)
                JoltContactDispatch.BumpInterestVersion();
        }

        internal void Raise(int slot, JoltCollision collision)
        {
            Action<JoltCollision> handler = slot switch
            {
                0 => _collisionEnter,
                1 => _collisionStay,
                2 => _collisionExit,
                3 => _triggerEnter,
                4 => _triggerStay,
                _ => _triggerExit,
            };

            if (handler == null)
                return;

            try { handler(collision); }
            catch (Exception ex) { Debug.LogException(ex, _set.GameObject); }
        }
    }
}
