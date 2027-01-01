using System;
using System.Collections.Generic;
using UnityEngine;

namespace Jolt.Physics.Examples.Queries
{
    /// <summary>
    /// Runs a <see cref="PhysicsTrace"/> ray, sphere cast or overlap along this object's forward axis with per-shape
    /// filters. <see cref="PhysicsTraceBuilder.IgnoreShape"/> skips single shapes, such as a compound child without its
    /// whole body, and <see cref="PhysicsTraceBuilder.WithShapeFilter"/> skips every shape the predicate rejects. Hits
    /// are recorded per collider, meaning the shape's GameObject, nearest first.
    /// </summary>
    public class ShapeFilterExample : QueryExample
    {
        /// <summary>The kind of trace to run.</summary>
        public enum Mode
        {
            /// <summary>A ray of length <see cref="distance"/>.</summary>
            Ray,

            /// <summary>A sphere of <see cref="radius"/> swept over <see cref="distance"/>.</summary>
            SphereCast,

            /// <summary>An overlap with a sphere of <see cref="radius"/> at this object.</summary>
            OverlapSphere,
        }

        /// <summary>The kind of trace to run.</summary>
        public Mode mode;

        /// <summary>Length of the ray or sphere cast, in metres.</summary>
        public float distance = 6f;

        /// <summary>Sphere radius for SphereCast and OverlapSphere, in metres.</summary>
        [Tooltip("Sphere radius for SphereCast and OverlapSphere.")]
        public float radius = 0.25f;

        /// <summary>Shapes passed to IgnoreShape.</summary>
        [Tooltip("Shapes passed to IgnoreShape.")]
        public List<PhysicsShape> ignoreShapes = new();

        /// <summary>When set, WithShapeFilter skips every shape whose GameObject name starts with this.</summary>
        [Tooltip("When set, WithShapeFilter skips every shape whose GameObject name starts with this.")]
        public string skipNamePrefix;

        private static readonly TraceResult[] Results = new TraceResult[16];
        private Func<PhysicsShape, bool> _predicate;

        protected override void RunQuery()
        {
            Vector3 start = transform.position;
            Vector3 end = start + transform.forward * distance;

            PhysicsTraceBuilder trace = mode switch
            {
                Mode.SphereCast => PhysicsTrace.Sphere(start, end, radius),
                Mode.OverlapSphere => PhysicsTrace.OverlapSphere(start, radius),
                _ => PhysicsTrace.Ray(start, end),
            };

            foreach (PhysicsShape shape in ignoreShapes)
                trace = trace.IgnoreShape(shape);
            if (!string.IsNullOrEmpty(skipNamePrefix))
                trace = trace.WithShapeFilter(_predicate ??= Accept);

            int count = trace.RunAll(Results);
            for (int i = 0; i < count; i++)
            {
                TraceResult r = Results[i];

                GameObject go = r.Shape ? r.Shape.gameObject : r.GameObject;
                if (go && !hits.Contains(go))
                    hits.Add(go);
            }

            if (mode == Mode.OverlapSphere)
            {
                ShowBeam(start, start);
                ShowMarker(start, false);
                Result = count == 0 ? "no overlap" : $"{hits.Count} shape(s)";
                return;
            }

            if (count > 0)
            {
                ShowBeam(start, Results[0].HitPosition);
                ShowMarker(Results[0].HitPosition);
                Result = $"first: {NameOf(hits.Count > 0 ? hits[0] : null)}";
            }
            else
            {
                ShowBeam(start, end);
                ShowMarker(end, false);
                Result = "no hit";
            }
        }

        private bool Accept(PhysicsShape shape) => !shape.name.StartsWith(skipNamePrefix, StringComparison.Ordinal);
    }
}
