using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Jolt.Physics
{
    /// <summary>
    /// Keeps the <see cref="IPhysicsTick"/> objects registered through <see cref="PhysicsWorld.RegisterTick(IPhysicsTick)"/>
    /// and calls them from the running world's step. It does not belong to a world, so registrations carry over when
    /// <see cref="Jolt.Reinitialize"/> replaces the world.
    /// </summary>
    internal static class PhysicsTickRegistry
    {
        private enum Phase
        {
            Pre,
            Step,
            Post,
        }

        private sealed class Entry
        {
            public IPhysicsTick Tick;
            public Object UnityObject;
            public bool IsUnityObject;
            public bool IsPending;
            public int Order;
            public long Sequence;
        }

        private sealed class EntryOrder : IComparer<Entry>
        {
            public int Compare(Entry a, Entry b)
            {
                int byOrder = a.Order.CompareTo(b.Order);
                return byOrder != 0 ? byOrder : a.Sequence.CompareTo(b.Sequence);
            }
        }

        // Classes may override Equals, but a registration belongs to one object.
        private sealed class SameObject : IEqualityComparer<IPhysicsTick>
        {
            public bool Equals(IPhysicsTick a, IPhysicsTick b) => ReferenceEquals(a, b);

            public int GetHashCode(IPhysicsTick tick) => RuntimeHelpers.GetHashCode(tick);
        }

        // Called in this order every step. Unregistering only clears the slot, so indexes stay put while a phase runs.
        // The empty slots are removed at the start of the next step.
        private static readonly List<Entry> Entries = new();

        // Registered since the last step started. Merged into Entries at the start of the next step, so a tick never
        // gets the second half of a step it did not see begin.
        private static readonly List<Entry> Pending = new();

        private static readonly Dictionary<IPhysicsTick, Entry> Registered = new(new SameObject());
        private static readonly Dictionary<Type, int> TypeOrders = new();
        private static readonly EntryOrder ByOrder = new();
        private static readonly Predicate<Entry> IsEmpty = e => e.Tick == null;

        private static long _nextSequence;
        private static int _emptySlots;
        private static bool _dispatching;

        // With domain reload off the lists survive from the last play session. Its objects are gone, and the
        // components of the new session register again in OnEnable, which runs after this.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Entries.Clear();
            Pending.Clear();
            Registered.Clear();
            TypeOrders.Clear();
            _nextSequence = 0;
            _emptySlots = 0;
            _dispatching = false;
        }

        public static bool IsRegistered(IPhysicsTick tick) => tick != null && Registered.ContainsKey(tick);

        public static void Register(IPhysicsTick tick, int? order)
        {
            if (tick == null)
                return;

            int wanted = order ?? DefaultOrder(tick.GetType());

            if (Registered.TryGetValue(tick, out Entry existing))
            {
                if (existing.Order == wanted)
                    return;

                Unregister(tick);
            }

            Object unityObject = tick as Object;
            Entry entry = new Entry
            {
                Tick = tick,
                UnityObject = unityObject,
                IsUnityObject = unityObject is not null,
                IsPending = true,
                Order = wanted,
                Sequence = _nextSequence++,
            };

            Pending.Add(entry);
            Registered.Add(tick, entry);
        }

        public static void Unregister(IPhysicsTick tick)
        {
            if (tick == null || !Registered.Remove(tick, out Entry entry))
                return;

            if (entry.IsPending)
            {
                Pending.Remove(entry);
                return;
            }

            entry.Tick = null;
            entry.UnityObject = null;
            _emptySlots++;
        }

        public static void PreStep(float deltaTime)
        {
            if (!_dispatching)
                Merge();

            Dispatch(Phase.Pre, deltaTime);
        }

        public static void Step(float deltaTime) => Dispatch(Phase.Step, deltaTime);

        public static void PostStep(float deltaTime) => Dispatch(Phase.Post, deltaTime);

        private static void Merge()
        {
            if (_emptySlots > 0)
            {
                Entries.RemoveAll(IsEmpty);
                _emptySlots = 0;
            }

            if (Pending.Count == 0)
                return;

            foreach (Entry entry in Pending)
                entry.IsPending = false;

            Entries.AddRange(Pending);
            Pending.Clear();
            Entries.Sort(ByOrder);
        }

        private static void Dispatch(Phase phase, float deltaTime)
        {
            if (Entries.Count == 0 || _dispatching)
                return;

            _dispatching = true;
            try
            {
                // The list only grows in Merge, which never runs while a phase is being called.
                for (int i = 0; i < Entries.Count; i++)
                {
                    Entry entry = Entries[i];

                    IPhysicsTick tick = entry.Tick;
                    if (tick == null)
                        continue;

                    // Destroyed without unregistering, for example a component that registered itself by hand.
                    if (entry.IsUnityObject && !entry.UnityObject)
                    {
                        Unregister(tick);
                        continue;
                    }

                    try
                    {
                        switch (phase)
                        {
                            case Phase.Pre:
                                tick.OnPrePhysicsTick(deltaTime);
                                break;
                            case Phase.Step:
                                tick.OnPhysicsTick(deltaTime);
                                break;
                            default:
                                tick.OnPostPhysicsTick(deltaTime);
                                break;
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.LogException(ex, entry.UnityObject);
                    }
                }
            }
            finally
            {
                _dispatching = false;
            }
        }

        // Unity reads DefaultExecutionOrder from the class itself only, not from base classes, so this does too.
        private static int DefaultOrder(Type type)
        {
            if (TypeOrders.TryGetValue(type, out int order))
                return order;

            DefaultExecutionOrder attribute = type.GetCustomAttribute<DefaultExecutionOrder>(false);
            order = attribute != null ? attribute.order : 0;
            TypeOrders[type] = order;
            return order;
        }
    }
}
