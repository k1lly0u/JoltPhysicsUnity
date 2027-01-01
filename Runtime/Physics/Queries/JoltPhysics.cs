using System;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// World queries shaped like <c>UnityEngine.Physics</c>, with the same method names, parameter order and
    /// defaults. Ported code mostly changes <c>Physics</c> to <c>JoltPhysics</c>, <c>RaycastHit</c> to
    /// <see cref="JoltRaycastHit"/>, <c>Collider</c> to <see cref="PhysicsShape"/> and
    /// <c>QueryTriggerInteraction</c> to <see cref="JoltQueryTriggerInteraction"/>.
    /// <para>The conventions are the same as in Unity. Boxes take half extents. Capsules take the two sphere centers and
    /// a radius. Directions do not need to be unit length, and cast distance is how far the shape's center travels.</para>
    /// <para><c>layerMask</c> is a <see cref="JoltLayerMask"/> over the Jolt object layers of the project's layer matrix,
    /// where bit N selects object layer N. When omitted it is every layer. Build it with
    /// <see cref="JoltLayerMask.GetMask"/> or pass an <c>int</c> such as <c>1 &lt;&lt; layer</c>. A Unity
    /// <c>LayerMask</c> does not compile here because its bits are Unity layer numbers, so convert it with
    /// <see cref="JoltLayerMask.FromLayerMask"/>. Object layers 32 and up are only hit by
    /// <see cref="JoltLayerMask.Everything"/>.</para>
    /// <para>A ray that starts inside a collider does not hit it, and the single-hit shape casts skip colliders the
    /// shape already overlaps at the start. The *All and *NonAlloc casts report those with distance 0.</para>
    /// <para>*NonAlloc methods do not allocate once their internal buffers have grown. Results are sorted nearest first,
    /// and when there are more hits than the array holds the nearest are kept. Overlap* with a
    /// <see cref="PhysicsShape"/>[] lists each collider once, and a compound body's child colliders separately. The
    /// <see cref="PhysicsBody"/>[] overloads of the NonAlloc methods list each body once.</para>
    /// <para>The world lifecycle and settings such as <see cref="IsInitialized"/>, <see cref="Initialize"/> and
    /// <see cref="gravity"/> are here too, so scripts outside the Jolt namespaces need not name the <see cref="Jolt"/> class.</para>
    /// <para>Main thread only. <see cref="PhysicsTrace"/> is the fluent API with ignore lists, more shapes and per-shape
    /// filters such as <see cref="PhysicsTraceBuilder.WithShapeFilter"/> and <see cref="PhysicsTraceBuilder.IgnoreShape"/>.</para>
    /// </summary>
    public static partial class JoltPhysics
    {
        /// <summary>Layer mask that selects every object layer, as an <c>int</c>. Same as <see cref="JoltLayerMask.Everything"/>.</summary>
        public const int AllLayers = ~0;

        /// <summary>Default mask for raycasts and casts, which is every object layer because Jolt has no "Ignore Raycast"
        /// layer. Omitting <c>layerMask</c> gives the same.</summary>
        public const int DefaultRaycastLayers = ~0;

        /// <summary>Cast length used when maxDistance is infinite.</summary>
        public const float InfiniteCastDistance = QueryEngine.InfiniteDistance;

        /// <summary>Whether queries hit sensor or trigger bodies when they pass <see cref="JoltQueryTriggerInteraction.UseGlobal"/>. Default true, like Unity.</summary>
        public static bool queriesHitTriggers { get; set; } = true;

        /// <summary>Whether raycasts and casts hit the back faces of mesh triangles. Default false, like Unity.</summary>
        public static bool queriesHitBackfaces { get; set; }

        // Statics survive play sessions when domain reload is off. Start each session from defaults.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSettings()
        {
            queriesHitTriggers = true;
            queriesHitBackfaces = false;
        }

        #region Raycast

        /// <summary>Casts a ray and reports whether it hit anything.</summary>
        public static bool Raycast(Vector3 origin, Vector3 direction, float maxDistance = float.PositiveInfinity,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => RayClosest(origin, direction, maxDistance, layerMask, queryTriggerInteraction, wantHit: false, out _);

        /// <summary>Casts a ray and returns the closest hit in <paramref name="hitInfo"/>.</summary>
        public static bool Raycast(Vector3 origin, Vector3 direction, out JoltRaycastHit hitInfo, float maxDistance = float.PositiveInfinity,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => RayClosest(origin, direction, maxDistance, layerMask, queryTriggerInteraction, wantHit: true, out hitInfo);

        /// <summary>Casts a ray and reports whether it hit anything.</summary>
        public static bool Raycast(Ray ray, float maxDistance = float.PositiveInfinity,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => RayClosest(ray.origin, ray.direction, maxDistance, layerMask, queryTriggerInteraction, wantHit: false, out _);

        /// <summary>Casts a ray and returns the closest hit in <paramref name="hitInfo"/>.</summary>
        public static bool Raycast(Ray ray, out JoltRaycastHit hitInfo, float maxDistance = float.PositiveInfinity,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => RayClosest(ray.origin, ray.direction, maxDistance, layerMask, queryTriggerInteraction, wantHit: true, out hitInfo);

        /// <summary>Casts a ray and returns every hit, nearest first.</summary>
        public static JoltRaycastHit[] RaycastAll(Vector3 origin, Vector3 direction, float maxDistance = float.PositiveInfinity,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => RayAll(origin, direction, maxDistance, layerMask, queryTriggerInteraction);

        /// <summary>Casts a ray and returns every hit, nearest first.</summary>
        public static JoltRaycastHit[] RaycastAll(Ray ray, float maxDistance = float.PositiveInfinity,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => RayAll(ray.origin, ray.direction, maxDistance, layerMask, queryTriggerInteraction);

        /// <summary>Casts a ray and writes the nearest hits into <paramref name="results"/>. Returns the number written.</summary>
        public static int RaycastNonAlloc(Ray ray, JoltRaycastHit[] results, float maxDistance = float.PositiveInfinity,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => RayNonAlloc(ray.origin, ray.direction, results, maxDistance, layerMask, queryTriggerInteraction);

        /// <summary>Casts a ray and writes the nearest hits into <paramref name="results"/>. Returns the number written.</summary>
        public static int RaycastNonAlloc(Vector3 origin, Vector3 direction, JoltRaycastHit[] results, float maxDistance = float.PositiveInfinity,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
            => RayNonAlloc(origin, direction, results, maxDistance, layerMask, queryTriggerInteraction);

        /// <summary>True if any collider intersects the line from <paramref name="start"/> to <paramref name="end"/>.</summary>
        public static bool Linecast(Vector3 start, Vector3 end,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
        {
            Vector3 delta = end - start;
            return RayClosest(start, delta, delta.magnitude, layerMask, queryTriggerInteraction, wantHit: false, out _);
        }

        /// <summary>Returns the first hit on the line from <paramref name="start"/> to <paramref name="end"/>.</summary>
        public static bool Linecast(Vector3 start, Vector3 end, out JoltRaycastHit hitInfo,
            JoltLayerMask layerMask = default, JoltQueryTriggerInteraction queryTriggerInteraction = JoltQueryTriggerInteraction.UseGlobal)
        {
            Vector3 delta = end - start;
            return RayClosest(start, delta, delta.magnitude, layerMask, queryTriggerInteraction, wantHit: true, out hitInfo);
        }

        #endregion

        #region Ray Core

        internal static QueryEngine.Filter MakeFilter(JoltLayerMask layerMask, JoltQueryTriggerInteraction queryTriggerInteraction)
        {
            bool includeTriggers = queryTriggerInteraction switch
            {
                JoltQueryTriggerInteraction.Collide => true,
                JoltQueryTriggerInteraction.Ignore => false,
                _ => queriesHitTriggers,
            };

            return new QueryEngine.Filter(layerMask, includeTriggers);
        }

        // As in Unity, a ray starting inside a convex collider does not report it.
        private static RayCastSettings RaySettings => QueryEngine.RaySettings(treatConvexAsSolid: false, queriesHitBackfaces);

        private static bool RayClosest(Vector3 origin, Vector3 direction, float maxDistance, JoltLayerMask layerMask,
            JoltQueryTriggerInteraction queryTriggerInteraction, bool wantHit, out JoltRaycastHit hit)
        {
            hit = default;
            if (!QueryEngine.Begin() || !QueryEngine.BuildSweep(direction, maxDistance, out Vector3 dir, out float length))
                return false;

            QueryEngine.Filter filter = MakeFilter(layerMask, queryTriggerInteraction);
            if (!QueryEngine.CastRayClosest(origin, dir, length, RaySettings, filter, out RayCastResult raw))
                return false;

            if (wantHit)
            {
                float distance = raw.Fraction * length;
                Vector3 point = origin + dir * distance;
                QueryEngine.ResolvedHit resolved = QueryEngine.Resolve(raw.BodyID, raw.SubShapeID, point, QueryEngine.ResolveFlags.Normal);
                hit.Set(point, resolved.HasNormal ? resolved.Normal : -dir, distance, raw.Fraction, 0f, raw.BodyID, raw.SubShapeID, resolved);
            }

            return true;
        }

        private static JoltRaycastHit[] RayAll(Vector3 origin, Vector3 direction, float maxDistance, JoltLayerMask layerMask,
            JoltQueryTriggerInteraction queryTriggerInteraction)
        {
            int count = RayAllRaw(origin, direction, maxDistance, layerMask, queryTriggerInteraction, out Vector3 dir, out float length);
            if (count == 0) return Array.Empty<JoltRaycastHit>();

            JoltRaycastHit[] results = new JoltRaycastHit[count];
            FillRayHits(results, count, origin, dir, length);
            return results;
        }

        private static int RayNonAlloc(Vector3 origin, Vector3 direction, JoltRaycastHit[] results, float maxDistance, JoltLayerMask layerMask,
            JoltQueryTriggerInteraction queryTriggerInteraction)
        {
            if (results == null || results.Length == 0) return 0;

            int count = RayAllRaw(origin, direction, maxDistance, layerMask, queryTriggerInteraction, out Vector3 dir, out float length);
            count = Math.Min(count, results.Length);
            FillRayHits(results, count, origin, dir, length);
            return count;
        }

        private static int RayAllRaw(Vector3 origin, Vector3 direction, float maxDistance, JoltLayerMask layerMask,
            JoltQueryTriggerInteraction queryTriggerInteraction, out Vector3 dir, out float length)
        {
            if (!QueryEngine.Begin())
            {
                dir = default;
                length = 0f;
                return 0;
            }

            if (!QueryEngine.BuildSweep(direction, maxDistance, out dir, out length))
                return 0;

            return QueryEngine.CastRayAll(origin, dir, length, RaySettings, MakeFilter(layerMask, queryTriggerInteraction));
        }

        // Resolves the first `count` entries of QueryEngine.RayHits into `results`.
        private static void FillRayHits(JoltRaycastHit[] results, int count, Vector3 origin, Vector3 dir, float length)
        {
            QueryEngine.EnsureResolveCapacity(count);
            RayCastResult[] raw = QueryEngine.RayHits;
            for (int i = 0; i < count; i++)
            {
                QueryEngine.ResolveIds[i] = raw[i].BodyID;
                QueryEngine.ResolveSubShapes[i] = raw[i].SubShapeID;
                QueryEngine.ResolvePoints[i] = origin + dir * (raw[i].Fraction * length);
            }

            QueryEngine.ResolveMany(count, QueryEngine.ResolveFlags.Normal);

            for (int i = 0; i < count; i++)
            {
                ref QueryEngine.ResolvedHit resolved = ref QueryEngine.Resolved[i];
                results[i].Set(QueryEngine.ResolvePoints[i], resolved.HasNormal ? resolved.Normal : -dir,
                    raw[i].Fraction * length, raw[i].Fraction, 0f, raw[i].BodyID, raw[i].SubShapeID, resolved);
            }
        }

        #endregion
    }
}
