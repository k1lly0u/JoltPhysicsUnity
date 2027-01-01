using System;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// The result of a <see cref="PhysicsTrace"/> query, returned by <see cref="PhysicsTraceBuilder.Run"/> and filled
    /// by <see cref="PhysicsTraceBuilder.RunAll"/>. Check <see cref="Hit"/> before reading the hit fields. The
    /// <see cref="JoltPhysics"/> queries return <see cref="JoltRaycastHit"/>, the RaycastHit style counterpart.
    /// </summary>
    public struct TraceResult
    {
        /// <summary>
        /// Whether the trace hit something.
        /// </summary>
        public bool Hit;

        /// <summary>
        /// Whether the trace started inside a solid.
        /// </summary>
        public bool StartedSolid;

        /// <summary>
        /// The start position of the trace.
        /// </summary>
        public Vector3 StartPosition;

        /// <summary>
        /// The end or hit position of the trace.
        /// </summary>
        public Vector3 EndPosition;

        /// <summary>
        /// The hit position of the trace.
        /// </summary>
        public Vector3 HitPosition;

        /// <summary>
        /// The surface normal at the hit, as a direction vector.
        /// </summary>
        public Vector3 Normal;

        /// <summary>
        /// Where the trace hit between the start and the original end positions, as a fraction from 0 to 1.
        /// </summary>
        public float Fraction;

        /// <summary>
        /// The GameObject that was hit. This is the body's, or the collider's for an implicit static collider.
        /// </summary>
        public GameObject GameObject;

        /// <summary>
        /// Never set. Jolt hits are <see cref="PhysicsShape"/>s, so use <see cref="Shape"/>.
        /// </summary>
        [Obsolete("Never set. Use TraceResult.Shape (the PhysicsShape that was hit).")]
        public Collider Collider;

        /// <summary>
        /// The physics body that was hit. Null for an implicit static collider.
        /// </summary>
        public PhysicsBody Body;

        /// <summary>
        /// The physics shape that was hit, if any. For compounds this is the child shape.
        /// </summary>
        public PhysicsShape Shape;

        /// <summary>
        /// The native Jolt material of the hit surface, or null when it has none.
        /// <see cref="PhysicsMaterialRegistry.FindAsset"/> maps it back to its <see cref="PhysicsMaterialAsset"/>.
        /// With both <c>using UnityEngine</c> and <c>using Jolt.Physics</c>, plain <c>PhysicsMaterial</c> is ambiguous
        /// with Unity's type, so write <c>Jolt.Physics.PhysicsMaterial</c> or <c>var</c>.
        /// </summary>
        public PhysicsMaterial Material;

        /// <summary>
        /// The direction of the trace ray.
        /// </summary>
        public Vector3 Direction;

        /// <summary>
        /// The triangle index that was hit, when the trace hit a mesh <see cref="PhysicsShape">physics shape</see>.
        /// </summary>
        public int Triangle;

        /// <summary>
        /// How deep the trace shape penetrates the hit shape, for overlaps and for casts that started overlapping.
        /// </summary>
        public float PenetrationDepth;

        /// <summary>
        /// Jolt id of the body that was hit.
        /// </summary>
        public BodyID BodyID;

        /// <summary>
        /// Jolt sub-shape id of the hit, relative to the body's root shape.
        /// </summary>
        public SubShapeID SubShapeID;

        /// <summary>
        /// The distance between start and end positions.
        /// </summary>
        public readonly float Distance => Vector3.Distance(StartPosition, EndPosition);

        /// <summary>
        /// The body's Transform, or the hit shape's when there is no body.
        /// </summary>
        public readonly Transform Transform => Body ? Body.transform : Shape ? Shape.transform : null;
    }
}
