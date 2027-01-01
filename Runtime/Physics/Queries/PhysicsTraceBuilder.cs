using System;
using System.Collections.Generic;
using UnityEngine;
using ShapeKind = Jolt.Physics.QueryEngine.ShapeKind;

namespace Jolt.Physics
{
    /// <summary>
    /// Fluent builder for a single trace against the Jolt physics world. Construct it with
    /// <see cref="PhysicsTrace.Ray"/>, <see cref="PhysicsTrace.Sphere"/>,
    /// <see cref="PhysicsTrace.Box"/>, <see cref="PhysicsTrace.Capsule"/>,
    /// <see cref="PhysicsTrace.Cylinder"/> or the <c>PhysicsTrace.Overlap*</c> methods. Chain filters such as
    /// <see cref="WithLayers(ObjectLayer[])"/>, <see cref="WithLayerMask"/>, <see cref="IgnoreGameObject"/>,
    /// <see cref="IgnoreGameObjectHierarchy"/>, <see cref="IgnoreBody"/>, <see cref="IgnoreShape"/>,
    /// <see cref="WithShapeFilter"/>, <see cref="IgnoreTriggers"/> and <see cref="WithTriggerInteraction"/>, then
    /// call <see cref="Run"/> for the closest hit or <see cref="RunAll"/> for every hit.
    /// <para>It is meant to be written inline at the call site, for example
    /// <c>PhysicsTrace.Sphere(start, end, 0.5f).IgnoreGameObject(go).Run()</c>.
    /// The struct is mutable and instance methods return <c>this</c>, so the fluent chain does not allocate
    /// per call. The only allocation is the ignore list, which is created when the first ignore method is called.</para>
    /// </summary>
    public struct PhysicsTraceBuilder
    {
        #region Fields

        private TraceKind _kind;
        private Vector3 _origin;       // Ray origin, or the start of the shape's center.
        private Vector3 _direction;    // Unit length cast direction.
        private float _maxDistance;    // Cast length, how far the origin or shape center travels.

        // Shape-specific values, zero or identity when unused.
        private Quaternion _rotation;  // Box, capsule and cylinder orientation.
        private float _radius;         // Sphere, capsule and cylinder.
        private float _halfHeight;     // Capsule and cylinder.
        private Vector3 _halfExtents;  // Box.

        // Filter state.
        private JoltLayerMask _layerMask; // The default is Everything.
        private List<uint> _ignoredBodyIds; // Null until the first ignore call, since most traces ignore nothing.
        private List<IntPtr> _ignoredShapes; // Native shape handles skipped through Jolt's ShapeFilter.
        private Func<PhysicsShape, bool> _shapePredicate;

        // Jolt's CastRay, CastShape and CollideShape hit sensor bodies by default, and so do traces until
        // IgnoreTriggers is called. Stored negated so the zero-initialized struct includes triggers without every
        // factory setting the flag.
        private bool _excludeTriggers;

        #endregion

        #region Properties

        internal bool IsOverlap => _kind >= TraceKind.OverlapSphere;
        internal bool IncludeTriggers => !_excludeTriggers;

        private QueryEngine.Filter Filter => new(_layerMask, IncludeTriggers, _ignoredBodyIds, _ignoredShapes, _shapePredicate);

        #endregion

        #region Constructors

        internal static PhysicsTraceBuilder Ray(Vector3 start, Vector3 end)
            => Cast(TraceKind.Ray, start, end, Quaternion.identity);

        internal static PhysicsTraceBuilder Sphere(Vector3 start, Vector3 end, float radius)
        {
            PhysicsTraceBuilder b = Cast(TraceKind.Sphere, start, end, Quaternion.identity);
            b._radius = radius;
            return b;
        }

        internal static PhysicsTraceBuilder Box(Vector3 start, Vector3 end, Vector3 halfExtents, Quaternion rotation)
        {
            PhysicsTraceBuilder b = Cast(TraceKind.Box, start, end, rotation);
            b._halfExtents = halfExtents;
            return b;
        }

        internal static PhysicsTraceBuilder Capsule(Vector3 start, Vector3 end, float halfHeight, float radius, Quaternion rotation)
        {
            PhysicsTraceBuilder b = Cast(TraceKind.Capsule, start, end, rotation);
            b._halfHeight = halfHeight;
            b._radius = radius;
            return b;
        }

        internal static PhysicsTraceBuilder Cylinder(Vector3 start, Vector3 end, float halfHeight, float radius, Quaternion rotation)
        {
            PhysicsTraceBuilder b = Cast(TraceKind.Cylinder, start, end, rotation);
            b._halfHeight = halfHeight;
            b._radius = radius;
            return b;
        }

        // The distance is measured from start to end for the origin or shape center.
        private static PhysicsTraceBuilder Cast(TraceKind kind, Vector3 start, Vector3 end, Quaternion rotation)
        {
            Vector3 direction = end - start;
            return new PhysicsTraceBuilder
            {
                _kind = kind,
                _origin = start,
                _direction = direction.normalized,
                _maxDistance = direction.magnitude,
                _rotation = rotation,
            };
        }

        internal static PhysicsTraceBuilder OverlapSphere(Vector3 center, float radius)
            => new()
            {
                _kind = TraceKind.OverlapSphere,
                _origin = center,
                _radius = radius,
                _rotation = Quaternion.identity,
            };

        internal static PhysicsTraceBuilder OverlapBox(Vector3 center, Vector3 halfExtents, Quaternion rotation)
            => new()
            {
                _kind = TraceKind.OverlapBox,
                _origin = center,
                _halfExtents = halfExtents,
                _rotation = rotation,
            };

        internal static PhysicsTraceBuilder OverlapCapsule(Vector3 center, float halfHeight, float radius, Quaternion rotation)
            => new()
            {
                _kind = TraceKind.OverlapCapsule,
                _origin = center,
                _halfHeight = halfHeight,
                _radius = radius,
                _rotation = rotation,
            };

        internal static PhysicsTraceBuilder OverlapCylinder(Vector3 center, float halfHeight, float radius, Quaternion rotation)
            => new()
            {
                _kind = TraceKind.OverlapCylinder,
                _origin = center,
                _halfHeight = halfHeight,
                _radius = radius,
                _rotation = rotation,
            };

        #endregion

        #region Filters

        /// <summary>Restrict the trace to the given object layers.</summary>
        public PhysicsTraceBuilder WithLayers(params ObjectLayer[] layers)
        {
            _layerMask = JoltLayerMask.FromLayers(layers);
            return this;
        }

        /// <summary>Restrict the trace to one object layer without allocating a params array.</summary>
        public PhysicsTraceBuilder WithLayers(ObjectLayer layer)
        {
            _layerMask = JoltLayerMask.FromLayer(layer);
            return this;
        }

        /// <summary>
        /// Restrict the trace to a layer mask where bit N selects object layer N. Build one with
        /// <see cref="JoltLayerMask.GetMask"/> or pass an <c>int</c>. Convert a Unity <c>LayerMask</c> with
        /// <see cref="JoltLayerMask.FromLayerMask"/>.
        /// </summary>
        public PhysicsTraceBuilder WithLayerMask(JoltLayerMask layerMask)
        {
            _layerMask = layerMask;
            return this;
        }

        /// <summary>
        /// Skip sensor or trigger bodies for this trace. By default they are included, as in Jolt's native CastRay,
        /// CastShape and CollideShape. This matches Unity's <c>QueryTriggerInteraction.Ignore</c>.
        /// </summary>
        public PhysicsTraceBuilder IgnoreTriggers()
        {
            _excludeTriggers = true;
            return this;
        }

        /// <summary>Unity-style trigger choice. <see cref="JoltQueryTriggerInteraction.UseGlobal"/> reads <see cref="JoltPhysics.queriesHitTriggers"/>.</summary>
        public PhysicsTraceBuilder WithTriggerInteraction(JoltQueryTriggerInteraction queryTriggerInteraction)
        {
            _excludeTriggers = queryTriggerInteraction switch
            {
                JoltQueryTriggerInteraction.Collide => false,
                JoltQueryTriggerInteraction.Ignore => true,
                _ => !JoltPhysics.queriesHitTriggers,
            };

            return this;
        }

        /// <summary>
        /// Ignore every <see cref="PhysicsBody"/> and <see cref="PhysicsShape"/> directly on
        /// <paramref name="go"/>. A shape with no body on its own GameObject is resolved to its
        /// owning body by walking up the transform hierarchy, or to its own static body when it
        /// is an implicit static collider. Does nothing when <paramref name="go"/> is null or hosts no bodies or
        /// shapes. A common use is <c>IgnoreGameObject(gameObject)</c> to exclude the caller from its own trace.
        /// </summary>
        public PhysicsTraceBuilder IgnoreGameObject(GameObject go)
        {
            if (!go) return this;

            foreach (PhysicsBody body in go.GetComponents<PhysicsBody>())
                AddIgnoredBody(body);
            foreach (PhysicsShape shape in go.GetComponents<PhysicsShape>())
                AddIgnoredBodyForShape(shape);
            return this;
        }

        /// <summary>
        /// Ignore every <see cref="PhysicsBody"/> and <see cref="PhysicsShape"/> on
        /// <paramref name="root"/> and all of its active or inactive descendants. For each shape that has no body
        /// on its own GameObject, the owning body is found by walking up the transform hierarchy and is ignored too.
        /// Implicit static colliders, which are shapes with no body, under <paramref name="root"/> are ignored as
        /// well. Use it to exclude a whole rig in one call, such as a player with held items, a vehicle with its
        /// wheels, a ragdoll or compound sub-shapes.
        /// </summary>
        public PhysicsTraceBuilder IgnoreGameObjectHierarchy(GameObject root)
        {
            if (!root) return this;

            foreach (PhysicsBody body in root.GetComponentsInChildren<PhysicsBody>(includeInactive: true))
                AddIgnoredBody(body);
            foreach (PhysicsShape shape in root.GetComponentsInChildren<PhysicsShape>(includeInactive: true))
                AddIgnoredBodyForShape(shape);
            return this;
        }

        /// <summary>Ignore a specific body. Does nothing when <paramref name="body"/> is null or has no native body.</summary>
        public PhysicsTraceBuilder IgnoreBody(PhysicsBody body)
        {
            AddIgnoredBody(body);
            return this;
        }

        /// <summary>
        /// Ignore one shape and everything under it, through Jolt's ShapeFilter. On a compound, which is a body with
        /// child shapes or a <see cref="CompoundPhysicsShape"/>, only that child is skipped and the body's other
        /// children can still be hit. Passing the body's own outermost shape skips the whole body. To skip whole
        /// bodies cheaply, prefer <see cref="IgnoreBody"/> or <see cref="IgnoreGameObject"/>, which filter natively
        /// without calling back into C#. Does nothing when <paramref name="shape"/> is null or has not built its
        /// native shape.
        /// </summary>
        public PhysicsTraceBuilder IgnoreShape(PhysicsShape shape)
        {
            if (!shape || !shape.HasShape) return this;

            IntPtr handle = shape.GetOrCreateShape().Handle;
            _ignoredShapes ??= new List<IntPtr>(4);

            if (!_ignoredShapes.Contains(handle))
                _ignoredShapes.Add(handle);

            return this;
        }

        /// <summary>
        /// Only report shapes for which <paramref name="predicate"/> returns true. Null removes the predicate, and a
        /// second call replaces the first. It runs inside Jolt's ShapeFilter, which asks at every level of a body's
        /// shape tree, so the predicate sees the outermost shape of a body first and then each compound child.
        /// Returning false skips that shape and everything under it. Shapes not built by a
        /// <see cref="PhysicsShape"/> component, such as bodies created in code, always pass. It runs on the main
        /// thread during the query, so keep it cheap and do not run another query from inside it. Combines with
        /// layer, body and <see cref="IgnoreShape"/> filters.
        /// <para>For example <c>PhysicsTrace.Ray(a, b).WithShapeFilter(s =&gt; !s.CompareTag("Glass")).Run()</c>.</para>
        /// </summary>
        public PhysicsTraceBuilder WithShapeFilter(Func<PhysicsShape, bool> predicate)
        {
            _shapePredicate = predicate;
            return this;
        }

        private void AddIgnoredBody(PhysicsBody body)
        {
            if (!body || !body.IsValid) return;

            AddIgnoredBodyId(body.BodyID.Id);
        }

        private void AddIgnoredBodyId(uint id)
        {
            _ignoredBodyIds ??= new List<uint>(4);
            // Ignore lists are tiny, so a linear scan to dedupe beats a HashSet allocation.
            for (int i = 0; i < _ignoredBodyIds.Count; i++)
                if (_ignoredBodyIds[i] == id) return;
            _ignoredBodyIds.Add(id);
        }

        // Shapes are not in the broad phase themselves. They are sub-shapes of some body's shape graph. The owning
        // body is the nearest PhysicsBody ancestor, including the shape's own GameObject when body and shape share
        // it. A shape with no body ancestor is an implicit static collider with a static body of its own.
        private void AddIgnoredBodyForShape(PhysicsShape shape)
        {
            if (!shape) return;

            PhysicsBody owner = shape.GetComponentInParent<PhysicsBody>(includeInactive: true);
            if (owner)
            {
                AddIgnoredBody(owner);
                return;
            }

            // For an implicit static collider, the shape or the compound or decorator above it that consumes it
            // owns a static body of its own.
            for (Transform t = shape.transform; t; t = t.parent)
            {
                foreach (PhysicsShape candidate in t.GetComponents<PhysicsShape>())
                {
                    if (candidate.HasStaticBody)
                    {
                        AddIgnoredBodyId(candidate.StaticBodyID.Id);
                        return;
                    }
                }
            }
        }

        #endregion

        #region Execution

        /// <summary>
        /// Executes the trace and returns the closest hit. Check <see cref="TraceResult.Hit"/>.
        /// Overlap kinds have no closest hit, so they return the deepest overlap with its contact point, normal and
        /// penetration depth. Use <see cref="Any"/> for a bool, or <see cref="RunAll"/> to collect every
        /// overlapping shape.
        /// </summary>
        public TraceResult Run()
        {
            if (_kind == TraceKind.Ray)
                return PhysicsTrace.RunRayClosest(_origin, _direction, _maxDistance, Filter);

            if (IsOverlap)
                return PhysicsTrace.RunOverlapFirst(ShapeOf(_kind), _origin, _rotation, _radius, _halfHeight, _halfExtents, Filter);

            return PhysicsTrace.RunShapeClosest(ShapeOf(_kind), _origin, _rotation, _radius, _halfHeight, _halfExtents,
                                                _direction, _maxDistance, Filter);
        }

        /// <summary>
        /// Executes the trace and writes every hit into <paramref name="results"/>, nearest first,
        /// returning the count written. Hits past the span's length are dropped. Overlap kinds write one result per
        /// body and shape with the contact point, normal and penetration depth.
        /// </summary>
        public int RunAll(Span<TraceResult> results)
        {
            if (_kind == TraceKind.Ray)
                return PhysicsTrace.RunRayAll(_origin, _direction, _maxDistance, Filter, results);

            if (IsOverlap)
                return PhysicsTrace.RunOverlapAll(ShapeOf(_kind), _origin, _rotation, _radius, _halfHeight, _halfExtents, Filter, results);

            return PhysicsTrace.RunShapeAll(ShapeOf(_kind), _origin, _rotation, _radius, _halfHeight, _halfExtents,
                                            _direction, _maxDistance, Filter, results);
        }

        /// <summary>
        /// Executes the trace and reports whether anything was hit or overlapping. This is the cheapest option when
        /// you only need a bool, because overlaps stop at the first contact.
        /// </summary>
        public bool Any()
        {
            if (IsOverlap)
                return PhysicsTrace.RunOverlapAny(ShapeOf(_kind), _origin, _rotation, _radius, _halfHeight, _halfExtents, Filter);

            return Run().Hit;
        }

        private static ShapeKind ShapeOf(TraceKind kind) => kind switch
        {
            TraceKind.Sphere or TraceKind.OverlapSphere => ShapeKind.Sphere,
            TraceKind.Box or TraceKind.OverlapBox => ShapeKind.Box,
            TraceKind.Capsule or TraceKind.OverlapCapsule => ShapeKind.Capsule,
            _ => ShapeKind.Cylinder,
        };

        #endregion

        // Which world query the builder runs. Shape cast kinds map to CastShape, which sweeps. Overlap kinds map to
        // CollideShape, a static volume test.
        internal enum TraceKind : byte
        {
            Ray,
            Sphere,
            Box,
            Capsule,
            Cylinder,
            OverlapSphere,
            OverlapBox,
            OverlapCapsule,
            OverlapCylinder,
        }
    }
}
