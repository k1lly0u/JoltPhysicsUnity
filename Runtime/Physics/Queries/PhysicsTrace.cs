using System;
using UnityEngine;
using ShapeKind = Jolt.Physics.QueryEngine.ShapeKind;

namespace Jolt.Physics
{
    /// <summary>
    /// Fluent world-query entry points against the Jolt physics world. Each method returns a
    /// <see cref="PhysicsTraceBuilder"/>. Chain filters, then call <c>Run()</c>, <c>RunAll()</c> or <c>Any()</c>.
    /// Results are <see cref="TraceResult"/>s, which carry Jolt specifics such as BodyID, fraction and material.
    /// For drop-in <c>Physics.Raycast</c>-style calls use <see cref="JoltPhysics"/>.
    /// <para>
    /// Sizes follow Unity. Boxes take half extents, and cast distance is the length of end minus start, measured for
    /// the shape's center. World queries only see <em>bodies</em>, including the implicit static body of a shape with
    /// no body. Use <see cref="PhysicsShape.CastRay"/> for per-shape ray tests. Main thread only.
    /// </para>
    /// </summary>
    public static class PhysicsTrace
    {
        // Rays treat convex shapes as solid, so a ray starting inside one hits it at fraction 0 and sets
        // TraceResult.StartedSolid. JoltPhysics.Raycast uses Unity's rule instead.
        private static readonly RayCastSettings RaySettings = QueryEngine.RaySettings(treatConvexAsSolid: true, hitBackfaces: false);
        private static readonly ShapeCastSettings ShapeSettings = QueryEngine.ShapeCastSettings(hitBackfaces: false);
        private static readonly CollideShapeSettings OverlapSettings = QueryEngine.OverlapSettings(BackFaceMode.IgnoreBackFaces);

        #region Entry Points

        /// <summary>Ray trace from <paramref name="start"/> to <paramref name="end"/>.</summary>
        public static PhysicsTraceBuilder Ray(Vector3 start, Vector3 end)
            => PhysicsTraceBuilder.Ray(start, end);

        /// <summary>Sphere cast that sweeps a sphere of <paramref name="radius"/> from <paramref name="start"/> to <paramref name="end"/>.</summary>
        public static PhysicsTraceBuilder Sphere(Vector3 start, Vector3 end, float radius)
            => PhysicsTraceBuilder.Sphere(start, end, radius);

        /// <summary>Box cast that sweeps an oriented box with <paramref name="halfExtents"/> from start to end, like Unity's BoxCast.</summary>
        public static PhysicsTraceBuilder Box(Vector3 start, Vector3 end, Vector3 halfExtents, Quaternion rotation)
            => PhysicsTraceBuilder.Box(start, end, halfExtents, rotation);

        /// <summary>
        /// Capsule cast. <paramref name="halfHeight"/> is half the cylinder portion, so the full capsule length is
        /// 2 × (halfHeight + radius). Local up axis is Y. Pass <paramref name="rotation"/> to orient it.
        /// </summary>
        public static PhysicsTraceBuilder Capsule(Vector3 start, Vector3 end, float halfHeight, float radius, Quaternion rotation)
            => PhysicsTraceBuilder.Capsule(start, end, halfHeight, radius, rotation);

        /// <summary>Cylinder cast. Local up axis is Y and the total height is 2 × halfHeight.</summary>
        public static PhysicsTraceBuilder Cylinder(Vector3 start, Vector3 end, float halfHeight, float radius, Quaternion rotation)
            => PhysicsTraceBuilder.Cylinder(start, end, halfHeight, radius, rotation);

        // Overlaps ask which shapes touch this volume right now, without a sweep. RunAll reports one
        // TraceResult per body and collider with the contact point, normal and penetration depth.

        /// <summary>Shapes overlapping a sphere of <paramref name="radius"/> at <paramref name="center"/>.</summary>
        public static PhysicsTraceBuilder OverlapSphere(Vector3 center, float radius)
            => PhysicsTraceBuilder.OverlapSphere(center, radius);

        /// <summary>Shapes overlapping an oriented box whose full extents are 2 × <paramref name="halfExtents"/>.</summary>
        public static PhysicsTraceBuilder OverlapBox(Vector3 center, Vector3 halfExtents, Quaternion rotation)
            => PhysicsTraceBuilder.OverlapBox(center, halfExtents, rotation);

        /// <summary>Shapes overlapping an oriented capsule. Local up axis is Y.</summary>
        public static PhysicsTraceBuilder OverlapCapsule(Vector3 center, float halfHeight, float radius, Quaternion rotation)
            => PhysicsTraceBuilder.OverlapCapsule(center, halfHeight, radius, rotation);

        /// <summary>Shapes overlapping an oriented cylinder. Local up axis is Y.</summary>
        public static PhysicsTraceBuilder OverlapCylinder(Vector3 center, float halfHeight, float radius, Quaternion rotation)
            => PhysicsTraceBuilder.OverlapCylinder(center, halfHeight, radius, rotation);

        #endregion

        #region Rays

        internal static TraceResult RunRayClosest(Vector3 origin, Vector3 direction, float maxDistance, in QueryEngine.Filter filter)
        {
            TraceResult result = MakeMissResult(origin, direction, maxDistance);
            if (!QueryEngine.Begin() || !QueryEngine.BuildSweep(direction, maxDistance, out Vector3 dir, out float length))
                return result;

            if (!QueryEngine.CastRayClosest(origin, dir, length, RaySettings, filter, out RayCastResult raw))
                return result;

            Vector3 point = origin + dir * (raw.Fraction * length);
            QueryEngine.ResolvedHit resolved = QueryEngine.Resolve(raw.BodyID, raw.SubShapeID, point, RayFlags);
            FillRayHit(ref result, dir, length, raw, resolved);
            return result;
        }

        internal static int RunRayAll(Vector3 origin, Vector3 direction, float maxDistance, in QueryEngine.Filter filter, Span<TraceResult> results)
        {
            if (results.Length == 0 || !QueryEngine.Begin() || !QueryEngine.BuildSweep(direction, maxDistance, out Vector3 dir, out float length))
                return 0;

            int count = Math.Min(QueryEngine.CastRayAll(origin, dir, length, RaySettings, filter), results.Length);
            QueryEngine.EnsureResolveCapacity(count);
            RayCastResult[] raw = QueryEngine.RayHits;
            for (int i = 0; i < count; i++)
            {
                QueryEngine.ResolveIds[i] = raw[i].BodyID;
                QueryEngine.ResolveSubShapes[i] = raw[i].SubShapeID;
                QueryEngine.ResolvePoints[i] = origin + dir * (raw[i].Fraction * length);
            }
            QueryEngine.ResolveMany(count, RayFlags);

            for (int i = 0; i < count; i++)
            {
                TraceResult slot = MakeMissResult(origin, direction, maxDistance);
                FillRayHit(ref slot, dir, length, raw[i], QueryEngine.Resolved[i]);
                results[i] = slot;
            }
            return count;
        }

        private const QueryEngine.ResolveFlags RayFlags = QueryEngine.ResolveFlags.Normal | QueryEngine.ResolveFlags.Material;

        private static void FillRayHit(ref TraceResult result, Vector3 dirUnit, float length, in RayCastResult raw, in QueryEngine.ResolvedHit resolved)
        {
            Vector3 point = result.StartPosition + dirUnit * (raw.Fraction * length);
            result.Hit = true;
            // Convex shapes are solid for traces, so a ray starting inside one hits at fraction 0.
            result.StartedSolid = raw.Fraction <= 0f;
            result.HitPosition = point;
            result.EndPosition = point;
            result.Fraction = raw.Fraction;
            result.Normal = resolved.HasNormal ? resolved.Normal : -dirUnit;
            ApplyResolved(ref result, raw.BodyID, raw.SubShapeID, resolved);
        }

        #endregion

        #region Shape Casts

        internal static TraceResult RunShapeClosest(ShapeKind kind, Vector3 center, Quaternion rotation, float radius, float halfHeight,
            Vector3 halfExtents, Vector3 direction, float maxDistance, in QueryEngine.Filter filter)
        {
            TraceResult result = MakeMissResult(center, direction, maxDistance);
            if (!QueryEngine.Begin() || !QueryEngine.BuildSweep(direction, maxDistance, out Vector3 dir, out float length))
                return result;

            if (!QueryEngine.CastShapeClosest(kind, center, rotation, radius, halfHeight, halfExtents, dir, length, ShapeSettings, filter,
                    ignoreInitialOverlaps: false, out ShapeCastResult raw))
                return result;

            QueryEngine.ResolvedHit resolved = QueryEngine.Resolve(raw.BodyID2, raw.SubShapeID2, QueryEngine.ToVector3(raw.ContactPointOn2),
                QueryEngine.ResolveFlags.Material);

            FillShapeHit(ref result, dir, length, raw, resolved);
            return result;
        }

        internal static int RunShapeAll(ShapeKind kind, Vector3 center, Quaternion rotation, float radius, float halfHeight,
            Vector3 halfExtents, Vector3 direction, float maxDistance, in QueryEngine.Filter filter, Span<TraceResult> results)
        {
            if (results.Length == 0 || !QueryEngine.Begin() || !QueryEngine.BuildSweep(direction, maxDistance, out Vector3 dir, out float length))
                return 0;

            int count = Math.Min(
                QueryEngine.CastShapeAll(kind, center, rotation, radius, halfHeight, halfExtents, dir, length, ShapeSettings, filter),
                results.Length);

            QueryEngine.EnsureResolveCapacity(count);
            ShapeCastResult[] raw = QueryEngine.ShapeHits;
            for (int i = 0; i < count; i++)
            {
                QueryEngine.ResolveIds[i] = raw[i].BodyID2;
                QueryEngine.ResolveSubShapes[i] = raw[i].SubShapeID2;
                QueryEngine.ResolvePoints[i] = QueryEngine.ToVector3(raw[i].ContactPointOn2);
            }
            QueryEngine.ResolveMany(count, QueryEngine.ResolveFlags.Material);

            for (int i = 0; i < count; i++)
            {
                TraceResult slot = MakeMissResult(center, direction, maxDistance);
                FillShapeHit(ref slot, dir, length, raw[i], QueryEngine.Resolved[i]);
                results[i] = slot;
            }
            return count;
        }

        private static void FillShapeHit(ref TraceResult result, Vector3 dirUnit, float length, in ShapeCastResult raw, in QueryEngine.ResolvedHit resolved)
        {
            // EndPosition is where the shape's center is at the hit. HitPosition is the contact point.
            result.Hit = true;
            result.StartedSolid = raw.Fraction <= 0f;
            result.HitPosition = QueryEngine.ToVector3(raw.ContactPointOn2);
            result.EndPosition = result.StartPosition + dirUnit * (raw.Fraction * length);
            result.Fraction = raw.Fraction;
            // Jolt recommends -PenetrationAxis because the face normal is unreliable on edge and vertex contacts.
            result.Normal = QueryEngine.NormalFromAxis(raw.PenetrationAxis, -dirUnit);
            result.PenetrationDepth = result.StartedSolid ? raw.PenetrationDepth : 0f;
            ApplyResolved(ref result, raw.BodyID2, raw.SubShapeID2, resolved);
        }

        #endregion

        #region Overlaps

        internal static TraceResult RunOverlapFirst(ShapeKind kind, Vector3 center, Quaternion rotation, float radius, float halfHeight,
            Vector3 halfExtents, in QueryEngine.Filter filter)
        {
            TraceResult result = MakeOverlapMissResult(center);
            if (!QueryEngine.Begin())
                return result;

            // Report the deepest contact.
            if (!QueryEngine.CollideShapeDeepest(kind, center, rotation, radius, halfHeight, halfExtents, OverlapSettings, filter,
                    out QueryEngine.OverlapHit deepest))
                return result;

            QueryEngine.ResolvedHit resolved = QueryEngine.Resolve(deepest.BodyID, deepest.SubShapeID,
                QueryEngine.ToVector3(deepest.Point), QueryEngine.ResolveFlags.Material);

            FillOverlapHit(ref result, deepest, resolved);
            return result;
        }

        internal static bool RunOverlapAny(ShapeKind kind, Vector3 center, Quaternion rotation, float radius, float halfHeight,
            Vector3 halfExtents, in QueryEngine.Filter filter)
            => QueryEngine.Begin()
               && QueryEngine.CollideShapeAny(kind, center, rotation, radius, halfHeight, halfExtents, OverlapSettings, filter);

        internal static int RunOverlapAll(ShapeKind kind, Vector3 center, Quaternion rotation, float radius, float halfHeight,
            Vector3 halfExtents, in QueryEngine.Filter filter, Span<TraceResult> results)
        {
            if (results.Length == 0 || !QueryEngine.Begin())
                return 0;

            int count = QueryEngine.CollideShapeAll(kind, center, rotation, radius, halfHeight, halfExtents, OverlapSettings, filter);
            QueryEngine.EnsureResolveCapacity(count);
            QueryEngine.OverlapHit[] hits = QueryEngine.OverlapHits;
            for (int i = 0; i < count; i++)
            {
                QueryEngine.ResolveIds[i] = hits[i].BodyID;
                QueryEngine.ResolveSubShapes[i] = hits[i].SubShapeID;
                QueryEngine.ResolvePoints[i] = QueryEngine.ToVector3(hits[i].Point);
            }
            QueryEngine.ResolveMany(count, QueryEngine.ResolveFlags.Material);
            count = Math.Min(QueryEngine.DedupeOverlapsPerShape(count), results.Length);

            for (int i = 0; i < count; i++)
            {
                TraceResult slot = MakeOverlapMissResult(center);
                FillOverlapHit(ref slot, hits[i], QueryEngine.Resolved[i]);
                results[i] = slot;
            }
            return count;
        }

        private static void FillOverlapHit(ref TraceResult result, in QueryEngine.OverlapHit hit, in QueryEngine.ResolvedHit resolved)
        {
            result.Hit = true;
            result.StartedSolid = true; // By definition, since the volume overlaps the shape.
            result.HitPosition = QueryEngine.ToVector3(hit.Point);
            result.Normal = QueryEngine.NormalFromAxis(hit.Axis, Vector3.zero);
            result.PenetrationDepth = hit.Depth;
            ApplyResolved(ref result, hit.BodyID, hit.SubShapeID, resolved);
        }

        private static TraceResult MakeOverlapMissResult(Vector3 center) => new()
        {
            Hit = false,
            StartPosition = center,
            EndPosition = center,
            HitPosition = center,
            Fraction = 0f,
            Direction = Vector3.zero,
            Triangle = -1,
        };

        #endregion

        #region Results

        private static TraceResult MakeMissResult(Vector3 origin, Vector3 direction, float maxDistance)
        {
            float castLen = float.IsInfinity(maxDistance) ? QueryEngine.InfiniteDistance : maxDistance;
            Vector3 dirUnit = direction.sqrMagnitude > 1e-12f ? direction.normalized : Vector3.forward;
            Vector3 end = origin + dirUnit * castLen;
            return new TraceResult
            {
                Hit = false,
                StartPosition = origin,
                EndPosition = end,
                HitPosition = end,
                Fraction = 1f,
                Direction = dirUnit,
                Triangle = -1,
            };
        }

        private static void ApplyResolved(ref TraceResult result, BodyID bodyId, SubShapeID subShapeId, in QueryEngine.ResolvedHit resolved)
        {
            result.BodyID = bodyId;
            result.SubShapeID = subShapeId;
            result.Body = resolved.Body;
            result.Shape = resolved.Shape;
            // Implicit static colliders have no PhysicsBody. Fall back to the collider's GameObject.
            result.GameObject = resolved.Body ? resolved.Body.gameObject : resolved.Shape ? resolved.Shape.gameObject : null;
            result.Material = QueryEngine.MaterialFromHandle(resolved.Material);
            result.Triangle = resolved.Triangle;
        }

        #endregion
    }
}
