using System;
using System.Collections.Generic;
using System.Threading;
using Unity.Mathematics;
using UnityEngine;

#if JOLT_DOUBLE_PRECISION
using JoltRVec3 = Unity.Mathematics.double4;
using JoltRMat44 = Unity.Mathematics.double4x4;
#else
using JoltRVec3 = Unity.Mathematics.float4;
using JoltRMat44 = Unity.Mathematics.float4x4;
#endif

namespace Jolt.Physics
{
    /// <summary>
    /// Shared machinery behind <see cref="PhysicsTrace"/> and <see cref="JoltPhysics"/>. It holds cached query
    /// shapes, reusable native filters, pooled hit buffers and hit resolution. Nothing here allocates
    /// once the buffers have grown to the largest hit count seen. Main thread only.
    /// </summary>
    internal static unsafe class QueryEngine
    {
        /// <summary>Cast length used for an infinite maxDistance.</summary>
        internal const float InfiniteDistance = 1_000_000f;

        // Smallest radius or half extent a query shape is built with, because Jolt rejects zero scale.
        private const float MinExtent = 1e-4f;

        private const uint InvalidBodyId = 0xFFFFFFFFu;

        static QueryEngine()
        {
            Jolt.OnShutdown += Shutdown;
            _mainThreadId = Thread.CurrentThread.ManagedThreadId;
        }

        #region Context

        private static PhysicsSystem _system;
        private static NarrowPhaseQuery _query;
        private static BodyLockInterface _lockInterface;
        private static int _mainThreadId;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void CaptureMainThread() => _mainThreadId = Thread.CurrentThread.ManagedThreadId;

        /// <summary>Returns false when Jolt is not running. Caches the query interfaces per physics system.</summary>
        internal static bool Begin()
        {
            if (!Jolt.IsInitialized)
                return false;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (Thread.CurrentThread.ManagedThreadId != _mainThreadId)
                throw new InvalidOperationException("Jolt world queries (JoltPhysics / PhysicsTrace) must run on the main thread.");
#endif

            PhysicsSystem system = Jolt.PhysicsSystem;
            if (!ReferenceEquals(system, _system))
            {
                // Hold the wrappers strongly. NativeHandleCache only keeps weak references, and a
                // re-created wrapper would allocate inside a NonAlloc query.
                _system = system;
                _query = system.GetNarrowPhaseQuery();
                _lockInterface = system.BodyLockInterface;
            }

            return true;
        }

        private static void Shutdown()
        {
            DisposeFilters();
            DisposeShapes();
            _system = null;
            _query = null;
            _lockInterface = null;
        }

        #endregion

        #region Settings

        internal static RayCastSettings RaySettings(bool treatConvexAsSolid, bool hitBackfaces) => new(
            hitBackfaces ? BackFaceMode.CollideWithBackFaces : BackFaceMode.IgnoreBackFaces,
            BackFaceMode.IgnoreBackFaces,
            treatConvexAsSolid);

        internal static ShapeCastSettings ShapeCastSettings(bool hitBackfaces) => new(
            hitBackfaces ? BackFaceMode.CollideWithBackFaces : BackFaceMode.IgnoreBackFaces,
            BackFaceMode.IgnoreBackFaces,
            ActiveEdgeMode.CollideOnlyWithActive, CollectFacesMode.NoFaces,
            useShrunkenShapeAndConvexRadius: false, returnDeepestPoint: false,
            extraConvexRadius: 0f, activeEdgeMovementDirection: float3.zero);

        // Jolt's documented defaults with zero max separation, so only real overlaps are reported.
        internal static CollideShapeSettings OverlapSettings(BackFaceMode backFaceMode) => new(
            ActiveEdgeMode.CollideOnlyWithActive, CollectFacesMode.NoFaces, backFaceMode,
            collisionTolerance: 1.0e-4f, penetrationTolerance: 1.0e-4f,
            activeEdgeMovementDirection: float3.zero, maxSeparationDistance: 0f,
            internalEdgeRemovalVertexToleranceSq: 1.0e-8f); // cDefaultInternalEdgeRemovalVertexToleranceSq

        #endregion

        #region Filters

        /// <summary>Which bodies a query may report.</summary>
        internal struct Filter
        {
            public JoltLayerMask LayerMask;
            public bool IncludeTriggers;
            public List<uint> IgnoredBodyIds;
            /// <summary>Native handles of shapes the query must skip, together with everything under them.</summary>
            public List<IntPtr> IgnoredShapes;
            /// <summary>User predicate per <see cref="PhysicsShape"/> met while descending a body's shape tree.</summary>
            public Func<PhysicsShape, bool> ShapePredicate;

            public Filter(JoltLayerMask layerMask, bool includeTriggers, List<uint> ignoredBodyIds = null,
                List<IntPtr> ignoredShapes = null, Func<PhysicsShape, bool> shapePredicate = null)
            {
                LayerMask = layerMask;
                IncludeTriggers = includeTriggers;
                IgnoredBodyIds = ignoredBodyIds;
                IgnoredShapes = ignoredShapes;
                ShapePredicate = shapePredicate;
            }

            public readonly bool NeedsLayerFilter => !LayerMask.IsEverything;
            public readonly bool NeedsBodyFilter => !IncludeTriggers || IgnoredBodyIds is { Count: > 0 };
            public readonly bool NeedsShapeFilter => ShapePredicate != null || IgnoredShapes is { Count: > 0 };
        }

        // Pure native filters without managed callbacks per candidate body, created once and re-targeted per query.
        private static ObjectLayerMaskFilter _layerFilter;
        private static QueryBodyFilter _bodyFilter;
        private static bool _bodyFilterHasIgnores;

        // The shape filter calls back into C# for every shape level Jolt visits, so it is only passed
        // when a query asks for it. Its state is the query in flight, which works because queries are main-thread only.
        private static ShapeFilterEvents _shapeEvents;
        private static ShapeFilter _shapeFilter;
        private static List<IntPtr> _activeIgnoredShapes;
        private static Func<PhysicsShape, bool> _activeShapePredicate;

        private static void BeginFilters(in Filter filter, out ObjectLayerFilter olf, out BodyFilter bf, out ShapeFilter sf)
        {
            olf = null;
            bf = null;
            sf = null;

            if (filter.NeedsShapeFilter)
            {
                if (_shapeEvents == null)
                {
                    _shapeEvents = new ShapeFilterEvents();
                    _shapeEvents.ShouldCollide += (shape2, _) => AcceptShape((IntPtr)shape2);
                    _shapeEvents.ShouldCollidePair += (_, _, shape2, _) => AcceptShape((IntPtr)shape2);
                    // The events object owns the native filter. The wrapper only borrows it.
                    _shapeFilter = new ShapeFilter(_shapeEvents.Handle, ownsHandle: false);
                }

                _activeIgnoredShapes = filter.IgnoredShapes;
                _activeShapePredicate = filter.ShapePredicate;
                sf = _shapeFilter;
            }

            if (filter.NeedsLayerFilter)
            {
                ulong mask = filter.LayerMask;
                _layerFilter ??= ObjectLayerMaskFilter.Create(mask);

                if (_layerFilter.Mask != mask)
                    _layerFilter.Mask = mask;

                olf = _layerFilter;
            }

            if (filter.NeedsBodyFilter)
            {
                _bodyFilter ??= QueryBodyFilter.Create();
                if (_bodyFilterHasIgnores)
                {
                    _bodyFilter.Clear();
                    _bodyFilterHasIgnores = false;
                }

                if (filter.IgnoredBodyIds is { Count: > 0 } ignored)
                {
                    for (int i = 0; i < ignored.Count; i++)
                        _bodyFilter.IgnoreBody(new BodyID(ignored[i]));
                    _bodyFilterHasIgnores = true;
                }

                // The sensor check runs in ShouldCollideLocked, inside Jolt's own body lock.
                _bodyFilter.SetExcludeSensors(!filter.IncludeTriggers);
                bf = _bodyFilter;
            }
        }

        private static void EndFilters()
        {
            _activeIgnoredShapes = null;
            _activeShapePredicate = null;
        }

        // Jolt calls the filter at every level of the shape tree, from compound through decorators to leaves, so
        // rejecting a compound child skips only that child. Shapes not built by a PhysicsShape component, such as
        // wrappers made for a body or the query's own shape, always pass.
        private static bool AcceptShape(IntPtr shape2)
        {
            if (_activeIgnoredShapes is { Count: > 0 } ignored)
            {
                for (int i = 0; i < ignored.Count; i++)
                    if (ignored[i] == shape2) return false;
            }

            Func<PhysicsShape, bool> predicate = _activeShapePredicate;
            if (predicate == null)
                return true;

            PhysicsShape component = PhysicsShape.FromShapeHandle(shape2);
            if (!component)
                return true;

            try
            {
                return predicate(component);
            }
            catch (Exception e)
            {
                // Never let an exception unwind through native code.
                Debug.LogException(e);
                return true;
            }
        }

        private static void DisposeFilters()
        {
            _layerFilter?.Dispose();
            _bodyFilter?.Dispose();
            _layerFilter = null;
            _bodyFilter = null;
            _bodyFilterHasIgnores = false;
            _shapeFilter = null;
            _shapeEvents?.Dispose();
            _shapeEvents = null;
            EndFilters();
        }

        #endregion

        #region Query Shapes

        internal enum ShapeKind : byte { Sphere, Box, Capsule, Cylinder }

        // Unit shapes scaled per query. A capsule only takes uniform scale, so capsules are cached per ratio of
        // halfHeight to radius in a small LRU cache. A character casting one capsule reuses one entry.
        private static SphereShape _unitSphere;
        private static BoxShape _unitBox;
        private static CylinderShape _unitCylinder;

        private const int CapsuleCacheSize = 8;
        private static readonly float[] CapsuleRatios = new float[CapsuleCacheSize];
        private static readonly CapsuleShape[] Capsules = new CapsuleShape[CapsuleCacheSize];
        private static readonly int[] CapsuleStamps = new int[CapsuleCacheSize];
        private static int _capsuleClock;

        /// <summary>
        /// Returns a cached shape and the scale that turns it into the requested size. The cache owns the
        /// shape, so do not dispose it. Local up axis is Y for capsules and cylinders.
        /// </summary>
        internal static Shape GetShape(ShapeKind kind, float radius, float halfHeight, Vector3 halfExtents, out float3 scale)
        {
            radius = Mathf.Max(Mathf.Abs(radius), MinExtent);
            switch (kind)
            {
                case ShapeKind.Sphere:
                    scale = new float3(radius);
                    return _unitSphere ??= SphereShape.Create(1f);

                case ShapeKind.Box:
                    scale = new float3(
                        Mathf.Max(Mathf.Abs(halfExtents.x), MinExtent),
                        Mathf.Max(Mathf.Abs(halfExtents.y), MinExtent),
                        Mathf.Max(Mathf.Abs(halfExtents.z), MinExtent));

                    // Jolt scales the convex radius with the smallest axis, so the unit box stays valid.
                    return _unitBox ??= BoxShape.Create(new float3(1f), 0.05f);

                case ShapeKind.Cylinder:
                    scale = new float3(radius, Mathf.Max(Mathf.Abs(halfHeight), MinExtent), radius);
                    return _unitCylinder ??= CylinderShape.Create(1f, 1f, 0.05f);

                case ShapeKind.Capsule:
                    scale = new float3(radius);

                    float ratio = Mathf.Abs(halfHeight) / radius;
                    if (ratio < 1e-4f)
                        return _unitSphere ??= SphereShape.Create(1f);

                    return GetCapsule(ratio);

                default:
                    scale = new float3(1f);
                    return null;
            }
        }

        private static CapsuleShape GetCapsule(float ratio)
        {
            // Reuse a matching entry. Otherwise fill an empty slot or evict the least recently used.
            int victim = -1;
            for (int i = 0; i < CapsuleCacheSize; i++)
            {
                if (Capsules[i] == null)
                {
                    if (victim < 0 || Capsules[victim] != null) victim = i;

                    continue;
                }

                if (CapsuleRatios[i] == ratio)
                {
                    CapsuleStamps[i] = ++_capsuleClock;
                    return Capsules[i];
                }

                if (victim < 0 || (Capsules[victim] != null && CapsuleStamps[i] < CapsuleStamps[victim]))
                    victim = i;
            }

            Capsules[victim]?.Dispose();
            Capsules[victim] = CapsuleShape.Create(ratio, 1f);
            CapsuleRatios[victim] = ratio;
            CapsuleStamps[victim] = ++_capsuleClock;
            return Capsules[victim];
        }

        private static void DisposeShapes()
        {
            _unitSphere?.Dispose();
            _unitBox?.Dispose();
            _unitCylinder?.Dispose();
            _unitSphere = null;
            _unitBox = null;
            _unitCylinder = null;
            for (int i = 0; i < CapsuleCacheSize; i++)
            {
                Capsules[i]?.Dispose();
                Capsules[i] = null;
                CapsuleStamps[i] = 0;
            }
        }

        #endregion

        #region Geometry

        /// <summary>
        /// Normalizes the direction and turns an infinite maxDistance into <see cref="InfiniteDistance"/>.
        /// Returns false for a zero or NaN direction or a non-positive distance, which gives no hits like Unity.
        /// </summary>
        internal static bool BuildSweep(Vector3 direction, float maxDistance, out Vector3 dirUnit, out float castLen)
        {
            dirUnit = default;
            castLen = 0f;

            float lengthSq = direction.sqrMagnitude;
            if (!(lengthSq >= 1e-12f) || float.IsInfinity(lengthSq)) return false;

            castLen = float.IsPositiveInfinity(maxDistance) ? InfiniteDistance : maxDistance;
            if (!(castLen > 0f)) return false;

            dirUnit = direction * (1f / Mathf.Sqrt(lengthSq));
            return true;
        }

        internal static JoltRVec3 ToRVec3(Vector3 v) => new(v.x, v.y, v.z, 0);

        /// <summary>Rotation-translation matrix with unit scale. The query scale is passed separately.</summary>
        internal static JoltRMat44 ToJoltMat(Vector3 position, Quaternion rotation)
        {
            float4x4 m = float4x4.TRS(position, SafeRotation(rotation), new float3(1, 1, 1));
#if JOLT_DOUBLE_PRECISION
            return new double4x4(
                new double4(m.c0.x, m.c0.y, m.c0.z, m.c0.w),
                new double4(m.c1.x, m.c1.y, m.c1.z, m.c1.w),
                new double4(m.c2.x, m.c2.y, m.c2.z, m.c2.w),
                new double4(m.c3.x, m.c3.y, m.c3.z, m.c3.w));
#else
            return m;
#endif
        }

        /// <summary>default(Quaternion) means identity, so callers can use it as an optional argument. Other rotations are normalized.</summary>
        internal static Quaternion SafeRotation(Quaternion q)
        {
            float lengthSq = q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w;
            if (!(lengthSq > 1e-12f)) return Quaternion.identity;

            if (Mathf.Abs(lengthSq - 1f) < 1e-5f) return q;

            float inv = 1f / Mathf.Sqrt(lengthSq);
            return new Quaternion(q.x * inv, q.y * inv, q.z * inv, q.w * inv);
        }

        /// <summary>Center, half height and orientation of a capsule given by its two sphere centers. Local Y points along the axis.</summary>
        internal static void CapsuleFromPoints(Vector3 point1, Vector3 point2, out Vector3 center, out float halfHeight, out Quaternion rotation)
        {
            center = (point1 + point2) * 0.5f;
            Vector3 axis = point2 - point1;
            float length = axis.magnitude;
            halfHeight = length * 0.5f;
            rotation = length > 1e-6f ? Quaternion.FromToRotation(Vector3.up, axis / length) : Quaternion.identity;
        }

        internal static Vector3 ToVector3(float3 v) => new(v.x, v.y, v.z);

        /// <summary>Surface normal of the hit body from a Jolt penetration axis, which points into the hit body.</summary>
        internal static Vector3 NormalFromAxis(float3 axis, Vector3 fallback)
        {
            float lengthSq = math.lengthsq(axis);
            return lengthSq > 1e-12f ? ToVector3(-axis * math.rsqrt(lengthSq)) : fallback;
        }

        #endregion

        #region Hit Buffers

        internal static RayCastResult[] RayHits = new RayCastResult[32];
        internal static ShapeCastResult[] ShapeHits = new ShapeCastResult[32];
        internal static OverlapHit[] OverlapHits = new OverlapHit[32];

        /// <summary>One overlap contact. Point and Axis are relative to the query base offset, which is world space here.</summary>
        internal struct OverlapHit
        {
            public BodyID BodyID;
            public SubShapeID SubShapeID;
            public float3 Point;
            public float3 Axis;
            public float Depth;
        }

        private static void EnsureCapacity<T>(ref T[] buffer, int count)
        {
            if (buffer.Length >= count) return;

            buffer = new T[Mathf.NextPowerOfTwo(count)];
        }

        #endregion

        #region Ray Queries

        internal static bool CastRayClosest(Vector3 origin, Vector3 dirUnit, float castLen, in RayCastSettings settings,
            in Filter filter, out RayCastResult hit)
        {
            hit = default;
            RRayCast ray = new(ToRVec3(origin), (float3)(dirUnit * castLen));
            BeginFilters(filter, out ObjectLayerFilter olf, out BodyFilter bf, out ShapeFilter sf);
            try
            {
                return _query.CastRayClosestFiltered(ray, settings, null, olf, bf, sf, ref hit);
            }
            finally
            {
                EndFilters();
            }
        }

        /// <summary>Collects every hit into <see cref="RayHits"/>, nearest first. Returns the hit count.</summary>
        internal static int CastRayAll(Vector3 origin, Vector3 dirUnit, float castLen, in RayCastSettings settings, in Filter filter)
        {
            RRayCast ray = new(ToRVec3(origin), (float3)(dirUnit * castLen));
            BeginFilters(filter, out ObjectLayerFilter olf, out BodyFilter bf, out ShapeFilter sf);
            int total;
            try
            {
                total = (int)_query.CastRayAllFiltered(ray, settings, null, olf, bf, sf, RayHits);
                if (total > RayHits.Length)
                {
                    EnsureCapacity(ref RayHits, total);
                    total = (int)_query.CastRayAllFiltered(ray, settings, null, olf, bf, sf, RayHits);
                    total = Math.Min(total, RayHits.Length);
                }
            }
            finally
            {
                EndFilters();
            }
            Sort<RayCastResult, RayFraction>(RayHits, total);
            return total;
        }

        #endregion

        #region Shape Casts

        internal static bool CastShapeClosest(ShapeKind kind, Vector3 center, Quaternion rotation, float radius, float halfHeight,
            Vector3 halfExtents, Vector3 dirUnit, float castLen, in ShapeCastSettings settings, in Filter filter,
            bool ignoreInitialOverlaps, out ShapeCastResult hit)
        {
            hit = default;
            if (ignoreInitialOverlaps)
            {
                // Jolt has no option to skip start overlaps. Take the nearest hit that is not at fraction 0.
                int count = CastShapeAll(kind, center, rotation, radius, halfHeight, halfExtents, dirUnit, castLen, settings, filter);
                for (int i = 0; i < count; i++)
                {
                    if (ShapeHits[i].Fraction > 0f)
                    {
                        hit = ShapeHits[i];
                        return true;
                    }
                }
                return false;
            }

            Shape shape = GetShape(kind, radius, halfHeight, halfExtents, out float3 scale);
            RShapeCast cast = new((JPH_Shape*)shape.Handle, scale, ToJoltMat(center, rotation), (float3)(dirUnit * castLen));
            JoltRVec3 baseOffset = default;
            BeginFilters(filter, out ObjectLayerFilter olf, out BodyFilter bf, out ShapeFilter sf);
            try
            {
                return _query.CastShapeClosestFiltered(cast, settings, baseOffset, null, olf, bf, sf, ref hit);
            }
            finally
            {
                EndFilters();
            }
        }

        /// <summary>Collects every hit into <see cref="ShapeHits"/>, nearest first. Returns the hit count.</summary>
        internal static int CastShapeAll(ShapeKind kind, Vector3 center, Quaternion rotation, float radius, float halfHeight,
            Vector3 halfExtents, Vector3 dirUnit, float castLen, in ShapeCastSettings settings, in Filter filter)
        {
            Shape shape = GetShape(kind, radius, halfHeight, halfExtents, out float3 scale);
            RShapeCast cast = new((JPH_Shape*)shape.Handle, scale, ToJoltMat(center, rotation), (float3)(dirUnit * castLen));
            JoltRVec3 baseOffset = default;
            BeginFilters(filter, out ObjectLayerFilter olf, out BodyFilter bf, out ShapeFilter sf);
            int total;
            try
            {
                total = (int)_query.CastShapeAllFiltered(cast, settings, baseOffset, null, olf, bf, sf, ShapeHits);
                if (total > ShapeHits.Length)
                {
                    EnsureCapacity(ref ShapeHits, total);
                    total = (int)_query.CastShapeAllFiltered(cast, settings, baseOffset, null, olf, bf, sf, ShapeHits);
                    total = Math.Min(total, ShapeHits.Length);
                }
            }
            finally
            {
                EndFilters();
            }
            Sort<ShapeCastResult, ShapeFraction>(ShapeHits, total);
            return total;
        }

        #endregion

        #region Overlaps

        private static CollideShapeHit[] _rawOverlaps = new CollideShapeHit[32];

        /// <summary>Collects every overlap contact into <see cref="OverlapHits"/>, filtered natively. Returns the contact count.</summary>
        internal static int CollideShapeAll(ShapeKind kind, Vector3 center, Quaternion rotation, float radius, float halfHeight,
            Vector3 halfExtents, in CollideShapeSettings settings, in Filter filter)
        {
            Shape shape = GetShape(kind, radius, halfHeight, halfExtents, out float3 scale);
            JoltRMat44 com = ToJoltMat(center, rotation);
            JoltRVec3 baseOffset = default;

            BeginFilters(filter, out ObjectLayerFilter olf, out BodyFilter bf, out ShapeFilter sf);
            int total;
            try
            {
                total = (int)_query.CollideShapeAll(shape, scale, com, settings, baseOffset, null, olf, bf, sf, _rawOverlaps);
                if (total > _rawOverlaps.Length)
                {
                    EnsureCapacity(ref _rawOverlaps, total);
                    total = Math.Min((int)_query.CollideShapeAll(shape, scale, com, settings, baseOffset, null, olf, bf, sf, _rawOverlaps),
                        _rawOverlaps.Length);
                }
            }
            finally
            {
                EndFilters();
            }

            EnsureCapacity(ref OverlapHits, total);
            for (int i = 0; i < total; i++)
                OverlapHits[i] = ToOverlapHit(_rawOverlaps[i]);
            return total;
        }

        /// <summary>True if anything overlaps. Stops at the first contact.</summary>
        internal static bool CollideShapeAny(ShapeKind kind, Vector3 center, Quaternion rotation, float radius, float halfHeight,
            Vector3 halfExtents, in CollideShapeSettings settings, in Filter filter)
        {
            Shape shape = GetShape(kind, radius, halfHeight, halfExtents, out float3 scale);
            CollideShapeHit hit = default;
            BeginFilters(filter, out ObjectLayerFilter olf, out BodyFilter bf, out ShapeFilter sf);
            try
            {
                return _query.CollideShapeAny(shape, scale, ToJoltMat(center, rotation), settings, default(JoltRVec3), null, olf, bf, sf, ref hit);
            }
            finally
            {
                EndFilters();
            }
        }

        /// <summary>The deepest overlap contact, if any.</summary>
        internal static bool CollideShapeDeepest(ShapeKind kind, Vector3 center, Quaternion rotation, float radius, float halfHeight,
            Vector3 halfExtents, in CollideShapeSettings settings, in Filter filter, out OverlapHit deepest)
        {
            Shape shape = GetShape(kind, radius, halfHeight, halfExtents, out float3 scale);
            CollideShapeHit hit = default;
            BeginFilters(filter, out ObjectLayerFilter olf, out BodyFilter bf, out ShapeFilter sf);
            try
            {
                bool any = _query.CollideShapeDeepest(shape, scale, ToJoltMat(center, rotation), settings, default(JoltRVec3), null, olf, bf, sf, ref hit);
                deepest = any ? ToOverlapHit(hit) : default;
                return any;
            }
            finally
            {
                EndFilters();
            }
        }

        private static OverlapHit ToOverlapHit(in CollideShapeHit hit) => new()
        {
            BodyID = hit.BodyID2,
            SubShapeID = hit.SubShapeID2,
            Point = hit.ContactPointOn2,
            Axis = hit.PenetrationAxis,
            Depth = hit.PenetrationDepth,
        };

        // Keeps the deepest contact per body at the front of OverlapHits. Returns the body count.
        private static readonly Dictionary<uint, int> BodySlots = new();

        internal static int DedupeOverlapsPerBody(int count)
        {
            BodySlots.Clear();
            int unique = 0;
            for (int i = 0; i < count; i++)
            {
                OverlapHit hit = OverlapHits[i];
                if (BodySlots.TryGetValue(hit.BodyID.Id, out int slot))
                {
                    if (hit.Depth > OverlapHits[slot].Depth)
                        OverlapHits[slot] = hit;

                    continue;
                }

                BodySlots.Add(hit.BodyID.Id, unique);
                OverlapHits[unique++] = hit;
            }
            return unique;
        }

        // Keeps the deepest contact per body and leaf shape. Expects the first count entries of Resolved to match
        // those of OverlapHits and compacts both. Returns the shape count.
        private static readonly Dictionary<(uint, IntPtr), int> ShapeSlots = new();

        internal static int DedupeOverlapsPerShape(int count)
        {
            ShapeSlots.Clear();
            int unique = 0;
            for (int i = 0; i < count; i++)
            {
                OverlapHit hit = OverlapHits[i];
                ResolvedHit resolved = Resolved[i];
                (uint, IntPtr) key = (hit.BodyID.Id, resolved.Leaf);

                if (ShapeSlots.TryGetValue(key, out int slot))
                {
                    if (hit.Depth > OverlapHits[slot].Depth)
                    {
                        OverlapHits[slot] = hit;
                        Resolved[slot] = resolved;
                    }

                    continue;
                }

                ShapeSlots.Add(key, unique);
                OverlapHits[unique] = hit;
                Resolved[unique] = resolved;
                unique++;
            }
            return unique;
        }

        #endregion

        #region Hit Resolution

        [Flags]
        internal enum ResolveFlags : byte
        {
            None = 0,
            /// <summary>Compute the world-space surface normal at the hit point, used for rays.</summary>
            Normal = 1,
            /// <summary>Look up the native material. Only TraceResult uses it.</summary>
            Material = 2,
        }

        /// <summary>The Unity-side objects behind a hit.</summary>
        internal struct ResolvedHit
        {
            public PhysicsBody Body;
            public PhysicsShape Shape;
            public IntPtr Leaf;
            public IntPtr Material;
            public Vector3 Normal;
            public int Triangle;
            public bool HasNormal;
            public bool Succeeded;
        }

        // Inputs and outputs of ResolveMany. The caller fills the first count entries.
        internal static BodyID[] ResolveIds = new BodyID[32];
        internal static SubShapeID[] ResolveSubShapes = new SubShapeID[32];
        internal static Vector3[] ResolvePoints = new Vector3[32];
        internal static ResolvedHit[] Resolved = new ResolvedHit[32];

        internal static void EnsureResolveCapacity(int count)
        {
            if (ResolveIds.Length >= count) return;

            EnsureCapacity(ref ResolveIds, count);
            EnsureCapacity(ref ResolveSubShapes, count);
            EnsureCapacity(ref ResolvePoints, count);
            EnsureCapacity(ref Resolved, count);
        }

        /// <summary>Resolves a single hit in slot 0 of the resolve buffers.</summary>
        internal static ResolvedHit Resolve(BodyID id, SubShapeID subShape, Vector3 point, ResolveFlags flags)
        {
            ResolveIds[0] = id;
            ResolveSubShapes[0] = subShape;
            ResolvePoints[0] = point;
            ResolveMany(1, flags);
            return Resolved[0];
        }

        // Native side of ResolveMany. One P/Invoke resolves every hit, each under a stack-allocated read lock.
        private static JPH_RVec3[] _nativePoints = new JPH_RVec3[32];
        private static QueryHitInfo[] _hitInfos = new QueryHitInfo[32];

        /// <summary>
        /// Resolves body, collider and triangle, and optionally normal and material, for the first count hits with
        /// a single native call to JPH_BodyLockInterface_GetQueryHitInfos. No managed wrappers are created.
        /// </summary>
        internal static void ResolveMany(int count, ResolveFlags flags)
        {
            if (count <= 0) return;

            EnsureCapacity(ref _hitInfos, count);

            bool wantNormal = (flags & ResolveFlags.Normal) != 0;
            if (wantNormal)
            {
                EnsureCapacity(ref _nativePoints, count);
                for (int i = 0; i < count; i++)
                    _nativePoints[i] = ToRVec3(ResolvePoints[i]);
            }

            fixed (BodyID* ids = ResolveIds)
            fixed (SubShapeID* subShapes = ResolveSubShapes)
            fixed (JPH_RVec3* points = _nativePoints)
            fixed (QueryHitInfo* infos = _hitInfos)
                _lockInterface.GetQueryHitInfos(ids, subShapes, wantNormal ? points : null, (uint)count, infos);

            uint currentId = InvalidBodyId;
            PhysicsBody body = null;
            for (int i = 0; i < count; i++)
            {
                BodyID id = ResolveIds[i];
                if (id.Id != currentId || i == 0)
                {
                    body = LookupBody(id);
                    currentId = id.Id;
                }

                ref QueryHitInfo info = ref _hitInfos[i];
                ref ResolvedHit r = ref Resolved[i];
                r = default;
                r.Triangle = -1;
                r.Body = body;
                r.Succeeded = info.Succeeded;
                r.Leaf = (IntPtr)info.LeafShape;
                r.Shape = ResolveCollider(r.Leaf, id, body);

                // MeshPhysicsShape stores the source triangle index as per-triangle user data.
                if (info.TriangleUserData != 0xFFFFFFFFu && r.Shape is MeshPhysicsShape { PerTriangleUserData: true })
                    r.Triangle = (int)info.TriangleUserData;

                if ((flags & ResolveFlags.Material) != 0)
                    r.Material = (IntPtr)info.Material;

                if (wantNormal && info.Succeeded && math.lengthsq(info.WorldNormal) > 1e-12f)
                {
                    r.Normal = ToVector3(info.WorldNormal);
                    r.HasNormal = true;
                }
            }
        }

        private static PhysicsBody LookupBody(BodyID id)
            => id.Id == InvalidBodyId ? null : PhysicsBody.FromBodyID(id);

        // Try the leaf component first, which is the child of a compound. Then the shape behind an implicit static
        // body, then any shape on the body's own GameObject.
        private static PhysicsShape ResolveCollider(IntPtr leaf, BodyID id, PhysicsBody body)
        {
            if (leaf != IntPtr.Zero)
            {
                PhysicsShape shape = PhysicsShape.FromShapeHandle(leaf);
                if (shape) return shape;
            }

            if (!body)
                return PhysicsShape.FromStaticBodyID(id);

            return body.TryGetComponent(out PhysicsShape own) ? own : null;
        }

        internal static PhysicsMaterial MaterialFromHandle(IntPtr handle)
            => handle == IntPtr.Zero ? null : NativeHandleCache.FromHandle<PhysicsMaterial>(handle, h => new PhysicsMaterial(h, ownsHandle: false));

        #endregion

        #region Sorting

        private interface IFraction<T> { float Get(in T value); }
        private struct RayFraction : IFraction<RayCastResult> { public float Get(in RayCastResult value) => value.Fraction; }
        private struct ShapeFraction : IFraction<ShapeCastResult> { public float Get(in ShapeCastResult value) => value.Fraction; }

        // Allocation-free sort by fraction. Quicksort with insertion sort for short ranges.
        private static void Sort<T, TKey>(T[] items, int count) where TKey : struct, IFraction<T>
        {
            if (count > 1)
                QuickSort<T, TKey>(items, 0, count - 1);
        }

        private static void QuickSort<T, TKey>(T[] a, int lo, int hi) where TKey : struct, IFraction<T>
        {
            TKey key = default;
            while (hi - lo > 16)
            {
                int mid = lo + ((hi - lo) >> 1);
                float pivot = key.Get(a[mid]);
                int i = lo, j = hi;
                while (i <= j)
                {
                    while (key.Get(a[i]) < pivot) i++;
                    while (key.Get(a[j]) > pivot) j--;

                    if (i <= j)
                    {
                        (a[i], a[j]) = (a[j], a[i]);
                        i++;
                        j--;
                    }
                }

                // Recurse into the smaller side to bound stack depth.
                if (j - lo < hi - i)
                {
                    QuickSort<T, TKey>(a, lo, j);
                    lo = i;
                }
                else
                {
                    QuickSort<T, TKey>(a, i, hi);
                    hi = j;
                }
            }

            for (int i = lo + 1; i <= hi; i++)
            {
                T item = a[i];
                float f = key.Get(item);
                int j = i - 1;
                while (j >= lo && key.Get(a[j]) > f)
                {
                    a[j + 1] = a[j];
                    j--;
                }
                a[j + 1] = item;
            }
        }

        #endregion
    }
}
