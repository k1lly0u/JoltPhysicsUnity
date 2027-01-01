using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Jolt.Physics
{
    [Flags]
    internal enum HandlerMask : byte
    {
        None = 0,
        CollisionEnter = 1 << 0,
        CollisionStay = 1 << 1,
        CollisionExit = 1 << 2,
        TriggerEnter = 1 << 3,
        TriggerStay = 1 << 4,
        TriggerExit = 1 << 5,
        AnyStay = CollisionStay | TriggerStay,
    }

    /// <summary>The handler scripts and C# events of one GameObject. Pooled and referenced by touching pairs.</summary>
    internal sealed class ContactReceiverSet
    {
        public GameObject GameObject;
        public int PairRefs;
        public int ListIndex = -1;
        public bool Dirty = true;
        public int ScanStep = int.MinValue;
        public int Delivering;
        public HandlerMask Mask;
        public readonly List<ContactReceiver> Receivers = new(2);
        public JoltCollisionEvents Events;

        public void RecomputeMask()
        {
            HandlerMask m = Events != null ? Events.Mask : HandlerMask.None;
            for (int i = 0; i < Receivers.Count; i++)
                m |= Receivers[i].InterfaceMask | Receivers[i].MessageMask;
            Mask = m;
        }
    }

    internal sealed class ContactReceiver
    {
        public MonoBehaviour Component;
        public HandlerMask InterfaceMask;
        public HandlerMask MessageMask;

        // Cast once when the receiver is created, so a callback is a single call without a cast or a type test.
        public IJoltCollisionEnterHandler CollisionEnter;
        public IJoltCollisionStayHandler CollisionStay;
        public IJoltCollisionExitHandler CollisionExit;
        public IJoltTriggerEnterHandler TriggerEnter;
        public IJoltTriggerStayHandler TriggerStay;
        public IJoltTriggerExitHandler TriggerExit;

        // One per slot. Messages declared with a PhysicsShape parameter or none are wrapped to take the collision.
        public Action<JoltCollision>[] Messages;
    }

    /// <summary>
    /// Main-thread delivery of collision and trigger callbacks to GameObjects. The body contact dispatcher uses it, and
    /// other contact sources such as characters and soft bodies can reuse it. <see cref="Rent"/> a <see cref="JoltCollision"/>,
    /// fill it with <see cref="JoltCollision.Reset"/> and <see cref="JoltCollision.AddContact"/>, pass it to
    /// <see cref="Send(PhysicsBody, PhysicsShape, ContactPhase, bool, JoltCollision)"/>, then <see cref="Return"/> it.
    /// Tracking Enter, Stay and Exit is the caller's job.
    /// </summary>
    public static unsafe class JoltContactDispatch
    {
        #region Pool

        private static readonly Stack<JoltCollision> Pool = new(8);

        /// <summary>Gets a collision object to fill. Pooled while <see cref="JoltContactEvents.ReuseCollisionObjects"/> is true.</summary>
        public static JoltCollision Rent()
            => JoltContactEvents.ReuseCollisionObjects && Pool.Count > 0 ? Pool.Pop() : new JoltCollision();

        /// <summary>Gives a collision object back after <c>Send</c>. Do not use it afterwards.</summary>
        public static void Return(JoltCollision collision)
        {
            if (collision == null || !JoltContactEvents.ReuseCollisionObjects)
                return;

            collision.Clear();

            if (Pool.Count < 32)
                Pool.Push(collision);
        }

        #endregion

        #region Send

        /// <summary>
        /// Delivers one callback to one side of a contact. It goes to the scripts and events on <paramref name="shape"/>'s
        /// GameObject and on <paramref name="body"/>'s GameObject, once when they are the same. Either may be null.
        /// <paramref name="collision"/> describes the contact from that side's point of view. Main thread only.
        /// </summary>
        public static void Send(PhysicsBody body, PhysicsShape shape, ContactPhase phase, bool isTrigger, JoltCollision collision)
        {
            GameObject shapeObject = shape ? shape.gameObject : null;
            GameObject bodyObject = body ? body.gameObject : null;

            if (shapeObject)
                Send(shapeObject, phase, isTrigger, collision);

            if (bodyObject && !ReferenceEquals(bodyObject, shapeObject))
                Send(bodyObject, phase, isTrigger, collision);
        }

        /// <summary>Delivers one callback to the scripts and events of a single GameObject. Main thread only.</summary>
        public static void Send(GameObject target, ContactPhase phase, bool isTrigger, JoltCollision collision)
        {
            if (collision == null || !target)
                return;

            ContactReceiverSet set = GetOrCreateSet(target);
            if (set.Dirty || (phase == ContactPhase.Enter && set.ScanStep != _step))
                Rescan(set);

            Deliver(set, phase, isTrigger, collision);
        }

        internal static void Deliver(ContactReceiverSet set, ContactPhase phase, bool isTrigger, JoltCollision collision)
        {
            int slot = Slot(phase, isTrigger);

            HandlerMask bit = (HandlerMask)(1 << slot);
            if ((set.Mask & bit) == 0)
                return;

            collision.phase = phase;
            set.Delivering++;
            try
            {
                List<ContactReceiver> receivers = set.Receivers;
                for (int i = 0; i < receivers.Count; i++)
                {
                    ContactReceiver r = receivers[i];
                    MonoBehaviour component = r.Component;

                    // Unity sends collision messages to disabled scripts too. Only skip destroyed ones.
                    if (!component)
                        continue;

                    try
                    {
                        if ((r.InterfaceMask & bit) != 0)
                            InvokeInterface(r, slot, collision);
                        else if ((r.MessageMask & bit) != 0)
                            r.Messages[slot](collision);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogException(ex, component);
                    }
                }

                set.Events?.Raise(slot, collision);
            }
            finally
            {
                set.Delivering--;
            }
        }

        private static void InvokeInterface(ContactReceiver r, int slot, JoltCollision collision)
        {
            switch (slot)
            {
                case 0: r.CollisionEnter.OnJoltCollisionEnter(collision); break;
                case 1: r.CollisionStay.OnJoltCollisionStay(collision); break;
                case 2: r.CollisionExit.OnJoltCollisionExit(collision); break;
                case 3: r.TriggerEnter.OnJoltTriggerEnter(collision); break;
                case 4: r.TriggerStay.OnJoltTriggerStay(collision); break;
                default: r.TriggerExit.OnJoltTriggerExit(collision); break;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static int Slot(ContactPhase phase, bool isTrigger) => (isTrigger ? 3 : 0) + (int)phase;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static HandlerMask Bit(ContactPhase phase, bool isTrigger) => (HandlerMask)(1 << Slot(phase, isTrigger));

        #endregion

        #region Collider resolution

        [DllImport(JoltNative.Library, EntryPoint = "JPH_BodyInterface_GetShape")]
        private static extern IntPtr Native_BodyInterface_GetShape(IntPtr bodyInterface, BodyID id);

        [DllImport(JoltNative.Library, EntryPoint = "JPH_Shape_GetLeafShape")]
        private static extern IntPtr Native_Shape_GetLeafShape(IntPtr shape, SubShapeID id, SubShapeID* outRemainder);

        /// <summary>
        /// Maps a Jolt body and sub-shape to components. <paramref name="body"/> is the <see cref="PhysicsBody"/>, or null
        /// for an implicit static collider. The result is the leaf <see cref="PhysicsShape"/> the sub-shape ID points
        /// to, else the root shape's component. Main thread, outside the physics step.
        /// </summary>
        public static PhysicsShape ResolveCollider(BodyID bodyID, SubShapeID subShapeID, out PhysicsBody body)
        {
            if (!Jolt.IsInitialized)
            {
                body = PhysicsBody.FromBodyID(bodyID);
                return null;
            }

            return ResolveCollider(Jolt.PhysicsSystem.BodyInterface.Handle, bodyID, subShapeID, out body);
        }

        internal static PhysicsShape ResolveCollider(IntPtr bodyInterface, BodyID bodyID, SubShapeID subShapeID, out PhysicsBody body)
        {
            body = null;
            if (bodyID.Id == ContactEventDispatcher.InvalidBodyID)
                return null;

            body = PhysicsBody.FromBodyID(bodyID);

            PhysicsShape shape = null;

            IntPtr root = bodyInterface != IntPtr.Zero ? Native_BodyInterface_GetShape(bodyInterface, bodyID) : IntPtr.Zero;
            if (root != IntPtr.Zero)
            {
                SubShapeID remainder;

                IntPtr leaf = Native_Shape_GetLeafShape(root, subShapeID, &remainder);
                if (leaf != IntPtr.Zero)
                    shape = PhysicsShape.FromShapeHandle(leaf);

                if (!shape)
                    shape = PhysicsShape.FromShapeHandle(root);
            }

            if (!shape)
                shape = body ? PhysicsShape.GetOutermostShape(body.gameObject) : PhysicsShape.FromStaticBodyID(bodyID);

            return shape;
        }

        #endregion

        #region Receiver sets

        private sealed class ReferenceComparer : IEqualityComparer<GameObject>
        {
            public bool Equals(GameObject a, GameObject b) => ReferenceEquals(a, b);
            public int GetHashCode(GameObject obj) => RuntimeHelpers.GetHashCode(obj);
        }

        private static readonly Dictionary<GameObject, ContactReceiverSet> Sets = new(256, new ReferenceComparer());
        private static readonly List<ContactReceiverSet> SetList = new(256);
        private static readonly Stack<ContactReceiverSet> SetPool = new(64);
        private static readonly List<MonoBehaviour> ScratchComponents = new(16);
        private static readonly List<ContactReceiver> ScratchReceivers = new(16);
        private static int _purgeCursor;
        private static int _step;
        private static int _interestVersion;

        /// <summary>Incremented by the body dispatcher once per physics step.</summary>
        internal static int Step => _step;

        internal static int InterestVersion => _interestVersion;

        internal static void AdvanceStep() => _step++;

        internal static void BumpInterestVersion() => _interestVersion++;

        internal static ContactReceiverSet GetOrCreateSet(GameObject gameObject)
        {
            if (Sets.TryGetValue(gameObject, out ContactReceiverSet set))
                return set;

            set = SetPool.Count > 0 ? SetPool.Pop() : new ContactReceiverSet();
            set.GameObject = gameObject;
            set.Dirty = true;
            set.ScanStep = int.MinValue;
            set.PairRefs = 0;
            set.Mask = HandlerMask.None;
            set.ListIndex = SetList.Count;
            SetList.Add(set);
            Sets.Add(gameObject, set);
            return set;
        }

        /// <summary>Gets the set for a new touching pair, rescanning it once per step.</summary>
        internal static ContactReceiverSet AcquireForPair(GameObject gameObject)
        {
            ContactReceiverSet set = GetOrCreateSet(gameObject);
            if (set.Dirty || set.ScanStep != _step)
                Rescan(set);

            set.PairRefs++;
            return set;
        }

        internal static void ReleaseFromPair(ContactReceiverSet set)
        {
            if (set != null && set.PairRefs > 0)
                set.PairRefs--;
        }

        internal static void MarkDirty(GameObject gameObject)
        {
            if (Sets.TryGetValue(gameObject, out ContactReceiverSet set))
                set.Dirty = true;

            _interestVersion++;
        }

        internal static void RefreshIfDirty(ContactReceiverSet set)
        {
            if (set != null && set.Dirty)
                Rescan(set);
        }

        /// <summary>Drops sets of destroyed GameObjects that no pair references. A few per call.</summary>
        internal static void PurgeSome(int budget)
        {
            for (int n = 0; n < budget && SetList.Count > 0; n++)
            {
                if (_purgeCursor >= SetList.Count)
                    _purgeCursor = 0;

                ContactReceiverSet set = SetList[_purgeCursor];
                if (set.PairRefs == 0 && set.Delivering == 0 && !set.GameObject)
                    RemoveSet(set);
                else
                    _purgeCursor++;
            }
        }

        private static void RemoveSet(ContactReceiverSet set)
        {
            Sets.Remove(set.GameObject);

            int last = SetList.Count - 1;
            int index = set.ListIndex;

            if (index != last)
            {
                ContactReceiverSet moved = SetList[last];
                SetList[index] = moved;
                moved.ListIndex = index;
            }

            SetList.RemoveAt(last);

            set.GameObject = null;
            set.Receivers.Clear();
            set.Events = null;
            set.ListIndex = -1;
            set.Mask = HandlerMask.None;

            if (SetPool.Count < 256)
                SetPool.Push(set);
        }

        private static void Rescan(ContactReceiverSet set)
        {
            // A handler on this object is running and may be iterating the list. Rescan next time instead.
            if (set.Delivering > 0)
                return;

            set.Dirty = false;
            set.ScanStep = _step;

            List<ContactReceiver> old = set.Receivers;

            GameObject go = set.GameObject;
            if (!go)
            {
                old.Clear();
                set.RecomputeMask();
                return;
            }

            go.GetComponents(ScratchComponents);
            ScratchReceivers.Clear();

            for (int i = 0; i < ScratchComponents.Count; i++)
            {
                MonoBehaviour component = ScratchComponents[i];
                if (!component)
                    continue; // Missing script.

                ContactReceiver existing = null;
                for (int j = 0; j < old.Count; j++)
                {
                    if (ReferenceEquals(old[j].Component, component))
                    {
                        existing = old[j];
                        break;
                    }
                }

                if (existing == null)
                {
                    existing = CreateReceiver(component);
                    if (existing == null)
                        continue;
                }

                ScratchReceivers.Add(existing);
            }

            old.Clear();
            for (int i = 0; i < ScratchReceivers.Count; i++)
                old.Add(ScratchReceivers[i]);
            ScratchReceivers.Clear();
            ScratchComponents.Clear();
            set.RecomputeMask();
        }

        #endregion

        #region Handler discovery

        private sealed class TypeHandlers
        {
            public HandlerMask InterfaceMask;
            public HandlerMask MessageMask;
            public readonly MethodInfo[] Methods = new MethodInfo[6];
            public readonly Type[] DelegateTypes = new Type[6];
        }

        private static readonly string[] MessageNames =
        {
            "OnJoltCollisionEnter", "OnJoltCollisionStay", "OnJoltCollisionExit",
            "OnJoltTriggerEnter", "OnJoltTriggerStay", "OnJoltTriggerExit",
        };

        private static readonly Dictionary<Type, TypeHandlers> Types = new(64);

        private static ContactReceiver CreateReceiver(MonoBehaviour component)
        {
            TypeHandlers handlers = GetTypeHandlers(component.GetType());
            if (handlers.InterfaceMask == HandlerMask.None && handlers.MessageMask == HandlerMask.None)
                return null;

            ContactReceiver receiver = new ContactReceiver
            {
                Component = component,
                InterfaceMask = handlers.InterfaceMask,
                CollisionEnter = component as IJoltCollisionEnterHandler,
                CollisionStay = component as IJoltCollisionStayHandler,
                CollisionExit = component as IJoltCollisionExitHandler,
                TriggerEnter = component as IJoltTriggerEnterHandler,
                TriggerStay = component as IJoltTriggerStayHandler,
                TriggerExit = component as IJoltTriggerExitHandler,
            };

            if (handlers.MessageMask != HandlerMask.None)
            {
                receiver.Messages = new Action<JoltCollision>[6];
                for (int slot = 0; slot < 6; slot++)
                {
                    MethodInfo method = handlers.Methods[slot];
                    if (method == null)
                        continue;

                    try
                    {
                        receiver.Messages[slot] = Delegate.CreateDelegate(handlers.DelegateTypes[slot], component, method) switch
                        {
                            Action<JoltCollision> withCollision => withCollision,
                            Action<PhysicsShape> withShape => collision => withShape(collision.collider),
                            Action noArgs => _ => noArgs(),
                            _ => null,
                        };

                        if (receiver.Messages[slot] != null)
                            receiver.MessageMask |= (HandlerMask)(1 << slot);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogException(ex, component);
                    }
                }
            }

            return receiver;
        }

        private static TypeHandlers GetTypeHandlers(Type type)
        {
            if (Types.TryGetValue(type, out TypeHandlers handlers))
                return handlers;

            handlers = new TypeHandlers();
            if (typeof(IJoltCollisionEnterHandler).IsAssignableFrom(type)) handlers.InterfaceMask |= HandlerMask.CollisionEnter;

            if (typeof(IJoltCollisionStayHandler).IsAssignableFrom(type))  handlers.InterfaceMask |= HandlerMask.CollisionStay;

            if (typeof(IJoltCollisionExitHandler).IsAssignableFrom(type))  handlers.InterfaceMask |= HandlerMask.CollisionExit;

            if (typeof(IJoltTriggerEnterHandler).IsAssignableFrom(type))   handlers.InterfaceMask |= HandlerMask.TriggerEnter;

            if (typeof(IJoltTriggerStayHandler).IsAssignableFrom(type))    handlers.InterfaceMask |= HandlerMask.TriggerStay;

            if (typeof(IJoltTriggerExitHandler).IsAssignableFrom(type))    handlers.InterfaceMask |= HandlerMask.TriggerExit;

            for (int slot = 0; slot < 6; slot++)
            {
                if ((handlers.InterfaceMask & (HandlerMask)(1 << slot)) != 0)
                    continue; // The interface already covers it, so the same method is not called twice.

                if (FindMessage(type, MessageNames[slot], slot >= 3, out MethodInfo method, out Type delegateType))
                {
                    handlers.Methods[slot] = method;
                    handlers.DelegateTypes[slot] = delegateType;
                    handlers.MessageMask |= (HandlerMask)(1 << slot);
                }
            }

            Types.Add(type, handlers);
            return handlers;
        }

        private static bool FindMessage(Type type, string name, bool isTrigger, out MethodInfo found, out Type delegateType)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

            found = null;
            delegateType = null;
            int foundRank = int.MaxValue;
            MethodInfo wrongSignature = null;

            // Walk the hierarchy so private messages declared on a base class are found, like Unity messages.
            for (Type t = type; t != null && t != typeof(MonoBehaviour); t = t.BaseType)
            {
                foreach (MethodInfo m in t.GetMethods(flags))
                {
                    if (m.Name != name || m.IsGenericMethodDefinition)
                        continue;

                    ParameterInfo[] parameters = m.GetParameters();
                    int rank;
                    Type candidate;

                    if (m.ReturnType != typeof(void))
                    {
                        wrongSignature = m;
                        continue;
                    }

                    if (parameters.Length == 1 && parameters[0].ParameterType == typeof(JoltCollision))
                    {
                        rank = 0;
                        candidate = typeof(Action<JoltCollision>);
                    }
                    else if (isTrigger && parameters.Length == 1 && parameters[0].ParameterType == typeof(PhysicsShape))
                    {
                        rank = 1;
                        candidate = typeof(Action<PhysicsShape>);
                    }
                    else if (parameters.Length == 0)
                    {
                        rank = 2;
                        candidate = typeof(Action);
                    }
                    else
                    {
                        wrongSignature = m;
                        continue;
                    }

                    if (rank < foundRank)
                    {
                        found = m;
                        foundRank = rank;
                        delegateType = candidate;
                    }
                }

                if (found != null)
                    break; // The most derived declaration wins.
            }

            if (found == null && wrongSignature != null)
            {
                string expected = isTrigger ? "(PhysicsShape), (JoltCollision) or ()" : "(JoltCollision) or ()";
                Debug.LogWarning($"[Jolt] {type.Name}.{name} has the wrong signature and will not be called. Expected void {name}{expected}.");
            }

            return found != null;
        }

        #endregion

        // Statics survive play sessions when domain reload is off.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Sets.Clear();
            SetList.Clear();
            SetPool.Clear();
            Pool.Clear();
            _purgeCursor = 0;
            _interestVersion++;
        }
    }
}
