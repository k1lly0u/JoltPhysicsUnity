using UnityEngine;

namespace Jolt.Physics.Examples.Queries
{
    /// <summary>
    /// Traces a ray or a sphere along this object's forward axis with the fluent <see cref="PhysicsTrace"/> API, which
    /// adds ignore lists to the query. IgnoreGameObject skips the bodies on one object, IgnoreGameObjectHierarchy skips
    /// every body under it, such as a player and what it carries, and IgnoreTriggers skips sensors.
    /// </summary>
    public class TraceExample : QueryExample
    {
        /// <summary>Length of the trace, in metres.</summary>
        public float distance = 10f;

        /// <summary>0 traces a ray. A larger value sweeps a sphere of this radius.</summary>
        [Tooltip("0 traces a ray, more sweeps a sphere of this radius.")]
        public float radius;

        /// <summary>Object whose bodies the trace skips.</summary>
        [Tooltip("Object whose bodies the trace skips.")]
        public GameObject ignore;

        /// <summary>Also skip the bodies of every child of <see cref="ignore"/>.</summary>
        [Tooltip("Also skip the bodies of every child of 'ignore'.")]
        public bool ignoreHierarchy;

        /// <summary>Skip sensor bodies, also called triggers.</summary>
        [Tooltip("Skip sensor bodies, also called triggers.")]
        public bool ignoreTriggers;

        protected override void RunQuery()
        {
            Vector3 start = transform.position;
            Vector3 end = start + transform.forward * distance;

            PhysicsTraceBuilder trace = radius > 0f ? PhysicsTrace.Sphere(start, end, radius) : PhysicsTrace.Ray(start, end);
            if (ignore)
                trace = ignoreHierarchy ? trace.IgnoreGameObjectHierarchy(ignore) : trace.IgnoreGameObject(ignore);

            if (ignoreTriggers)
                trace = trace.IgnoreTriggers();

            TraceResult result = trace.Run();
            if (result.Hit)
            {
                hits.Add(result.GameObject);
                ShowBeam(start, result.HitPosition);
                ShowMarker(result.HitPosition);
                // Traces treat convex shapes as solid. Starting inside one hits it at once.
                Result = result.StartedSolid
                    ? $"{NameOf(result.GameObject)} (started inside)"
                    : $"{NameOf(result.GameObject)} at {result.Fraction * distance:0.0} m";
            }
            else
            {
                ShowBeam(start, end);
                ShowMarker(end, false);
                Result = "no hit";
            }
        }
    }
}
