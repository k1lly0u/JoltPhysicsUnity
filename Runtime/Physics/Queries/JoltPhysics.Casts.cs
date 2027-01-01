using System;
using UnityEngine;
using ShapeKind = Jolt.Physics.QueryEngine.ShapeKind;

namespace Jolt.Physics
{
    public static partial class JoltPhysics
    {
        #region SphereCast

        /// <summary>Sweeps a sphere and returns the closest hit. Colliders the sphere overlaps at the start are skipped.</summary>
        public static bool SphereCast(Vector3 origin, float radius, Vector3 direction, out JoltRaycastHit hitInfo, float maxDistance = float.PositiveInfinity,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => CastClosest(ShapeKind.Sphere, origin, Quaternion.identity, radius, 0f, default, direction, maxDistance, layerMask, queryTriggerInteraction, true, out hitInfo);

        /// <summary>Sweeps a sphere along a ray and reports whether it hit anything.</summary>
        public static bool SphereCast(Ray ray, float radius, float maxDistance = float.PositiveInfinity,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => CastClosest(ShapeKind.Sphere, ray.origin, Quaternion.identity, radius, 0f, default, ray.direction, maxDistance, layerMask, queryTriggerInteraction, false, out _);

        /// <summary>Sweeps a sphere along a ray and returns the closest hit.</summary>
        public static bool SphereCast(Ray ray, float radius, out JoltRaycastHit hitInfo, float maxDistance = float.PositiveInfinity,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => CastClosest(ShapeKind.Sphere, ray.origin, Quaternion.identity, radius, 0f, default, ray.direction, maxDistance, layerMask, queryTriggerInteraction, true, out hitInfo);

        /// <summary>Sweeps a sphere and returns every hit, nearest first. Start overlaps are reported at distance 0.</summary>
        public static JoltRaycastHit[] SphereCastAll(Vector3 origin, float radius, Vector3 direction, float maxDistance = float.PositiveInfinity,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => CastAll(ShapeKind.Sphere, origin, Quaternion.identity, radius, 0f, default, direction, maxDistance, layerMask, queryTriggerInteraction);

        /// <summary>Sweeps a sphere along a ray and returns every hit, nearest first.</summary>
        public static JoltRaycastHit[] SphereCastAll(Ray ray, float radius, float maxDistance = float.PositiveInfinity,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => CastAll(ShapeKind.Sphere, ray.origin, Quaternion.identity, radius, 0f, default, ray.direction, maxDistance, layerMask, queryTriggerInteraction);

        /// <summary>Sweeps a sphere and writes the nearest hits into <paramref name="results"/>. Returns the number written.</summary>
        public static int SphereCastNonAlloc(Vector3 origin, float radius, Vector3 direction, JoltRaycastHit[] results, float maxDistance = float.PositiveInfinity,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => CastNonAlloc(ShapeKind.Sphere, origin, Quaternion.identity, radius, 0f, default, direction, results, maxDistance, layerMask, queryTriggerInteraction);

        /// <summary>Sweeps a sphere along a ray and writes the nearest hits into <paramref name="results"/>.</summary>
        public static int SphereCastNonAlloc(Ray ray, float radius, JoltRaycastHit[] results, float maxDistance = float.PositiveInfinity,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => CastNonAlloc(ShapeKind.Sphere, ray.origin, Quaternion.identity, radius, 0f, default, ray.direction, results, maxDistance, layerMask, queryTriggerInteraction);

        #endregion

        #region BoxCast

        /// <summary>Sweeps a box given by half extents, like Unity, and reports whether it hit anything. A default orientation means identity.</summary>
        public static bool BoxCast(Vector3 center, Vector3 halfExtents, Vector3 direction, Quaternion orientation = default,
            float maxDistance = float.PositiveInfinity, JoltLayerMask layerMask = default,
            JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => CastClosest(ShapeKind.Box, center, orientation, 0f, 0f, halfExtents, direction, maxDistance, layerMask, queryTriggerInteraction, false, out _);

        /// <summary>Sweeps a box given by half extents and returns the closest hit. Colliders the box overlaps at the start are skipped.</summary>
        public static bool BoxCast(Vector3 center, Vector3 halfExtents, Vector3 direction, out JoltRaycastHit hitInfo, Quaternion orientation = default,
            float maxDistance = float.PositiveInfinity, JoltLayerMask layerMask = default,
            JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => CastClosest(ShapeKind.Box, center, orientation, 0f, 0f, halfExtents, direction, maxDistance, layerMask, queryTriggerInteraction, true, out hitInfo);

        /// <summary>Sweeps a box given by half extents and returns every hit, nearest first.</summary>
        public static JoltRaycastHit[] BoxCastAll(Vector3 center, Vector3 halfExtents, Vector3 direction, Quaternion orientation = default,
            float maxDistance = float.PositiveInfinity, JoltLayerMask layerMask = default,
            JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => CastAll(ShapeKind.Box, center, orientation, 0f, 0f, halfExtents, direction, maxDistance, layerMask, queryTriggerInteraction);

        /// <summary>Sweeps a box given by half extents and writes the nearest hits into <paramref name="results"/>. Returns the number written.</summary>
        public static int BoxCastNonAlloc(Vector3 center, Vector3 halfExtents, Vector3 direction, JoltRaycastHit[] results, Quaternion orientation = default,
            float maxDistance = float.PositiveInfinity, JoltLayerMask layerMask = default,
            JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => CastNonAlloc(ShapeKind.Box, center, orientation, 0f, 0f, halfExtents, direction, results, maxDistance, layerMask, queryTriggerInteraction);

        #endregion

        #region CapsuleCast

        /// <summary>Sweeps a capsule given by its two sphere centers and reports whether it hit anything.</summary>
        public static bool CapsuleCast(Vector3 point1, Vector3 point2, float radius, Vector3 direction, float maxDistance = float.PositiveInfinity,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
        {
            QueryEngine.CapsuleFromPoints(point1, point2, out Vector3 center, out float halfHeight, out Quaternion rotation);
            return CastClosest(ShapeKind.Capsule, center, rotation, radius, halfHeight, default, direction, maxDistance, layerMask, queryTriggerInteraction, false, out _);
        }

        /// <summary>Sweeps a capsule and returns the closest hit. Colliders the capsule overlaps at the start are skipped.</summary>
        public static bool CapsuleCast(Vector3 point1, Vector3 point2, float radius, Vector3 direction, out JoltRaycastHit hitInfo,
            float maxDistance = float.PositiveInfinity, JoltLayerMask layerMask = default,
            JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
        {
            QueryEngine.CapsuleFromPoints(point1, point2, out Vector3 center, out float halfHeight, out Quaternion rotation);
            return CastClosest(ShapeKind.Capsule, center, rotation, radius, halfHeight, default, direction, maxDistance, layerMask, queryTriggerInteraction, true, out hitInfo);
        }

        /// <summary>Sweeps a capsule and returns every hit, nearest first.</summary>
        public static JoltRaycastHit[] CapsuleCastAll(Vector3 point1, Vector3 point2, float radius, Vector3 direction, float maxDistance = float.PositiveInfinity,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
        {
            QueryEngine.CapsuleFromPoints(point1, point2, out Vector3 center, out float halfHeight, out Quaternion rotation);
            return CastAll(ShapeKind.Capsule, center, rotation, radius, halfHeight, default, direction, maxDistance, layerMask, queryTriggerInteraction);
        }

        /// <summary>Sweeps a capsule and writes the nearest hits into <paramref name="results"/>. Returns the number written.</summary>
        public static int CapsuleCastNonAlloc(Vector3 point1, Vector3 point2, float radius, Vector3 direction, JoltRaycastHit[] results,
            float maxDistance = float.PositiveInfinity, JoltLayerMask layerMask = default,
            JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
        {
            QueryEngine.CapsuleFromPoints(point1, point2, out Vector3 center, out float halfHeight, out Quaternion rotation);
            return CastNonAlloc(ShapeKind.Capsule, center, rotation, radius, halfHeight, default, direction, results, maxDistance, layerMask, queryTriggerInteraction);
        }

        #endregion

        #region Cast Core

        private static ShapeCastSettings CastSettings => QueryEngine.ShapeCastSettings(queriesHitBackfaces);

        private static bool CastClosest(ShapeKind kind, Vector3 center, Quaternion rotation, float radius, float halfHeight, Vector3 halfExtents,
            Vector3 direction, float maxDistance, JoltLayerMask layerMask, JoltQueryTriggerInteraction queryTriggerInteraction, bool wantHit, out JoltRaycastHit hit)
        {
            hit = default;
            if (!QueryEngine.Begin() || !QueryEngine.BuildSweep(direction, maxDistance, out Vector3 dir, out float length))
                return false;

            QueryEngine.Filter filter = MakeFilter(layerMask, queryTriggerInteraction);
            if (!QueryEngine.CastShapeClosest(kind, center, rotation, radius, halfHeight, halfExtents, dir, length, CastSettings, filter,
                    ignoreInitialOverlaps: true, out ShapeCastResult raw))
                return false;

            if (wantHit)
            {
                Vector3 contact = QueryEngine.ToVector3(raw.ContactPointOn2);
                QueryEngine.ResolvedHit resolved = QueryEngine.Resolve(raw.BodyID2, raw.SubShapeID2, contact, QueryEngine.ResolveFlags.None);
                SetCastHit(ref hit, raw, resolved, dir, length);
            }

            return true;
        }

        private static JoltRaycastHit[] CastAll(ShapeKind kind, Vector3 center, Quaternion rotation, float radius, float halfHeight, Vector3 halfExtents,
            Vector3 direction, float maxDistance, JoltLayerMask layerMask, JoltQueryTriggerInteraction queryTriggerInteraction)
        {
            int count = CastAllRaw(kind, center, rotation, radius, halfHeight, halfExtents, direction, maxDistance, layerMask, queryTriggerInteraction,
                out Vector3 dir, out float length);

            if (count == 0) return Array.Empty<JoltRaycastHit>();

            JoltRaycastHit[] results = new JoltRaycastHit[count];
            FillCastHits(results, count, dir, length);
            return results;
        }

        private static int CastNonAlloc(ShapeKind kind, Vector3 center, Quaternion rotation, float radius, float halfHeight, Vector3 halfExtents,
            Vector3 direction, JoltRaycastHit[] results, float maxDistance, JoltLayerMask layerMask, JoltQueryTriggerInteraction queryTriggerInteraction)
        {
            if (results == null || results.Length == 0) return 0;

            int count = CastAllRaw(kind, center, rotation, radius, halfHeight, halfExtents, direction, maxDistance, layerMask, queryTriggerInteraction,
                out Vector3 dir, out float length);

            count = Math.Min(count, results.Length);
            FillCastHits(results, count, dir, length);
            return count;
        }

        private static int CastAllRaw(ShapeKind kind, Vector3 center, Quaternion rotation, float radius, float halfHeight, Vector3 halfExtents,
            Vector3 direction, float maxDistance, JoltLayerMask layerMask, JoltQueryTriggerInteraction queryTriggerInteraction, out Vector3 dir, out float length)
        {
            if (!QueryEngine.Begin())
            {
                dir = default;
                length = 0f;
                return 0;
            }

            if (!QueryEngine.BuildSweep(direction, maxDistance, out dir, out length))
                return 0;

            return QueryEngine.CastShapeAll(kind, center, rotation, radius, halfHeight, halfExtents, dir, length, CastSettings,
                MakeFilter(layerMask, queryTriggerInteraction));
        }

        // Resolves the first `count` entries of QueryEngine.ShapeHits into `results`.
        private static void FillCastHits(JoltRaycastHit[] results, int count, Vector3 dir, float length)
        {
            QueryEngine.EnsureResolveCapacity(count);
            ShapeCastResult[] raw = QueryEngine.ShapeHits;
            for (int i = 0; i < count; i++)
            {
                QueryEngine.ResolveIds[i] = raw[i].BodyID2;
                QueryEngine.ResolveSubShapes[i] = raw[i].SubShapeID2;
                QueryEngine.ResolvePoints[i] = QueryEngine.ToVector3(raw[i].ContactPointOn2);
            }

            QueryEngine.ResolveMany(count, QueryEngine.ResolveFlags.None);

            for (int i = 0; i < count; i++)
                SetCastHit(ref results[i], raw[i], QueryEngine.Resolved[i], dir, length);
        }

        // Jolt recommends -PenetrationAxis for cast normals because the face normal is unreliable on edges and vertices.
        private static void SetCastHit(ref JoltRaycastHit hit, in ShapeCastResult raw, in QueryEngine.ResolvedHit resolved, Vector3 dir, float length)
        {
            hit.Set(QueryEngine.ToVector3(raw.ContactPointOn2),
                QueryEngine.NormalFromAxis(raw.PenetrationAxis, -dir),
                raw.Fraction * length, raw.Fraction, 0f,
                raw.BodyID2, raw.SubShapeID2, resolved);
        }

        #endregion
    }
}
