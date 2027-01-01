using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Turns Jolt's worker-thread contact callbacks into main-thread Enter, Stay and Exit callbacks per body pair.
    /// <para>On the worker side, each Added, Persisted or Removed callback writes one compact record into a
    /// preallocated array through an interlocked index. A locked overflow list catches the rest and the array grows
    /// after the step. Persisted records are only written for bodies that have Stay receivers, so resting contacts of
    /// objects without scripts cost nothing beyond Jolt's own callback.</para>
    /// <para>On the main side, <see cref="Dispatch"/> runs after each step and the records update a pair table keyed
    /// by the sorted BodyID pair. A pair counts its touching sub-shape pairs, so Stay fires once per body pair per step
    /// and Exit when the last sub-shape contact goes. Removal caused by sleep keeps the pair asleep instead of sending
    /// Exit. All work is proportional to the number of records and pairs, and nothing iterates bodies.</para>
    /// <para>Pairs are still tracked while <see cref="JoltContactEvents.Enabled"/> is off, from Added and Removed records
    /// only, so turning the callbacks back on can send Enter for everything that still touches. A body removed from the
    /// world ends its pairs, and its contacts after it comes back begin new ones, even when it comes back before the next
    /// step and Jolt reports them as persisted.</para>
    /// </summary>
    internal sealed unsafe class ContactEventDispatcher : IDisposable
    {
        internal const uint InvalidBodyID = 0xFFFFFFFFu;
        private const uint IndexMask = 0x007FFFFFu;
        private const int MaxPointsPerRecord = 4;
        private const int SleepValidationBudget = 64;
        private const int WakeGraceSteps = 2;

        private static readonly ProfilerMarker DispatchMarker = new("Jolt.DispatchContactEvents");

        #region Native

        [DllImport(JoltNative.Library, EntryPoint = "JPH_BodyLockInterface_TryGetBody")]
        private static extern IntPtr Native_TryGetBody(IntPtr lockInterface, BodyID id);

        [DllImport(JoltNative.Library, EntryPoint = "JPH_Body_GetPointVelocity")]
        private static extern void Native_GetPointVelocity(IntPtr body, JPH_RVec3* point, JPH_Vec3* outVelocity);

        [DllImport(JoltNative.Library, EntryPoint = "JPH_JoltNative_EstimateCollisionResponse")]
        private static extern void Native_EstimateCollisionResponse(IntPtr body1, IntPtr body2, ContactManifold* manifold,
            CollisionEstimationResult* outResult, ContactSettings* settings, float minVelocityForRestitution, uint numIterations);

        #endregion

        #region Records

        private enum RecordKind : byte { Added, Persisted, Removed }

        [Flags]
        private enum RecordFlags : byte { None = 0, Sensor = 1, HasVelocity = 2, HasImpulse = 4 }

        private struct ContactRecord
        {
            public uint Body1, Body2, Sub1, Sub2;
            public RecordKind Kind;
            public RecordFlags Flags;
            public byte PointCount;
            public Vector3 Normal;           // From body 1 toward body 2.
            public Vector3 RelativeVelocity; // Velocity of body 2 minus body 1 at the first point.
            public Vector3 Impulse;          // Applied to body 2.
            public Vector3 P0, P1, P2, P3;
            public float S0, S1, S2, S3;
        }

        private ContactRecord[] _records;
        private int[] _recordNext;
        private int _recordCount;
        private readonly List<ContactRecord> _overflow = new(64);
        private readonly object _overflowLock = new();

        private uint[] _activations = new uint[64];
        private int _activationCount;
        private readonly List<uint> _activationOverflow = new(16);

        #endregion

        #region Per-body flags (written on the main thread between steps, read by workers)

        // Each array holds, per body index, the full BodyID the flag belongs to, so a reused slot never inherits it.
        private readonly uint[] _stayOwner;    // Has Stay receivers, so it wants Persisted records.
        private readonly uint[] _quietOwner;   // Known to have no receivers at all, so velocity and impulse are skipped.
        private readonly uint[] _ignoredOwner; // Excluded from these callbacks.
        private readonly uint[] _sensorOnlyOwner; // Only sensor contacts are reported, as for a virtual character's inner body.
        private readonly uint[] _removedOwner; // Removed from the world since the last dispatch. Its persisted contacts are recorded.

        // Bodies flagged in _removedOwner, cleared after the dispatch that ended their pairs.
        private readonly List<uint> _removedBodies = new(16);

        // Bodies without a PhysicsBody that belong to another object, such as characters. Main thread only.
        private struct BodyOwner
        {
            public GameObject GameObject;
            public PhysicsShape Shape;
        }

        private readonly Dictionary<uint, BodyOwner> _bodyOwners = new(16);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        private static bool Has(uint[] owners, uint id)
        {
            uint index = id & IndexMask;
            return index < (uint)owners.Length && owners[index] == id;
        }

        private static void Set(uint[] owners, uint id, bool value)
        {
            uint index = id & IndexMask;
            if (index >= (uint)owners.Length)
                return;

            if (value)
                owners[index] = id;
            else if (owners[index] == id)
                owners[index] = InvalidBodyID;
        }

        #endregion

        #region Pairs

        private enum PairStatus : byte { Free, Touching, Sleeping }

        private struct PairSide
        {
            public BodyID Id;
            public PhysicsBody Body;
            public PhysicsShape Shape;
            public GameObject GameObject;
            public uint ShapeSub;
            public bool Owned;
            public bool HadBody;
            public bool HadShape;
            public ContactReceiverSet ShapeSet;
            public ContactReceiverSet BodySet;
        }

        private struct PairState
        {
            public ulong Key;
            public PairStatus Status;
            public bool IsTrigger;
            public bool Began;
            public bool Resolved;
            public bool Detached; // Ended by a body removal and already gone from the pair map.
            public uint Sub1, Sub2; // Sub-shape IDs of the first record of the latest step that touched.
            public int SubContacts;
            public int PointCount;
            public int TouchStep;
            public int ExitStep;
            public int FirstRecord;
            public int LastRecord;
            public int WakeDeadline;
            public int SleepSlot;
            public int SleepNext1, SleepPrev1, SleepNext2, SleepPrev2;
            public int NextFree;
            public Vector3 Normal;
            public Vector3 RelativeVelocity;
            public Vector3 Impulse;
            public PairSide Side1, Side2;
        }

        private struct PendingEvent
        {
            public int Pair;
            public ContactPhase Phase;
        }

        private PairState[] _pairs = new PairState[256];
        private int _pairHighWater;
        private int _freePair = -1;
        private readonly PairMap _pairIndex = new(256);

        private readonly List<int> _touched = new(256);
        private readonly List<int> _exitCandidates = new(64);
        private readonly List<int> _sleeping = new(64);
        private readonly Dictionary<uint, int> _sleepHead = new(64);
        private readonly List<int> _wakeChecks = new(16);
        private readonly List<PendingEvent> _events = new(256);
        private readonly JoltCollision _collision = new();
        private readonly List<int> _released = new(64);
        private int _sleepCursor;

        #endregion

        private readonly PhysicsSystem _system;
        private readonly IntPtr _bodyInterface;
        private readonly IntPtr _lockInterfaceNoLock;
        private readonly float _minVelocityForRestitution;
        private readonly uint _numVelocitySteps;

        private volatile bool _enabled;
        private volatile bool _muted;
        private volatile bool _primeAll;
        private volatile int _removedCount;
        private volatile bool _estimateStay;
        private volatile int _sleepingCount;
        private bool _ignoreSweepPending;
        private bool _dispatching;
        private bool _disposed;
        private int _step;
        private int _primeStep;
        private int _interestVersion;

        public ContactEventDispatcher(PhysicsSystem system, uint maxBodies, in PhysicsSettings settings)
        {
            _system = system;
            _bodyInterface = system.BodyInterface.Handle;
            _lockInterfaceNoLock = system.BodyLockInterfaceNoLock.Handle;
            _minVelocityForRestitution = settings.MinVelocityForRestitution;
            _numVelocitySteps = settings.NumVelocitySteps == 0 ? 10u : settings.NumVelocitySteps;

            int bodies = (int)Math.Max(1u, Math.Min(maxBodies, IndexMask + 1));
            _stayOwner = NewOwnerArray(bodies);
            _quietOwner = NewOwnerArray(bodies);
            _ignoredOwner = NewOwnerArray(bodies);
            _sensorOnlyOwner = NewOwnerArray(bodies);
            _removedOwner = NewOwnerArray(bodies);

            _records = new ContactRecord[1024];
            _recordNext = new int[1024];

            _enabled = true;
            _muted = !JoltContactEvents.Enabled;
            _estimateStay = JoltContactEvents.EstimateImpulseOnStay;
            _interestVersion = JoltContactDispatch.InterestVersion;
        }

        private static uint[] NewOwnerArray(int length)
        {
            uint[] a = new uint[length];
            for (int i = 0; i < a.Length; i++)
                a[i] = InvalidBodyID;
            return a;
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            _enabled = false;
            ForgetAllPairs();
        }

        #region Worker thread

        /// <summary>Called from Jolt's OnContactAdded and OnContactPersisted on worker threads while bodies are locked.</summary>
        public void RecordContact(BodyID body1, BodyID body2, ContactManifold* manifold, ContactSettings* settings, bool persisted)
        {
            if (!_enabled)
                return;

            uint id1 = body1.Id, id2 = body2.Id;
            if (Has(_ignoredOwner, id1) || Has(_ignoredOwner, id2))
                return;

            if (!settings->IsSensor && (Has(_sensorOnlyOwner, id1) || Has(_sensorOnlyOwner, id2)))
                return;

            bool wantsData;
            bool estimate;

            if (persisted)
            {
                if (!_muted && (Has(_stayOwner, id1) || Has(_stayOwner, id2)))
                {
                    wantsData = true;
                    estimate = _estimateStay;
                }
                else if (_primeAll || (_removedCount > 0 && (Has(_removedOwner, id1) || Has(_removedOwner, id2))))
                {
                    // A pair that begins again. It gets the same data as a new contact.
                    wantsData = !_muted && !(Has(_quietOwner, id1) && Has(_quietOwner, id2));
                    estimate = wantsData;
                }
                else
                {
                    return;
                }
            }
            else
            {
                wantsData = !_muted && !(Has(_quietOwner, id1) && Has(_quietOwner, id2));
                estimate = wantsData;
            }

            ContactRecord[] records = _records;
            int index = Interlocked.Increment(ref _recordCount) - 1;

            if (index < records.Length)
            {
                FillContact(ref records[index], id1, id2, manifold, settings, persisted, wantsData, estimate);
            }
            else
            {
                ContactRecord record = default;
                FillContact(ref record, id1, id2, manifold, settings, persisted, wantsData, estimate);
                lock (_overflowLock)
                    _overflow.Add(record);
            }
        }

        private void FillContact(ref ContactRecord r, uint id1, uint id2, ContactManifold* m, ContactSettings* s,
                                 bool persisted, bool wantsData, bool estimate)
        {
            r.Body1 = id1;
            r.Body2 = id2;
            r.Sub1 = m->SubShapeID1.Value;
            r.Sub2 = m->SubShapeID2.Value;
            r.Kind = persisted ? RecordKind.Persisted : RecordKind.Added;
            r.Flags = s->IsSensor ? RecordFlags.Sensor : RecordFlags.None;
            r.RelativeVelocity = default;
            r.Impulse = default;

            float3 n = m->WorldSpaceNormal;
            r.Normal = new Vector3(n.x, n.y, n.z);

            uint size = Math.Min(m->RelativeContactPointsOn1.Size, m->RelativeContactPointsOn2.Size);
            int count = (int)Math.Min(size, (uint)MaxPointsPerRecord);
            r.PointCount = (byte)count;

            Span<JPH_Vec3> on1 = m->RelativeContactPointsOn1.Values;
            Span<JPH_Vec3> on2 = m->RelativeContactPointsOn2.Values;
            for (int k = 0; k < count; k++)
            {
                JPH_Vec3 a = on1[k], b = on2[k];
                Vector3 point = new Vector3(
                    (float)(m->BaseOffset.x + (a.x + b.x) * 0.5f),
                    (float)(m->BaseOffset.y + (a.y + b.y) * 0.5f),
                    (float)(m->BaseOffset.z + (a.z + b.z) * 0.5f));

                float separation = (b.x - a.x) * n.x + (b.y - a.y) * n.y + (b.z - a.z) * n.z;
                switch (k)
                {
                    case 0: r.P0 = point; r.S0 = separation; break;
                    case 1: r.P1 = point; r.S1 = separation; break;
                    case 2: r.P2 = point; r.S2 = separation; break;
                    default: r.P3 = point; r.S3 = separation; break;
                }
            }

            if (!wantsData || count == 0)
                return;

            IntPtr b1 = Native_TryGetBody(_lockInterfaceNoLock, new BodyID(id1));
            IntPtr b2 = Native_TryGetBody(_lockInterfaceNoLock, new BodyID(id2));

            if (b1 == IntPtr.Zero || b2 == IntPtr.Zero)
                return;

            JPH_RVec3 at;
            at.x = m->BaseOffset.x + on1[0].x;
            at.y = m->BaseOffset.y + on1[0].y;
            at.z = m->BaseOffset.z + on1[0].z;
            at.w = 0;

            JPH_Vec3 v1, v2;
            Native_GetPointVelocity(b1, &at, &v1);
            Native_GetPointVelocity(b2, &at, &v2);
            r.RelativeVelocity = new Vector3(v2.x - v1.x, v2.y - v1.y, v2.z - v1.z);
            r.Flags |= RecordFlags.HasVelocity;

            if (!estimate || s->IsSensor)
                return;

            CollisionEstimationResult result;
            Native_EstimateCollisionResponse(b1, b2, m, &result, s, _minVelocityForRestitution, _numVelocitySteps);

            float total = 0f;
            uint impulses = Math.Min(result.NumContactImpulses, 64u);
            for (uint k = 0; k < impulses; k++)
                total += result.ContactImpulses[k];

            float3 friction = result.FrictionImpulse;
            r.Impulse = new Vector3(n.x * total + friction.x, n.y * total + friction.y, n.z * total + friction.z);
            r.Flags |= RecordFlags.HasImpulse;
        }

        /// <summary>Called from Jolt's OnContactRemoved on worker threads. Bodies must not be touched here.</summary>
        public void RecordRemoved(SubShapeIDPair* pair)
        {
            if (!_enabled)
                return;

            uint id1 = pair->Body1.Id, id2 = pair->Body2.Id;
            if (Has(_ignoredOwner, id1) || Has(_ignoredOwner, id2))
                return;

            ContactRecord[] records = _records;
            int index = Interlocked.Increment(ref _recordCount) - 1;

            if (index < records.Length)
            {
                ref ContactRecord r = ref records[index];
                r.Body1 = id1; r.Body2 = id2; r.Sub1 = pair->Sub1.Value; r.Sub2 = pair->Sub2.Value;
                r.Kind = RecordKind.Removed; r.Flags = RecordFlags.None; r.PointCount = 0;
            }
            else
            {
                ContactRecord r = default;
                r.Body1 = id1; r.Body2 = id2; r.Sub1 = pair->Sub1.Value; r.Sub2 = pair->Sub2.Value;
                r.Kind = RecordKind.Removed;
                lock (_overflowLock)
                    _overflow.Add(r);
            }
        }

        /// <summary>Called from Jolt's OnBodyActivated on any thread. Only needed while some pair sleeps.</summary>
        public void RecordActivated(BodyID body)
        {
            if (!_enabled || _sleepingCount == 0)
                return;

            uint[] activations = _activations;
            int index = Interlocked.Increment(ref _activationCount) - 1;

            if (index < activations.Length)
                activations[index] = body.Id;
            else
                lock (_overflowLock)
                    _activationOverflow.Add(body.Id);
        }

        #endregion

        #region Main thread

        /// <summary>Excludes or re-includes a body. Pairs it is already part of are dropped without Exit.</summary>
        public void SetIgnored(BodyID body, bool ignored)
        {
            Set(_ignoredOwner, body.Id, ignored);
            if (ignored)
                _ignoreSweepPending = true;
        }

        /// <summary>Reports the body's contacts as contacts of <paramref name="owner"/>, with body = null and collider =
        /// <paramref name="shape"/>. With <paramref name="sensorContactsOnly"/> its non-sensor contacts are skipped.</summary>
        public void SetBodyOwner(BodyID body, GameObject owner, PhysicsShape shape, bool sensorContactsOnly)
        {
            _bodyOwners[body.Id] = new BodyOwner { GameObject = owner, Shape = shape };
            Set(_sensorOnlyOwner, body.Id, sensorContactsOnly);

            if (sensorContactsOnly)
                _ignoreSweepPending = true;
        }

        public void ClearBodyOwner(BodyID body)
        {
            _bodyOwners.Remove(body.Id);
            Set(_sensorOnlyOwner, body.Id, false);
        }

        /// <summary>
        /// Stops or resumes the callbacks. Pairs stay tracked while muted. Unmuting makes every touching pair begin
        /// again, so it gets Enter at the next dispatch and Stay after that.
        /// </summary>
        public void SetMuted(bool muted)
        {
            if (_disposed || _muted == muted)
                return;

            _muted = muted;
            if (muted)
                return;

            for (int index = 0; index < _pairHighWater; index++)
            {
                ref PairState p = ref _pairs[index];
                if (p.Status != PairStatus.Free)
                    p.Began = true;
            }

            // Resting pairs only report persisted contacts, and those are skipped for bodies without Stay receivers.
            // Record all of them in the next step so every touching pair gets its Enter with contact data.
            _primeStep = _step + 1;
            _primeAll = true;
        }

        /// <summary>
        /// Called when a body leaves the world. Its pairs get Exit at the next dispatch. When it comes back before
        /// the next step, Jolt reports its contacts as persisted, so those are recorded for one step and begin new pairs.
        /// </summary>
        public void OnBodyRemoved(BodyID body)
        {
            uint id = body.Id;
            if (_disposed || Has(_removedOwner, id))
                return;

            Set(_removedOwner, id, true);
            _removedBodies.Add(id);
            _removedCount = _removedBodies.Count;
        }

        /// <summary>Processes the records of the last step and sends the callbacks. Main thread, after PhysicsSystem.Update.</summary>
        public void Dispatch()
        {
            if (_disposed || _dispatching)
                return;

            if (_muted == JoltContactEvents.Enabled)
                SetMuted(!JoltContactEvents.Enabled);

            _dispatching = true;
            DispatchMarker.Begin();
            try
            {
                _step++;
                JoltContactDispatch.AdvanceStep();

                bool prime = _primeAll && _primeStep <= _step;

                // Before the records, so contacts of a body that left and came back begin new pairs.
                if (_removedBodies.Count > 0)
                    EndPairsOfRemovedBodies();

                int count = TakeRecords();
                for (int i = 0; i < count; i++)
                    ProcessRecord(i);

                if (_ignoreSweepPending)
                    SweepIgnored();

                ProcessActivations();

                // Receivers changed outside a contact, through event subscriptions or RefreshReceivers. Re-derive the flags.
                if (_interestVersion != JoltContactDispatch.InterestVersion)
                {
                    _interestVersion = JoltContactDispatch.InterestVersion;
                    for (int i = 0; i < _quietOwner.Length; i++)
                        _quietOwner[i] = InvalidBodyID;
                    RefreshAllInterest();
                }

                // Enter and Stay go first, so a pair that began and ended within one step gets Enter, then Exit.
                BuildTouchEvents();
                if (prime && !_muted)
                    BeginUntouchedPairs();

                ProcessExitCandidates();
                ProcessWakeChecks();
                ValidateSleepingPairs();

                SendEvents();
                ReleaseExited();

                // Unmuting again during this dispatch moved the prime step on, so keep it for that step.
                if (prime && _primeStep <= _step)
                    _primeAll = false;

                _touched.Clear();
                _exitCandidates.Clear();

                JoltContactDispatch.PurgeSome(8);
            }
            finally
            {
                DispatchMarker.End();
                _dispatching = false;
                _enabled = !_disposed;
                _estimateStay = JoltContactEvents.EstimateImpulseOnStay;
            }
        }

        // Ends every pair of a body that left the world. The pair leaves the map now, so a record of this step for
        // the same two bodies begins a new pair, and its Exit is sent before that pair's Enter.
        private void EndPairsOfRemovedBodies()
        {
            for (int index = 0; index < _pairHighWater; index++)
            {
                ref PairState p = ref _pairs[index];
                if (p.Status == PairStatus.Free)
                    continue;

                if (!Has(_removedOwner, (uint)(p.Key >> 32)) && !Has(_removedOwner, (uint)p.Key))
                    continue;

                RemoveSleeping(index);
                _pairIndex.Remove(p.Key);
                p.Detached = true;
                QueueExit(index);
            }

            // The step that needed their persisted contacts is done. A removal made by a handler below flags anew.
            for (int i = 0; i < _removedBodies.Count; i++)
                Set(_removedOwner, _removedBodies[i], false);

            _removedBodies.Clear();
            _removedCount = 0;
        }

        // After unmuting, pairs that had no record this step, which are the sleeping ones, get their Enter without
        // contact points.
        private void BeginUntouchedPairs()
        {
            for (int index = 0; index < _pairHighWater; index++)
            {
                ref PairState p = ref _pairs[index];
                if (p.Status == PairStatus.Free || !p.Began || p.TouchStep == _step)
                    continue;

                if (!p.Resolved)
                    ResolvePair(ref p);

                p.Began = false;
                _events.Add(new PendingEvent { Pair = index, Phase = ContactPhase.Enter });
            }
        }

        private int TakeRecords()
        {
            int written = _recordCount;
            int inArray = Math.Min(written, _records.Length);
            int overflow = _overflow.Count;
            int total = inArray + overflow;

            if (overflow > 0 || written > _records.Length)
            {
                int capacity = _records.Length;
                while (capacity < total + total / 2)
                    capacity *= 2;
                Array.Resize(ref _records, capacity);
                for (int i = 0; i < overflow; i++)
                    _records[inArray + i] = _overflow[i];
                _overflow.Clear();
            }

            if (_recordNext.Length < _records.Length)
                _recordNext = new int[_records.Length];

            _recordCount = 0;
            return total;
        }

        private void ProcessRecord(int i)
        {
            ref ContactRecord r = ref _records[i];

            // Jolt sorts these by BodyID. Keep the pair key canonical regardless.
            if (r.Body1 > r.Body2)
                SwapRecord(ref r);

            ulong key = ((ulong)r.Body1 << 32) | r.Body2;

            if (r.Kind == RecordKind.Removed)
            {
                if (!_pairIndex.TryGetValue(key, out int removedIndex))
                    return;

                ref PairState rp = ref _pairs[removedIndex];
                if (rp.SubContacts > 0)
                    rp.SubContacts--;

                if (rp.SubContacts == 0 && rp.Status == PairStatus.Touching && rp.ExitStep != _step)
                {
                    rp.ExitStep = _step;
                    _exitCandidates.Add(removedIndex);
                }

                return;
            }

            if (!_pairIndex.TryGetValue(key, out int index))
                index = AllocatePair(key, (r.Flags & RecordFlags.Sensor) != 0);

            ref PairState p = ref _pairs[index];

            if (r.Kind == RecordKind.Added)
                p.SubContacts++;
            else if (p.SubContacts == 0)
                p.SubContacts = 1; // A persisted contact of a pair whose Added was never seen.

            if (p.Status == PairStatus.Sleeping)
            {
                RemoveSleeping(index);
                p.Status = PairStatus.Touching;
            }

            _recordNext[i] = -1;
            if (p.TouchStep != _step)
            {
                p.TouchStep = _step;
                p.FirstRecord = i;
                p.LastRecord = i;
                p.Sub1 = r.Sub1;
                p.Sub2 = r.Sub2;
                _touched.Add(index);
            }
            else
            {
                _recordNext[p.LastRecord] = i;
                p.LastRecord = i;
            }
        }

        private static void SwapRecord(ref ContactRecord r)
        {
            (r.Body1, r.Body2) = (r.Body2, r.Body1);
            (r.Sub1, r.Sub2) = (r.Sub2, r.Sub1);
            r.Normal = -r.Normal;
            r.RelativeVelocity = -r.RelativeVelocity;
            r.Impulse = -r.Impulse;
        }

        private int AllocatePair(ulong key, bool isTrigger)
        {
            int index;
            if (_freePair >= 0)
            {
                index = _freePair;
                _freePair = _pairs[index].NextFree;
            }
            else
            {
                if (_pairHighWater == _pairs.Length)
                    Array.Resize(ref _pairs, _pairs.Length * 2);

                index = _pairHighWater++;
            }

            ref PairState p = ref _pairs[index];
            p = default;
            p.Key = key;
            p.Status = PairStatus.Touching;
            p.IsTrigger = isTrigger;
            p.Began = true;
            p.TouchStep = int.MinValue;
            p.ExitStep = int.MinValue;
            p.SleepSlot = -1;
            p.SleepNext1 = p.SleepPrev1 = p.SleepNext2 = p.SleepPrev2 = -1;
            p.NextFree = -1;
            _pairIndex.Add(key, index);
            return index;
        }

        private void ProcessActivations()
        {
            int count = Math.Min(_activationCount, _activations.Length);
            int overflow = _activationOverflow.Count;

            if (_sleeping.Count > 0)
            {
                for (int i = 0; i < count; i++)
                    MarkWaking(_activations[i]);
                for (int i = 0; i < overflow; i++)
                    MarkWaking(_activationOverflow[i]);
            }

            if (_activationCount > _activations.Length)
                Array.Resize(ref _activations, Math.Max(_activations.Length * 2, _activationCount + overflow));

            _activationOverflow.Clear();
            _activationCount = 0;
        }

        private void MarkWaking(uint bodyId)
        {
            if (!_sleepHead.TryGetValue(bodyId, out int index))
                return;

            while (index >= 0)
            {
                ref PairState p = ref _pairs[index];
                if (p.WakeDeadline == 0)
                {
                    p.WakeDeadline = _step + WakeGraceSteps;
                    _wakeChecks.Add(index);
                }

                index = (uint)(p.Key >> 32) == bodyId ? p.SleepNext1 : p.SleepNext2;
            }
        }

        private void ProcessExitCandidates()
        {
            BodyInterface bi = _system.BodyInterface;
            for (int i = 0; i < _exitCandidates.Count; i++)
            {
                int index = _exitCandidates[i];

                ref PairState p = ref _pairs[index];
                if (p.Status != PairStatus.Touching || p.SubContacts > 0)
                    continue;

                BodyID b1 = new BodyID((uint)(p.Key >> 32));
                BodyID b2 = new BodyID((uint)p.Key);

                // Jolt removes the contacts of bodies that fall asleep. Unity keeps such pairs touching without
                // Exit, so do the same while both bodies are still in the world and neither is awake.
                bool asleep = bi.IsAdded(b1) && bi.IsAdded(b2) && !bi.IsActive(b1) && !bi.IsActive(b2);
                if (asleep)
                    AddSleeping(index);
                else
                    QueueExit(index);
            }
        }

        private void ProcessWakeChecks()
        {
            if (_wakeChecks.Count == 0)
                return;

            BodyInterface bi = _system.BodyInterface;
            for (int i = _wakeChecks.Count - 1; i >= 0; i--)
            {
                int index = _wakeChecks[i];
                ref PairState p = ref _pairs[index];

                if (p.Status != PairStatus.Sleeping)
                {
                    p.WakeDeadline = 0;
                    RemoveAtSwapBack(_wakeChecks, i);
                    continue;
                }

                if (_step < p.WakeDeadline)
                    continue;

                p.WakeDeadline = 0;
                RemoveAtSwapBack(_wakeChecks, i);

                // Awake for a couple of steps without a contact between them, so they separated.
                BodyID b1 = new BodyID((uint)(p.Key >> 32));
                BodyID b2 = new BodyID((uint)p.Key);

                if (bi.IsActive(b1) || bi.IsActive(b2) || !bi.IsAdded(b1) || !bi.IsAdded(b2))
                {
                    RemoveSleeping(index);
                    QueueExit(index);
                }
            }
        }

        // Jolt reports nothing when a sleeping body is removed or destroyed, so check a few sleeping pairs per step.
        private void ValidateSleepingPairs()
        {
            int budget = Math.Min(SleepValidationBudget, _sleeping.Count);
            if (budget == 0)
                return;

            BodyInterface bi = _system.BodyInterface;
            for (int n = 0; n < budget && _sleeping.Count > 0; n++)
            {
                if (_sleepCursor >= _sleeping.Count)
                    _sleepCursor = 0;

                int index = _sleeping[_sleepCursor];
                ref PairState p = ref _pairs[index];

                bool gone = SideDestroyed(in p.Side1) || SideDestroyed(in p.Side2)
                            || !bi.IsAdded(new BodyID((uint)(p.Key >> 32))) || !bi.IsAdded(new BodyID((uint)p.Key));

                if (gone)
                {
                    RemoveSleeping(index); // Swaps another pair into _sleepCursor.
                    QueueExit(index);
                }
                else
                {
                    _sleepCursor++;
                }
            }
        }

        private static bool SideDestroyed(in PairSide side)
            => (side.HadBody && !side.Body) || (!side.HadBody && side.HadShape && !side.Shape)
               || (side.Owned && !side.GameObject);

        private void SweepIgnored()
        {
            _ignoreSweepPending = false;
            for (int index = 0; index < _pairHighWater; index++)
            {
                ref PairState p = ref _pairs[index];
                if (p.Status == PairStatus.Free)
                    continue;

                uint id1 = (uint)(p.Key >> 32), id2 = (uint)p.Key;
                bool drop = Has(_ignoredOwner, id1) || Has(_ignoredOwner, id2)
                            || (!p.IsTrigger && (Has(_sensorOnlyOwner, id1) || Has(_sensorOnlyOwner, id2)));

                if (!drop)
                    continue;

                if (p.Status == PairStatus.Sleeping)
                    RemoveSleeping(index);

                p.Began = false;
                p.SubContacts = 0;
                p.TouchStep = int.MinValue;
                ReleasePair(index);
            }

            for (int i = _touched.Count - 1; i >= 0; i--)
                if (_pairs[_touched[i]].Status == PairStatus.Free)
                    RemoveAtSwapBack(_touched, i);
        }

        private void RefreshAllInterest()
        {
            // Stay interest is only ever added per pair, so clear it first. A body that lost its last Stay receiver
            // then stops recording persisted contacts. A body in no pair gets an Added record before it matters.
            for (int index = 0; index < _pairHighWater; index++)
            {
                ref PairState p = ref _pairs[index];
                if (p.Status == PairStatus.Free)
                    continue;

                Set(_stayOwner, (uint)(p.Key >> 32), false);
                Set(_stayOwner, (uint)p.Key, false);
            }

            for (int index = 0; index < _pairHighWater; index++)
            {
                ref PairState p = ref _pairs[index];
                if (p.Status == PairStatus.Free || !p.Resolved)
                    continue;

                JoltContactDispatch.RefreshIfDirty(p.Side1.ShapeSet);
                JoltContactDispatch.RefreshIfDirty(p.Side1.BodySet);
                JoltContactDispatch.RefreshIfDirty(p.Side2.ShapeSet);
                JoltContactDispatch.RefreshIfDirty(p.Side2.BodySet);
                UpdateInterest(in p.Side1);
                UpdateInterest(in p.Side2);
            }
        }

        private void BuildTouchEvents()
        {
            for (int i = 0; i < _touched.Count; i++)
            {
                int index = _touched[i];

                ref PairState p = ref _pairs[index];
                if (p.Status == PairStatus.Free)
                    continue;

                // Contact data of this step. Velocity comes from the first record that has it, impulses are summed over sub-shape manifolds.
                bool haveVelocity = false;
                Vector3 impulse = default;
                bool haveImpulse = false;
                int points = 0;
                for (int r = p.FirstRecord; r >= 0; r = _recordNext[r])
                {
                    ref ContactRecord record = ref _records[r];
                    if (r == p.FirstRecord)
                        p.Normal = record.Normal;

                    points += record.PointCount;

                    if (!haveVelocity && (record.Flags & RecordFlags.HasVelocity) != 0)
                    {
                        p.RelativeVelocity = record.RelativeVelocity;
                        haveVelocity = true;
                    }

                    if ((record.Flags & RecordFlags.HasImpulse) != 0)
                    {
                        impulse += record.Impulse;
                        haveImpulse = true;
                    }
                }
                p.Impulse = haveImpulse ? impulse : Vector3.zero;
                p.PointCount = points;

                // Nothing is sent while muted. The pair keeps Began, or gets it back when unmuted.
                if (_muted)
                    continue;

                if (!p.Resolved)
                    ResolvePair(ref p);

                if (p.Began)
                {
                    p.Began = false;
                    _events.Add(new PendingEvent { Pair = index, Phase = ContactPhase.Enter });
                }
                else
                {
                    HandlerMask stay = JoltContactDispatch.Bit(ContactPhase.Stay, p.IsTrigger);
                    if (((SideMask(in p.Side1) | SideMask(in p.Side2)) & stay) != 0)
                    {
                        UpdateLeaf(ref p.Side1, p.FirstRecord, true);
                        UpdateLeaf(ref p.Side2, p.FirstRecord, false);
                        _events.Add(new PendingEvent { Pair = index, Phase = ContactPhase.Stay });
                    }
                }
            }
        }

        private void QueueExit(int index)
        {
            ref PairState p = ref _pairs[index];
            if (p.Status == PairStatus.Free)
                return;

            p.Status = PairStatus.Free; // The slot is recycled in ReleaseExited, after the callbacks ran.
            _released.Add(index);

            // Like turning the callbacks off, a pair that ends while muted gets no Exit.
            if (_muted)
                return;

            if (!p.Resolved)
                ResolvePair(ref p);

            _events.Add(new PendingEvent { Pair = index, Phase = ContactPhase.Exit });
        }

        private void ReleaseExited()
        {
            for (int i = 0; i < _released.Count; i++)
                ReleasePair(_released[i]);
            _released.Clear();
        }

        private void ReleasePair(int index)
        {
            ref PairState p = ref _pairs[index];
            if (p.SleepSlot >= 0)
                RemoveSleeping(index);

            if (p.WakeDeadline != 0)
            {
                int pending = _wakeChecks.IndexOf(index);
                if (pending >= 0)
                    RemoveAtSwapBack(_wakeChecks, pending);
            }

            JoltContactDispatch.ReleaseFromPair(p.Side1.ShapeSet);
            JoltContactDispatch.ReleaseFromPair(p.Side1.BodySet);
            JoltContactDispatch.ReleaseFromPair(p.Side2.ShapeSet);
            JoltContactDispatch.ReleaseFromPair(p.Side2.BodySet);

            // A detached pair's key may already belong to a new pair.
            if (!p.Detached)
                _pairIndex.Remove(p.Key);

            p = default;
            p.Status = PairStatus.Free;
            p.SleepSlot = -1;
            p.NextFree = _freePair;
            _freePair = index;
        }

        private void ForgetAllPairs()
        {
            for (int index = 0; index < _pairHighWater; index++)
            {
                ref PairState p = ref _pairs[index];
                JoltContactDispatch.ReleaseFromPair(p.Side1.ShapeSet);
                JoltContactDispatch.ReleaseFromPair(p.Side1.BodySet);
                JoltContactDispatch.ReleaseFromPair(p.Side2.ShapeSet);
                JoltContactDispatch.ReleaseFromPair(p.Side2.BodySet);
                p = default;
            }

            _pairHighWater = 0;
            _freePair = -1;
            _pairIndex.Clear();
            _touched.Clear();
            _exitCandidates.Clear();
            _sleeping.Clear();
            _sleepHead.Clear();
            _wakeChecks.Clear();
            _events.Clear();
            _released.Clear();
            _sleepingCount = 0;
            _recordCount = 0;
            _activationCount = 0;
            _primeAll = false;

            for (int i = 0; i < _removedBodies.Count; i++)
                Set(_removedOwner, _removedBodies[i], false);

            _removedBodies.Clear();
            _removedCount = 0;
            lock (_overflowLock)
            {
                _overflow.Clear();
                _activationOverflow.Clear();
            }
        }

        #endregion

        #region Sides and receivers

        private void ResolvePair(ref PairState p)
        {
            p.Resolved = true;

            ResolveSide(ref p.Side1, (uint)(p.Key >> 32), p.Sub1);
            ResolveSide(ref p.Side2, (uint)p.Key, p.Sub2);
        }

        private void ResolveSide(ref PairSide side, uint id, uint sub)
        {
            side.Id = new BodyID(id);
            side.ShapeSub = sub;

            GameObject shapeObject, bodyObject;
            if (_bodyOwners.TryGetValue(id, out BodyOwner owner))
            {
                // A character's body is reported as the character's GameObject and shape.
                side.Owned = true;
                side.Body = null;
                side.Shape = owner.Shape ? owner.Shape : null;
                side.HadBody = false;
                side.HadShape = side.Shape;
                shapeObject = owner.GameObject ? owner.GameObject : null;
                bodyObject = null;
            }
            else
            {
                side.Owned = false;
                side.Shape = JoltContactDispatch.ResolveCollider(_bodyInterface, side.Id, new SubShapeID(sub), out side.Body);
                side.HadBody = side.Body;
                side.HadShape = side.Shape;
                shapeObject = side.HadShape ? side.Shape.gameObject : null;
                bodyObject = side.HadBody ? side.Body.gameObject : null;
            }

            side.GameObject = shapeObject ? shapeObject : bodyObject;

            side.ShapeSet = shapeObject ? JoltContactDispatch.AcquireForPair(shapeObject) : null;
            side.BodySet = bodyObject && !ReferenceEquals(bodyObject, shapeObject)
                ? JoltContactDispatch.AcquireForPair(bodyObject)
                : null;

            UpdateInterest(in side);
        }

        private void UpdateInterest(in PairSide side)
        {
            uint id = side.Id.Id;
            HandlerMask mask = SideMask(in side);

            if ((mask & HandlerMask.AnyStay) != 0)
                Set(_stayOwner, id, true);

            // Only a body whose receivers all live on one GameObject can be known quiet. A compound child that was
            // not hit here may still have scripts.
            bool singleObject = side.BodySet == null;
            Set(_quietOwner, id, mask == HandlerMask.None && singleObject);
        }

        private static HandlerMask SideMask(in PairSide side)
            => (side.ShapeSet != null ? side.ShapeSet.Mask : HandlerMask.None)
               | (side.BodySet != null ? side.BodySet.Mask : HandlerMask.None);

        private void UpdateLeaf(ref PairSide side, int firstRecord, bool first)
        {
            if (side.Owned)
                return;

            // Keep the cached collider when any manifold of this step still uses its sub-shape.
            uint candidate = 0;
            bool haveCandidate = false;
            for (int r = firstRecord; r >= 0; r = _recordNext[r])
            {
                uint sub = first ? _records[r].Sub1 : _records[r].Sub2;
                if (sub == side.ShapeSub)
                    return;

                if (!haveCandidate)
                {
                    candidate = sub;
                    haveCandidate = true;
                }
            }

            if (!haveCandidate)
                return;

            PhysicsShape shape = JoltContactDispatch.ResolveCollider(_bodyInterface, side.Id, new SubShapeID(candidate), out _);
            side.ShapeSub = candidate;

            if (shape)
            {
                side.Shape = shape;
                side.GameObject = shape.gameObject;
            }
        }

        #endregion

        #region Sleeping pairs

        private void AddSleeping(int index)
        {
            ref PairState p = ref _pairs[index];
            p.Status = PairStatus.Sleeping;
            p.WakeDeadline = 0;
            p.SleepSlot = _sleeping.Count;
            _sleeping.Add(index);
            _sleepingCount = _sleeping.Count;

            uint id1 = (uint)(p.Key >> 32), id2 = (uint)p.Key;
            p.SleepPrev1 = -1;
            p.SleepNext1 = _sleepHead.TryGetValue(id1, out int head1) ? head1 : -1;

            if (p.SleepNext1 >= 0) SetPrev(p.SleepNext1, id1, index);

            _sleepHead[id1] = index;

            p.SleepPrev2 = -1;
            p.SleepNext2 = _sleepHead.TryGetValue(id2, out int head2) ? head2 : -1;

            if (p.SleepNext2 >= 0) SetPrev(p.SleepNext2, id2, index);

            _sleepHead[id2] = index;
        }

        private void RemoveSleeping(int index)
        {
            ref PairState p = ref _pairs[index];
            if (p.SleepSlot < 0)
                return;

            int slot = p.SleepSlot;
            int last = _sleeping.Count - 1;

            if (slot != last)
            {
                int moved = _sleeping[last];
                _sleeping[slot] = moved;
                _pairs[moved].SleepSlot = slot;
            }

            _sleeping.RemoveAt(last);
            _sleepingCount = _sleeping.Count;
            p.SleepSlot = -1;

            Unlink((uint)(p.Key >> 32), p.SleepPrev1, p.SleepNext1);
            Unlink((uint)p.Key, p.SleepPrev2, p.SleepNext2);
            p.SleepPrev1 = p.SleepNext1 = p.SleepPrev2 = p.SleepNext2 = -1;
        }

        private void Unlink(uint bodyId, int prev, int next)
        {
            if (prev >= 0)
                SetNext(prev, bodyId, next);
            else if (next >= 0)
                _sleepHead[bodyId] = next;
            else
                _sleepHead.Remove(bodyId);

            if (next >= 0)
                SetPrev(next, bodyId, prev);
        }

        private void SetPrev(int index, uint bodyId, int value)
        {
            ref PairState q = ref _pairs[index];
            if ((uint)(q.Key >> 32) == bodyId) q.SleepPrev1 = value;
            else q.SleepPrev2 = value;
        }

        private void SetNext(int index, uint bodyId, int value)
        {
            ref PairState q = ref _pairs[index];
            if ((uint)(q.Key >> 32) == bodyId) q.SleepNext1 = value;
            else q.SleepNext2 = value;
        }

        private static void RemoveAtSwapBack(List<int> list, int i)
        {
            int last = list.Count - 1;
            list[i] = list[last];
            list.RemoveAt(last);
        }

        #endregion

        #region Sending

        private void SendEvents()
        {
            // A handler may turn the callbacks off. The rest of this step's callbacks are dropped then.
            for (int e = 0; e < _events.Count && !_disposed && !_muted; e++)
            {
                PendingEvent pending = _events[e];
                ref PairState p = ref _pairs[pending.Pair];
                bool trigger = p.IsTrigger;
                HandlerMask bit = JoltContactDispatch.Bit(pending.Phase, trigger);

                if ((SideMask(in p.Side1) & bit) != 0)
                    SendToSide(pending.Pair, pending.Phase, true);

                if (_disposed)
                    break;

                p = ref _pairs[pending.Pair];
                if ((SideMask(in p.Side2) & bit) != 0)
                    SendToSide(pending.Pair, pending.Phase, false);
            }

            _events.Clear();

            // Drop the references so the shared instance does not keep destroyed objects alive.
            _collision.Clear();
        }

        private void SendToSide(int index, ContactPhase phase, bool toSide1)
        {
            ref PairState p = ref _pairs[index];
            ref PairSide self = ref toSide1 ? ref p.Side1 : ref p.Side2;
            ref PairSide other = ref toSide1 ? ref p.Side2 : ref p.Side1;

            // Pair data is stored from body 1 toward body 2. Flip it for body 1's point of view.
            float sign = toSide1 ? -1f : 1f;
            Vector3 normal = p.Normal * sign;
            Vector3 relativeVelocity = p.RelativeVelocity * -sign;
            Vector3 impulse = p.Impulse * sign;

            // Dispatch never runs nested, so one instance serves every callback of the step.
            bool reuse = JoltContactEvents.ReuseCollisionObjects;
            JoltCollision collision = reuse ? _collision : new JoltCollision();
            collision.Set(other.GameObject, other.Body, other.Shape, other.Id,
                          self.Body, self.Shape, self.Id,
                          normal, relativeVelocity, impulse, p.IsTrigger);

            if (phase != ContactPhase.Exit && p.TouchStep == _step)
            {
                // The shared instance copies the points on first use. One the user may keep gets them now.
                if (reuse)
                    collision.SetPendingContacts(this, p.FirstRecord, sign, p.PointCount);
                else
                    CopyContacts(collision, p.FirstRecord, sign);
            }

            ContactReceiverSet shapeSet = self.ShapeSet;
            ContactReceiverSet bodySet = self.BodySet;
            bool trigger = p.IsTrigger;

            // Handlers may run arbitrary code, so nothing below touches the pair after this point.
            if (shapeSet != null)
                JoltContactDispatch.Deliver(shapeSet, phase, trigger, collision);

            if (bodySet != null && !_disposed)
                JoltContactDispatch.Deliver(bodySet, phase, trigger, collision);
        }

        /// <summary>Appends the contact points of the records starting at <paramref name="firstRecord"/>. Valid until the next step.</summary>
        internal void CopyContacts(JoltCollision collision, int firstRecord, float sign)
        {
            for (int r = firstRecord; r >= 0; r = _recordNext[r])
            {
                ref ContactRecord record = ref _records[r];
                Vector3 n = record.Normal * sign;
                int count = record.PointCount;

                if (count > 0) collision.AddContact(record.P0, n, record.S0);

                if (count > 1) collision.AddContact(record.P1, n, record.S1);

                if (count > 2) collision.AddContact(record.P2, n, record.S2);

                if (count > 3) collision.AddContact(record.P3, n, record.S3);
            }
        }

        #endregion

        #region Pair map

        /// <summary>
        /// Maps a sorted BodyID pair to its index in the pair array. Every contact record does one lookup, and this
        /// open addressing table with linear probing does it in a few nanoseconds, where a Dictionary needs two
        /// interface calls and a division.
        /// </summary>
        private sealed class PairMap
        {
            private ulong[] _keys;
            private int[] _values; // Pair index plus one. Zero marks an empty slot.
            private int _mask;

            public int Count { get; private set; }

            public PairMap(int capacity)
            {
                int size = 16;
                while (size < capacity * 2)
                    size <<= 1;

                Allocate(size);
            }

            [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
            private int Home(ulong key) => (int)((key * 0x9E3779B97F4A7C15UL) >> 32) & _mask;

            public bool TryGetValue(ulong key, out int value)
            {
                ulong[] keys = _keys;
                int[] values = _values;
                int i = Home(key);

                while (true)
                {
                    int v = values[i];
                    if (v == 0)
                    {
                        value = -1;
                        return false;
                    }

                    if (keys[i] == key)
                    {
                        value = v - 1;
                        return true;
                    }

                    i = (i + 1) & _mask;
                }
            }

            /// <summary>Adds a key that is not in the map yet.</summary>
            public void Add(ulong key, int value)
            {
                if ((Count + 1) * 2 > _values.Length)
                    Grow();

                int i = Home(key);
                while (_values[i] != 0)
                    i = (i + 1) & _mask;

                _keys[i] = key;
                _values[i] = value + 1;
                Count++;
            }

            public bool Remove(ulong key)
            {
                int i = Home(key);
                while (true)
                {
                    if (_values[i] == 0)
                        return false;

                    if (_keys[i] == key)
                        break;

                    i = (i + 1) & _mask;
                }

                // Shift later entries of the probe run back into the hole, so no lookup stops early at it.
                int hole = i;
                int j = i;
                while (true)
                {
                    j = (j + 1) & _mask;
                    if (_values[j] == 0)
                        break;

                    int home = Home(_keys[j]);
                    bool reachable = hole <= j ? hole < home && home <= j : hole < home || home <= j;
                    if (reachable)
                        continue;

                    _keys[hole] = _keys[j];
                    _values[hole] = _values[j];
                    hole = j;
                }

                _keys[hole] = 0;
                _values[hole] = 0;
                Count--;
                return true;
            }

            public void Clear()
            {
                Array.Clear(_values, 0, _values.Length);
                Count = 0;
            }

            private void Allocate(int size)
            {
                _keys = new ulong[size];
                _values = new int[size];
                _mask = size - 1;
            }

            private void Grow()
            {
                ulong[] keys = _keys;
                int[] values = _values;
                Allocate(values.Length * 2);
                Count = 0;

                for (int i = 0; i < values.Length; i++)
                {
                    if (values[i] != 0)
                        Add(keys[i], values[i] - 1);
                }
            }
        }

        #endregion
    }
}
