using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Jobs;

#if JOLT_DOUBLE_PRECISION
using JoltRVec3 = Unity.Mathematics.double4;
#else
using JoltRVec3 = Unity.Mathematics.float4;
#endif

namespace Jolt.Physics
{
    /// <summary>How the transform sync moves state between a body and its Unity Transform.</summary>
    public enum BodySyncMode : byte
    {
        /// <summary>
        /// The body's pose is written to the Transform after every step. Script moves of the Transform are not
        /// detected. Used for the parts of a ragdoll that does not follow an animation.
        /// </summary>
        WriteOnly = 0,

        /// <summary>
        /// The body's pose is written to the Transform after every step, and a Transform moved by script teleports
        /// the body. A Transform that was only turned keeps the body's position. Used for dynamic bodies and rigid
        /// characters.
        /// </summary>
        Dynamic = 1,

        /// <summary>
        /// The body follows its Transform through MoveKinematic every step, or moves to a MovePosition or MoveRotation
        /// target, in which case its pose is written back to the Transform. Used for kinematic bodies.
        /// </summary>
        Kinematic = 2,

        /// <summary>
        /// The Transform is never written, and a Transform moved by script teleports the body. Used for static bodies
        /// and implicit static colliders.
        /// </summary>
        Static = 3,

        /// <summary>
        /// A kinematic body that does not follow its Transform. It moves by its own velocity or by MovePosition and
        /// MoveRotation targets, its pose is written to the Transform, and a Transform moved by script teleports it.
        /// </summary>
        KinematicWriteBack = 4,

        /// <summary>
        /// The sync keeps the body's previous and latest step pose, for interpolation and the debug overlay, but never
        /// reads or writes the Transform. The owner writes the Transform itself. Used for the parts of a ragdoll that
        /// follows an animation.
        /// </summary>
        External = 5,
    }

    /// <summary>
    /// Keeps Jolt bodies and their Unity Transforms in step.
    ///
    /// <para>
    /// Before each physics step, a read-only <see cref="IJobParallelForTransform"/> reads every registered
    /// Transform and flags the ones that a script, an Animator or a parent moved since the sync last wrote or saw
    /// them. Those bodies are teleported, and kinematic bodies are driven toward their Transform or their
    /// MovePosition target with MoveKinematic. After each step, one batched native call to
    /// <see cref="BodyInterface.GetPositionsAndRotations"/> reads the simulated poses and a parallel job writes
    /// them to the Transforms. Bodies with interpolation keep the previous and current step's pose and are written
    /// once per frame, before Update, with the pose blended by how far the frame is into the next step. A Transform
    /// that a script moved is not overwritten by the blend, so the next step teleports the body there.
    /// </para>
    /// </summary>
    public sealed class PhysicsTransformSync : IDisposable
    {
        private struct Entry
        {
            public BodySyncMode Mode;
            public byte Interpolate;
            public byte Changed;          // ChangedPosition and ChangedRotation, set by the read job when the Transform left the known pose.
            public byte TargetFlags;      // TargetPositionFlag and TargetRotationFlag mark queued targets.
            public byte TransformDriven;  // The kinematic body follows its Transform and is not written back.
            public byte KinematicMoving;  // Last MoveKinematic gave the body a velocity that must be stopped.
            public byte WatchScale;       // Report scale changes of the Transform, for implicit static colliders.
            public byte ScaleChanged;     // Set by the read job when WatchScale is on and KnownScale changed.

            // Scale signature from ScaleOf that was last seen, for WatchScale.
            public float3 KnownScale;

            // Last pose the sync wrote to the Transform, or read from it.
            public float3 KnownPosition;
            public quaternion KnownRotation;

            public float3 ReadPosition;
            public quaternion ReadRotation;

            // Simulated pose of the previous and the latest step.
            public JoltRVec3 PrevPosition;
            public quaternion PrevRotation;
            public JoltRVec3 CurrPosition;
            public quaternion CurrRotation;

            // Kinematic target. This is the last one sent, or the queued one when TargetFlags is set.
            public JoltRVec3 TargetPosition;
            public quaternion TargetRotation;

            public bool WritesTransform => Mode == BodySyncMode.WriteOnly || Mode == BodySyncMode.Dynamic
                                           || Mode == BodySyncMode.KinematicWriteBack
                                           || (Mode == BodySyncMode.Kinematic && TransformDriven == 0);

            // The body is shown at its interpolated pose, written by the sync or, for External, by the owner.
            public bool ShowsInterpolatedPose => Interpolate != 0 && (WritesTransform || Mode == BodySyncMode.External);
        }

        private const byte TargetPositionFlag = 1;
        private const byte TargetRotationFlag = 2;

        private const byte ChangedPosition = 1;
        private const byte ChangedRotation = 2;

        private readonly bool _readsBodies;
        private readonly Dictionary<uint, int> _idToIndex = new();

        private TransformAccessArray   _transforms;
        private NativeList<BodyID>     _bodyIDs;
        private NativeList<Entry>      _entries;
        private NativeList<JoltRVec3>  _positions;
        private NativeList<quaternion> _rotations;

        private int _count;
        private int _interpolatedCount;

        private JobHandle _pending;

        /// <summary>Creates an empty sync with room for <paramref name="initialCapacity"/> bodies before it grows.</summary>
        /// <param name="readsBodies">False for a sync that only holds static bodies. Nothing is read back after a step.</param>
        public PhysicsTransformSync(bool readsBodies = true, int initialCapacity = 256)
        {
            _readsBodies = readsBodies;
            _transforms = new TransformAccessArray(initialCapacity);
            _bodyIDs    = new NativeList<BodyID>(initialCapacity, Allocator.Persistent);
            _entries    = new NativeList<Entry>(initialCapacity, Allocator.Persistent);
            _positions  = new NativeList<JoltRVec3>(initialCapacity, Allocator.Persistent);
            _rotations  = new NativeList<quaternion>(initialCapacity, Allocator.Persistent);
        }

        /// <summary>The number of registered bodies.</summary>
        public int Count => _count;

        #region Registration

        /// <summary>Registers <paramref name="body"/> as <see cref="BodySyncMode.WriteOnly"/> without interpolation.</summary>
        public void Register(IBodyTransformSync body) => Register(body, BodySyncMode.WriteOnly, false);

        /// <summary>Registers <paramref name="body"/>, or changes its mode and interpolation when it is already registered.</summary>
        public void Register(IBodyTransformSync body, BodySyncMode mode, bool interpolate)
        {
            if (body == null)
                return;

            BodyID id = body.BodyID;
            if (id.Id == JoltBodyIDs.InvalidValue)
                return;

            _pending.Complete();

            if (_idToIndex.TryGetValue(id, out int existing))
            {
                ref Entry e = ref _entries.ElementAt(existing);
                if (e.Mode != mode)
                {
                    e.Mode = mode;
                    e.TransformDriven = 0;
                    e.TargetFlags = 0;
                }

                SetInterpolation(ref e, interpolate);
                return;
            }

            Transform t = body.transform;
            t.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
            JoltRVec3 bodyPosition = ToRVec3(position);

            Entry entry = new Entry
            {
                Mode = mode,
                KnownPosition = position,
                KnownRotation = rotation,
                ReadPosition = position,
                ReadRotation = rotation,
                PrevPosition = bodyPosition,
                PrevRotation = rotation,
                CurrPosition = bodyPosition,
                CurrRotation = rotation,
                TargetPosition = bodyPosition,
                TargetRotation = rotation,
            };

            _idToIndex.Add(id, _count);
            _bodyIDs.Add(id);
            _transforms.Add(t);
            _entries.Add(entry);
            _positions.Add(default);
            _rotations.Add(quaternion.identity);
            _count++;

            SetInterpolation(ref _entries.ElementAt(_count - 1), interpolate);
        }

        /// <summary>Stops syncing <paramref name="body"/>. Does nothing when it is not registered.</summary>
        public void Unregister(IBodyTransformSync body)
        {
            if (body == null)
                return;

            UnregisterByID(body.BodyID);
        }

        /// <summary>
        /// Stops syncing the body with id <paramref name="key"/>. Use it when the component is gone but its id is known.
        /// Does nothing when the id is not registered.
        /// </summary>
        public void UnregisterByID(BodyID key)
        {
            if (!_idToIndex.TryGetValue(key, out int index))
                return;

            _pending.Complete();

            if (_entries[index].Interpolate != 0)
                _interpolatedCount--;

            // The swap can put a child in front of its parent. The transform jobs still write a hierarchy parents first,
            // so the order of the entries does not matter.
            int last = _count - 1;
            if (index != last)
            {
                _bodyIDs[index]   = _bodyIDs[last];
                _entries[index]   = _entries[last];
                _positions[index] = _positions[last];
                _rotations[index] = _rotations[last];
                _idToIndex[_bodyIDs[index]] = index;
            }

            _transforms.RemoveAtSwapBack(index);
            _bodyIDs.RemoveAt(last);
            _entries.RemoveAt(last);
            _positions.RemoveAt(last);
            _rotations.RemoveAt(last);
            _idToIndex.Remove(key);

            _count--;
        }

        /// <summary>True when the body with this id is registered with this sync.</summary>
        public bool IsRegistered(BodyID id) => _idToIndex.ContainsKey(id);

        /// <summary>
        /// Turns the scale watch on or off for a registered body. While on, the read job before each step also
        /// compares the Transform's world scale with the scale seen when the watch started or last reported, and
        /// <see cref="ApplyTransformsToBodies"/> lists the body in <see cref="ScaleChangedBodies"/> when it differs.
        /// The check runs in the same parallel job that reads positions, so it costs little per Transform.
        /// </summary>
        public void SetWatchScale(BodyID id, bool watch)
        {
            if (!_idToIndex.TryGetValue(id, out int index))
                return;

            _pending.Complete();
            ref Entry e = ref _entries.ElementAt(index);
            e.WatchScale = (byte)(watch ? 1 : 0);
            e.ScaleChanged = 0;

            if (watch)
            {
                Transform t = _transforms[index];
                e.KnownScale = t ? ScaleOf(t.localToWorldMatrix) : new float3(1f);
            }
        }

        /// <summary>Bodies with the scale watch on whose Transform scale changed, found by the last <see cref="ApplyTransformsToBodies"/>.</summary>
        public List<BodyID> ScaleChangedBodies { get; } = new();

        #endregion

        #region Per-body state

        /// <summary>Turns render interpolation on or off for a registered body.</summary>
        public void SetInterpolation(BodyID id, bool interpolate)
        {
            if (!_idToIndex.TryGetValue(id, out int index))
                return;

            _pending.Complete();
            SetInterpolation(ref _entries.ElementAt(index), interpolate);
        }

        private void SetInterpolation(ref Entry e, bool interpolate)
        {
            byte value = (byte)(interpolate && _readsBodies && e.Mode != BodySyncMode.Static ? 1 : 0);
            if (e.Interpolate == value)
                return;

            _interpolatedCount += value != 0 ? 1 : -1;
            e.Interpolate = value;
            e.PrevPosition = e.CurrPosition;
            e.PrevRotation = e.CurrRotation;
        }

        /// <summary>Queues a MovePosition and MoveRotation target for a kinematic body, applied in the next step.</summary>
        public void SetKinematicTarget(BodyID id, in JoltRVec3 position, in quaternion rotation)
        {
            if (!_idToIndex.TryGetValue(id, out int index))
                return;

            _pending.Complete();
            ref Entry e = ref _entries.ElementAt(index);
            e.TargetPosition = position;
            e.TargetRotation = rotation;
            e.TargetFlags = TargetPositionFlag | TargetRotationFlag;
        }

        /// <summary>Queues only a kinematic target position. The target rotation is kept.</summary>
        public void SetKinematicTargetPosition(BodyID id, in JoltRVec3 position)
        {
            if (!_idToIndex.TryGetValue(id, out int index))
                return;

            _pending.Complete();
            ref Entry e = ref _entries.ElementAt(index);
            e.TargetPosition = position;
            e.TargetFlags |= TargetPositionFlag;
        }

        /// <summary>Queues only a kinematic target rotation. The target position is kept.</summary>
        public void SetKinematicTargetRotation(BodyID id, in quaternion rotation)
        {
            if (!_idToIndex.TryGetValue(id, out int index))
                return;

            _pending.Complete();
            ref Entry e = ref _entries.ElementAt(index);
            e.TargetRotation = rotation;
            e.TargetFlags |= TargetRotationFlag;
        }

        /// <summary>
        /// Restarts interpolation at a pose the body was teleported to from script. When
        /// <paramref name="transformMoved"/> is true the Transform was set to that pose too, so the next step does
        /// not treat it as a script move.
        /// </summary>
        public void NotifyTeleported(BodyID id, in JoltRVec3 position, in quaternion rotation, bool transformMoved)
        {
            if (!_idToIndex.TryGetValue(id, out int index))
                return;

            _pending.Complete();
            ref Entry e = ref _entries.ElementAt(index);
            e.PrevPosition = e.CurrPosition = e.TargetPosition = position;
            e.PrevRotation = e.CurrRotation = e.TargetRotation = rotation;
            e.TargetFlags = 0;
            e.KinematicMoving = 1; // A kinematic body keeps its old velocity. The next step stops it at the new pose.

            if (transformMoved)
            {
                e.KnownPosition = ToFloat3(position);
                e.KnownRotation = rotation;
            }
        }

        #endregion

        #region Transform → body (before the step)

        /// <summary>
        /// Teleports bodies whose Transform was moved since the sync last touched it, and drives kinematic bodies
        /// toward their Transform or MovePosition target. Call before the physics step.
        /// </summary>
        public void ApplyTransformsToBodies(float deltaTime)
        {
            _pending.Complete();
            ScaleChangedBodies.Clear();

            if (_count == 0)
                return;

            ReadTransformsJob read = new ReadTransformsJob { Entries = _entries.AsArray() };
            read.ScheduleReadOnly(_transforms, 64).Complete();

            BodyInterface bi = Jolt.PhysicsSystem.BodyInterface;

            for (int i = 0; i < _count; i++)
            {
                ref Entry e = ref _entries.ElementAt(i);
                BodyID id = _bodyIDs[i];

                switch (e.Mode)
                {
                    case BodySyncMode.Static:
                        if (e.Changed != 0)
                        {
                            // Bodies resting on or against a moved static body must wake up to notice.
                            bool hadBounds = PhysicsBody.TryGetBounds(id, out Unity.Mathematics.Geometry.MinMaxAABB before);
                            bi.SetPositionAndRotation(id, ToRVec3(e.ReadPosition), e.ReadRotation, Activation.DontActivate);
                            AcceptRead(ref e);

                            if (hadBounds)
                                PhysicsBody.WakeBodiesIn(before);

                            if (PhysicsBody.TryGetBounds(id, out Unity.Mathematics.Geometry.MinMaxAABB after))
                                PhysicsBody.WakeBodiesIn(after);
                        }

                        break;

                    case BodySyncMode.Dynamic:
                        if (e.Changed != 0)
                            Teleport(bi, id, ref e);

                        break;

                    case BodySyncMode.KinematicWriteBack:
                        if (e.Changed != 0)
                        {
                            Teleport(bi, id, ref e);
                            e.TargetPosition = e.CurrPosition;
                            e.TargetRotation = e.CurrRotation;
                            e.TargetFlags = 0;
                            e.KinematicMoving = 0;
                        }
                        else if (e.TargetFlags != 0)
                        {
                            CompleteTarget(bi, id, ref e);
                            bi.MoveKinematic(id, e.TargetPosition, e.TargetRotation, deltaTime);
                            e.KinematicMoving = 1;
                        }
                        else if (e.KinematicMoving != 0)
                        {
                            bi.MoveKinematic(id, e.TargetPosition, e.TargetRotation, deltaTime);
                            e.KinematicMoving = 0;
                        }

                        break;

                    case BodySyncMode.Kinematic:
                        ApplyKinematic(bi, id, ref e, deltaTime);
                        break;
                }

                if (e.ScaleChanged != 0)
                {
                    ScaleChangedBodies.Add(id);
                    e.ScaleChanged = 0;
                }

                e.Changed = 0;
            }
        }

        private static void ApplyKinematic(BodyInterface bi, BodyID id, ref Entry e, float deltaTime)
        {
            bool move = false;

            if (e.Changed != 0)
            {
                // Moved by a script or an Animator. Follow the Transform and stop writing it back.
                e.TargetPosition = ToRVec3(e.ReadPosition);
                e.TargetRotation = e.ReadRotation;
                e.TargetFlags = 0;
                e.TransformDriven = 1;
                AcceptRead(ref e);
                move = true;
            }
            else if (e.TargetFlags != 0)
            {
                // With MovePosition or MoveRotation the body leads and its pose is written back after the step.
                CompleteTarget(bi, id, ref e);
                e.TransformDriven = 0;
                move = true;
            }

            if (move)
            {
                bi.MoveKinematic(id, e.TargetPosition, e.TargetRotation, deltaTime);
                e.KinematicMoving = 1;
            }
            else if (e.KinematicMoving != 0)
            {
                // Arrived last step. A zero-length move clears the velocity so the body stops there.
                bi.MoveKinematic(id, e.TargetPosition, e.TargetRotation, deltaTime);
                e.KinematicMoving = 0;
            }
        }

        // MovePosition alone keeps the body's current rotation, MoveRotation alone its current position.
        private static void CompleteTarget(BodyInterface bi, BodyID id, ref Entry e)
        {
            if ((e.TargetFlags & TargetPositionFlag) == 0)
                e.TargetPosition = bi.GetPosition(id);

            if ((e.TargetFlags & TargetRotationFlag) == 0)
                e.TargetRotation = bi.GetRotation(id);

            e.TargetFlags = 0;
        }

        // Only the part the script changed is applied. A Transform that was only turned keeps the body's simulated
        // position, which can be up to a step ahead of the interpolated position the Transform shows.
        private static void Teleport(BodyInterface bi, BodyID id, ref Entry e)
        {
            bool moved = (e.Changed & ChangedPosition) != 0;
            bool rotated = (e.Changed & ChangedRotation) != 0;

            if (moved)
            {
                JoltRVec3 p = ToRVec3(e.ReadPosition);
                if (rotated)
                    bi.SetPositionAndRotation(id, p, e.ReadRotation, Activation.Activate);
                else
                    bi.SetPosition(id, p, Activation.Activate);

                e.PrevPosition = e.CurrPosition = p;
            }
            else if (rotated)
            {
                bi.SetRotation(id, e.ReadRotation, Activation.Activate);
            }

            if (rotated)
                e.PrevRotation = e.CurrRotation = e.ReadRotation;

            AcceptRead(ref e);
        }

        private static void AcceptRead(ref Entry e)
        {
            e.KnownPosition = e.ReadPosition;
            e.KnownRotation = e.ReadRotation;
        }

        #endregion

        #region Body → Transform (after the step)

        /// <summary>
        /// Reads the simulated pose of every registered body and writes it to the Transforms of bodies without
        /// interpolation. Completes before returning, so the Transforms are final when this returns.
        /// </summary>
        public unsafe void ScheduleSync()
        {
            _pending.Complete();

            if (_count == 0 || !_readsBodies)
                return;

            Jolt.PhysicsSystem.BodyInterface.GetPositionsAndRotations(
                _bodyIDs.GetUnsafePtr(),
                (JPH_RVec3*)_positions.GetUnsafePtr(),
                (JPH_Quat*)_rotations.GetUnsafePtr(),
                (uint)_count);

            StepWriteJob job = new StepWriteJob
            {
                Positions = _positions.AsArray(),
                Rotations = _rotations.AsArray(),
                Entries = _entries.AsArray(),
            };

            _pending = job.Schedule(_transforms);
            JobHandle.ScheduleBatchedJobs();
            _pending.Complete();
        }

        /// <summary>
        /// Writes the interpolated pose of every body with interpolation to its Transform. Call once per frame,
        /// after the frame's physics steps and before Update.
        /// </summary>
        public void ApplyInterpolation()
        {
            _pending.Complete();

            if (_interpolatedCount <= 0 || _count == 0)
                return;

            InterpolateJob job = new InterpolateJob
            {
                Entries = _entries.AsArray(),
                Alpha = InterpolationAlpha,
            };

            _pending = job.Schedule(_transforms);
            JobHandle.ScheduleBatchedJobs();
            _pending.Complete();
        }

        /// <summary>How far the current frame is into the next physics step. 0 shows the previous step's pose and 1 the latest.</summary>
        internal static float InterpolationAlpha
        {
            get
            {
                float fixedDelta = Time.fixedDeltaTime;
                return fixedDelta > 0f ? Mathf.Clamp01((float)((Time.timeAsDouble - Time.fixedTimeAsDouble) / fixedDelta)) : 1f;
            }
        }

        /// <summary>Number of registered bodies with interpolation.</summary>
        internal int InterpolatedCount => _interpolatedCount;

        /// <summary>
        /// True when the body is shown at its interpolated pose. <see cref="ApplyInterpolation"/> writes that pose to
        /// the Transform, or the owner does for <see cref="BodySyncMode.External"/>.
        /// </summary>
        internal bool IsInterpolated(BodyID id)
        {
            if (_interpolatedCount <= 0 || !_idToIndex.TryGetValue(id, out int index))
                return false;

            _pending.Complete();
            return _entries[index].ShowsInterpolatedPose;
        }

        /// <summary>
        /// Gets the pose <see cref="ApplyInterpolation"/> writes to the Transform of a body with interpolation for the
        /// blend factor <paramref name="alpha"/>, as given by <see cref="InterpolationAlpha"/>. A body registered as
        /// <see cref="BodySyncMode.External"/> gets the same blend, for its owner to use. Returns false for bodies
        /// without interpolation.
        /// </summary>
        internal bool TryGetInterpolatedPose(BodyID id, float alpha, out float3 position, out quaternion rotation)
        {
            position = default;
            rotation = quaternion.identity;

            if (_interpolatedCount <= 0 || !_idToIndex.TryGetValue(id, out int index))
                return false;

            _pending.Complete();

            Entry e = _entries[index];
            if (!e.ShowsInterpolatedPose)
                return false;

            Interpolate(e, alpha, out position, out rotation);
            return true;
        }

        private static void Interpolate(in Entry e, float alpha, out float3 position, out quaternion rotation)
        {
            position = math.lerp(ToFloat3(e.PrevPosition), ToFloat3(e.CurrPosition), alpha);
            rotation = math.slerp(e.PrevRotation, e.CurrRotation, alpha);
        }

        #endregion

        /// <summary>Waits for any running sync job, then frees the native lists and forgets every registered body.</summary>
        public void Dispose()
        {
            _pending.Complete();

            if (_transforms.isCreated) _transforms.Dispose();

            if (_bodyIDs.IsCreated)    _bodyIDs.Dispose();

            if (_entries.IsCreated)    _entries.Dispose();

            if (_positions.IsCreated)  _positions.Dispose();

            if (_rotations.IsCreated)  _rotations.Dispose();

            _idToIndex.Clear();
            _count = 0;
            _interpolatedCount = 0;
        }

        #region Helpers

        private static JoltRVec3 ToRVec3(float3 p) => new JoltRVec3(p.x, p.y, p.z, 0);

        private static float3 ToFloat3(in JoltRVec3 p) => new float3((float)p.x, (float)p.y, (float)p.z);

        // ChangedPosition and ChangedRotation bits for a Transform pose that left the pose the sync last wrote or saw.
        private static byte ChangeFromKnown(in Entry e, float3 position, quaternion rotation)
        {
            float tolerance = 1e-4f * math.max(1f, math.cmax(math.abs(e.KnownPosition)));
            bool moved = math.lengthsq(position - e.KnownPosition) > tolerance * tolerance;
            bool rotated = math.abs(math.dot(rotation.value, e.KnownRotation.value)) < 1f - 1e-6f;
            return (byte)((moved ? ChangedPosition : 0) | (rotated ? ChangedRotation : 0));
        }

        // World scale without the rotation, taken as the lengths of the matrix axes with X negated when the matrix
        // mirrors. It matches Transform.lossyScale for an unrotated hierarchy and is only used to detect a change.
        private static float3 ScaleOf(in float4x4 m)
        {
            float3 c0 = m.c0.xyz, c1 = m.c1.xyz, c2 = m.c2.xyz;
            float3 scale = new float3(math.length(c0), math.length(c1), math.length(c2));

            if (math.dot(math.cross(c0, c1), c2) < 0f)
                scale.x = -scale.x;

            return scale;
        }

        #endregion

        #region Jobs

        [BurstCompile]
        private struct ReadTransformsJob : IJobParallelForTransform
        {
            public NativeArray<Entry> Entries;

            public void Execute(int index, TransformAccess transform)
            {
                Entry e = Entries[index];
                e.Changed = 0;

                if (transform.isValid && e.Mode != BodySyncMode.WriteOnly && e.Mode != BodySyncMode.External)
                {
                    transform.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
                    e.ReadPosition = position;
                    e.ReadRotation = rotation;
                    e.Changed = ChangeFromKnown(e, position, rotation);

                    if (e.WatchScale != 0)
                    {
                        float3 scale = ScaleOf(transform.localToWorldMatrix);
                        float scaleTolerance = 1e-5f * math.max(1f, math.cmax(math.abs(e.KnownScale)));

                        if (math.any(math.abs(scale - e.KnownScale) > scaleTolerance))
                        {
                            e.KnownScale = scale;
                            e.ScaleChanged = 1;
                        }
                    }
                }

                Entries[index] = e;
            }
        }

        [BurstCompile]
        private struct StepWriteJob : IJobParallelForTransform
        {
            [ReadOnly] public NativeArray<JoltRVec3>  Positions;
            [ReadOnly] public NativeArray<quaternion> Rotations;
            public NativeArray<Entry> Entries;

            public void Execute(int index, TransformAccess transform)
            {
                Entry e = Entries[index];

                e.PrevPosition = e.CurrPosition;
                e.PrevRotation = e.CurrRotation;
                e.CurrPosition = Positions[index];
                e.CurrRotation = Rotations[index];

                if (e.Interpolate == 0 && e.WritesTransform && transform.isValid)
                {
                    float3 p = ToFloat3(e.CurrPosition);
                    transform.SetPositionAndRotation(p, e.CurrRotation);
                    e.KnownPosition = p;
                    e.KnownRotation = e.CurrRotation;
                }

                Entries[index] = e;
            }
        }

        [BurstCompile]
        private struct InterpolateJob : IJobParallelForTransform
        {
            public NativeArray<Entry> Entries;
            public float Alpha;

            public void Execute(int index, TransformAccess transform)
            {
                Entry e = Entries[index];
                if (e.Interpolate == 0 || !e.WritesTransform || !transform.isValid)
                    return;

                Interpolate(e, Alpha, out float3 p, out quaternion r);

                // A Transform that a script moved since the last write is left alone until the next step teleports the
                // body there, so the move is not undone on frames without a step. One that was only turned still gets
                // the blended position.
                if (e.Mode != BodySyncMode.WriteOnly)
                {
                    transform.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
                    byte changed = ChangeFromKnown(e, position, rotation);

                    if ((changed & ChangedPosition) != 0)
                        return;

                    if (changed != 0)
                    {
                        transform.position = p;
                        e.KnownPosition = p;
                        Entries[index] = e;
                        return;
                    }
                }

                transform.SetPositionAndRotation(p, r);
                e.KnownPosition = p;
                e.KnownRotation = r;
                Entries[index] = e;
            }
        }

        #endregion
    }

    /// <summary>
    /// Marker for components that own a Jolt body and want their Unity transform driven by the physics simulation.
    /// Register with <see cref="PhysicsTransformSync"/> once <see cref="BodyID"/> is valid. The sync's batched
    /// fast path queries every registered body in one native call.
    /// </summary>
    public interface IBodyTransformSync
    {
        /// <summary>The id of the body whose pose is synced. Registration ignores an invalid id.</summary>
        public BodyID BodyID { get; }

        /// <summary>The Transform that is read from and written to. MonoBehaviour already provides it.</summary>
        // ReSharper disable once InconsistentNaming
        public Transform transform { get; }
    }
}
