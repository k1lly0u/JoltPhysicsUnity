using System;
using System.Collections.Generic;
using UnityEngine;
using ShapeKind = Jolt.Physics.QueryEngine.ShapeKind;

namespace Jolt.Physics
{
    public static partial class JoltPhysics
    {
        // Overlap queries come in three forms. PhysicsShape[], like Unity's Collider[], has one entry per collider.
        // The children of a compound body, such as child GameObjects with shapes or CompoundPhysicsShape children, are
        // listed separately like Unity does. PhysicsBody[] has one entry per body with a PhysicsBody component, so
        // implicit static colliders are not listed. JoltRaycastHit[] has one entry per collider with contact point,
        // normal and penetration depth.

        #region OverlapSphere

        /// <summary>Returns the colliders touching or inside the sphere, one per collider and compound children separately.</summary>
        public static PhysicsShape[] OverlapSphere(Vector3 position, float radius,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => OverlapColliders(ShapeKind.Sphere, position, Quaternion.identity, radius, 0f, default, null, layerMask, queryTriggerInteraction, out _);

        /// <summary>Writes the colliders touching or inside the sphere into <paramref name="results"/>, one per collider. Returns the number written.</summary>
        public static int OverlapSphereNonAlloc(Vector3 position, float radius, PhysicsShape[] results,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
        {
            OverlapColliders(ShapeKind.Sphere, position, Quaternion.identity, radius, 0f, default, results, layerMask, queryTriggerInteraction, out int count);
            return count;
        }

        /// <summary>Writes the bodies touching or inside the sphere into <paramref name="results"/>, one per body. Returns the number written.</summary>
        public static int OverlapSphereNonAlloc(Vector3 position, float radius, PhysicsBody[] results,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => OverlapBodies(ShapeKind.Sphere, position, Quaternion.identity, radius, 0f, default, results, layerMask, queryTriggerInteraction);

        /// <summary>Writes one hit with contact point, normal and penetration depth per overlapping collider. Returns the number written.</summary>
        public static int OverlapSphereNonAlloc(Vector3 position, float radius, JoltRaycastHit[] results,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => OverlapHits(ShapeKind.Sphere, position, Quaternion.identity, radius, 0f, default, results, layerMask, queryTriggerInteraction);

        /// <summary>True if any collider touches or is inside the sphere.</summary>
        public static bool CheckSphere(Vector3 position, float radius,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => Check(ShapeKind.Sphere, position, Quaternion.identity, radius, 0f, default, layerMask, queryTriggerInteraction);

        #endregion

        #region OverlapBox

        /// <summary>Returns the colliders touching or inside the box given by half extents, one per collider. A default orientation means identity.</summary>
        public static PhysicsShape[] OverlapBox(Vector3 center, Vector3 halfExtents, Quaternion orientation = default,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => OverlapColliders(ShapeKind.Box, center, orientation, 0f, 0f, halfExtents, null, layerMask, queryTriggerInteraction, out _);

        /// <summary>Writes the colliders touching or inside the box into <paramref name="results"/>, one per collider. Returns the number written.</summary>
        public static int OverlapBoxNonAlloc(Vector3 center, Vector3 halfExtents, PhysicsShape[] results, Quaternion orientation = default,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
        {
            OverlapColliders(ShapeKind.Box, center, orientation, 0f, 0f, halfExtents, results, layerMask, queryTriggerInteraction, out int count);
            return count;
        }

        /// <summary>Writes the bodies touching or inside the box into <paramref name="results"/>, one per body. Returns the number written.</summary>
        public static int OverlapBoxNonAlloc(Vector3 center, Vector3 halfExtents, PhysicsBody[] results, Quaternion orientation = default,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => OverlapBodies(ShapeKind.Box, center, orientation, 0f, 0f, halfExtents, results, layerMask, queryTriggerInteraction);

        /// <summary>Writes one hit with contact point, normal and penetration depth per collider overlapping the box. Returns the number written.</summary>
        public static int OverlapBoxNonAlloc(Vector3 center, Vector3 halfExtents, JoltRaycastHit[] results, Quaternion orientation = default,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => OverlapHits(ShapeKind.Box, center, orientation, 0f, 0f, halfExtents, results, layerMask, queryTriggerInteraction);

        /// <summary>True if any collider touches or is inside the box given by half extents.</summary>
        public static bool CheckBox(Vector3 center, Vector3 halfExtents, Quaternion orientation = default,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => Check(ShapeKind.Box, center, orientation, 0f, 0f, halfExtents, layerMask, queryTriggerInteraction);

        #endregion

        #region OverlapCapsule

        /// <summary>Returns the colliders touching or inside the capsule given by two sphere centers and a radius, one per collider.</summary>
        public static PhysicsShape[] OverlapCapsule(Vector3 point0, Vector3 point1, float radius,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
        {
            QueryEngine.CapsuleFromPoints(point0, point1, out Vector3 center, out float halfHeight, out Quaternion rotation);
            return OverlapColliders(ShapeKind.Capsule, center, rotation, radius, halfHeight, default, null, layerMask, queryTriggerInteraction, out _);
        }

        /// <summary>Writes the colliders touching or inside the capsule into <paramref name="results"/>, one per collider. Returns the number written.</summary>
        public static int OverlapCapsuleNonAlloc(Vector3 point0, Vector3 point1, float radius, PhysicsShape[] results,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
        {
            QueryEngine.CapsuleFromPoints(point0, point1, out Vector3 center, out float halfHeight, out Quaternion rotation);
            OverlapColliders(ShapeKind.Capsule, center, rotation, radius, halfHeight, default, results, layerMask, queryTriggerInteraction, out int count);
            return count;
        }

        /// <summary>Writes the bodies touching or inside the capsule into <paramref name="results"/>, one per body. Returns the number written.</summary>
        public static int OverlapCapsuleNonAlloc(Vector3 point0, Vector3 point1, float radius, PhysicsBody[] results,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
        {
            QueryEngine.CapsuleFromPoints(point0, point1, out Vector3 center, out float halfHeight, out Quaternion rotation);
            return OverlapBodies(ShapeKind.Capsule, center, rotation, radius, halfHeight, default, results, layerMask, queryTriggerInteraction);
        }

        /// <summary>Writes one hit with contact point, normal and penetration depth per collider overlapping the capsule. Returns the number written.</summary>
        public static int OverlapCapsuleNonAlloc(Vector3 point0, Vector3 point1, float radius, JoltRaycastHit[] results,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
        {
            QueryEngine.CapsuleFromPoints(point0, point1, out Vector3 center, out float halfHeight, out Quaternion rotation);
            return OverlapHits(ShapeKind.Capsule, center, rotation, radius, halfHeight, default, results, layerMask, queryTriggerInteraction);
        }

        /// <summary>True if any collider touches or is inside the capsule.</summary>
        public static bool CheckCapsule(Vector3 start, Vector3 end, float radius,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
        {
            QueryEngine.CapsuleFromPoints(start, end, out Vector3 center, out float halfHeight, out Quaternion rotation);
            return Check(ShapeKind.Capsule, center, rotation, radius, halfHeight, default, layerMask, queryTriggerInteraction);
        }

        #endregion

        #region Overlap Core

        // Overlaps count a touch from either side of a mesh triangle, like Unity.
        private static CollideShapeSettings OverlapSettings => QueryEngine.OverlapSettings(BackFaceMode.CollideWithBackFaces);

        private static bool Check(ShapeKind kind, Vector3 center, Quaternion rotation, float radius, float halfHeight, Vector3 halfExtents,
            JoltLayerMask layerMask, JoltQueryTriggerInteraction queryTriggerInteraction)
        {
            if (!QueryEngine.Begin()) return false;

            return QueryEngine.CollideShapeAny(kind, center, rotation, radius, halfHeight, halfExtents, OverlapSettings,
                MakeFilter(layerMask, queryTriggerInteraction));
        }

        // Writes into `results`, or allocates an exact-size array when `results` is null.
        private static PhysicsShape[] OverlapColliders(ShapeKind kind, Vector3 center, Quaternion rotation, float radius, float halfHeight,
            Vector3 halfExtents, PhysicsShape[] results, JoltLayerMask layerMask, JoltQueryTriggerInteraction queryTriggerInteraction, out int written)
        {
            written = 0;

            bool allocate = results == null;
            if (!allocate && results.Length == 0) return results;

            if (!QueryEngine.Begin()) return allocate ? Array.Empty<PhysicsShape>() : results;

            int count = QueryEngine.CollideShapeAll(kind, center, rotation, radius, halfHeight, halfExtents, OverlapSettings,
                MakeFilter(layerMask, queryTriggerInteraction));

            ResolveOverlaps(count);
            count = QueryEngine.DedupeOverlapsPerShape(count);

            // One entry per collider component, in contact order. Bodies built in code without a shape component
            // have no collider to report.
            SeenColliders.Clear();
            int unique = 0;
            for (int i = 0; i < count; i++)
            {
                PhysicsShape shape = QueryEngine.Resolved[i].Shape;
                if (shape && SeenColliders.Add(shape))
                    QueryEngine.Resolved[unique++].Shape = shape;
            }
            SeenColliders.Clear();

            if (allocate)
            {
                if (unique == 0) return Array.Empty<PhysicsShape>();

                results = new PhysicsShape[unique];
            }

            for (int i = 0; i < unique && written < results.Length; i++)
                results[written++] = QueryEngine.Resolved[i].Shape;
            return results;
        }

        private static readonly HashSet<PhysicsShape> SeenColliders = new();

        private static int OverlapBodies(ShapeKind kind, Vector3 center, Quaternion rotation, float radius, float halfHeight,
            Vector3 halfExtents, PhysicsBody[] results, JoltLayerMask layerMask, JoltQueryTriggerInteraction queryTriggerInteraction)
        {
            if (results == null || results.Length == 0 || !QueryEngine.Begin()) return 0;

            int count = QueryEngine.CollideShapeAll(kind, center, rotation, radius, halfHeight, halfExtents, OverlapSettings,
                MakeFilter(layerMask, queryTriggerInteraction));

            count = QueryEngine.DedupeOverlapsPerBody(count);

            int written = 0;
            for (int i = 0; i < count && written < results.Length; i++)
            {
                PhysicsBody body = PhysicsBody.FromBodyID(QueryEngine.OverlapHits[i].BodyID);
                if (body) results[written++] = body;
            }
            return written;
        }

        private static int OverlapHits(ShapeKind kind, Vector3 center, Quaternion rotation, float radius, float halfHeight,
            Vector3 halfExtents, JoltRaycastHit[] results, JoltLayerMask layerMask, JoltQueryTriggerInteraction queryTriggerInteraction)
        {
            if (results == null || results.Length == 0 || !QueryEngine.Begin()) return 0;

            int count = QueryEngine.CollideShapeAll(kind, center, rotation, radius, halfHeight, halfExtents, OverlapSettings,
                MakeFilter(layerMask, queryTriggerInteraction));

            ResolveOverlaps(count);
            count = QueryEngine.DedupeOverlapsPerShape(count);
            count = Math.Min(count, results.Length);

            for (int i = 0; i < count; i++)
            {
                ref QueryEngine.OverlapHit hit = ref QueryEngine.OverlapHits[i];
                results[i].Set(QueryEngine.ToVector3(hit.Point), QueryEngine.NormalFromAxis(hit.Axis, Vector3.zero),
                    0f, 0f, hit.Depth, hit.BodyID, hit.SubShapeID, QueryEngine.Resolved[i]);
            }
            return count;
        }

        private static void ResolveOverlaps(int count)
        {
            QueryEngine.EnsureResolveCapacity(count);
            QueryEngine.OverlapHit[] hits = QueryEngine.OverlapHits;
            for (int i = 0; i < count; i++)
            {
                QueryEngine.ResolveIds[i] = hits[i].BodyID;
                QueryEngine.ResolveSubShapes[i] = hits[i].SubShapeID;
                QueryEngine.ResolvePoints[i] = QueryEngine.ToVector3(hits[i].Point);
            }
            QueryEngine.ResolveMany(count, QueryEngine.ResolveFlags.None);
        }

        #endregion
    }
}
