using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Result of a <see cref="JoltPhysics"/> query, shaped like <c>UnityEngine.RaycastHit</c> with <c>point</c>,
    /// <c>normal</c>, <c>distance</c>, <c>collider</c>, <c>rigidbody</c>, <c>transform</c> and <c>triangleIndex</c>,
    /// so ported code mostly keeps its field accesses.
    /// </summary>
    public struct JoltRaycastHit
    {
        private Vector3 _point;
        private Vector3 _normal;
        private float _distance;
        private float _fraction;
        private float _penetrationDepth;
        private int _triangleIndex;
        private BodyID _bodyID;
        private SubShapeID _subShapeID;
        private PhysicsShape _collider;
        private PhysicsBody _body;

        /// <summary>World-space contact point on the surface that was hit.</summary>
        public Vector3 point { readonly get => _point; set => _point = value; }

        /// <summary>World-space surface normal at <see cref="point"/>, pointing away from the hit surface.</summary>
        public Vector3 normal { readonly get => _normal; set => _normal = value; }

        /// <summary>
        /// Distance from the query origin to the hit. For shape casts this is how far the shape travelled.
        /// It is 0 when the shape already overlapped at the start, and for overlap queries.
        /// </summary>
        public float distance { readonly get => _distance; set => _distance = value; }

        /// <summary>
        /// <see cref="distance"/> as a fraction from 0 to 1 of the cast length, which is maxDistance. A cast with an
        /// infinite maxDistance uses <see cref="JoltPhysics.InfiniteCastDistance"/>.
        /// </summary>
        public readonly float fraction => _fraction;

        /// <summary>How deep the query shape penetrates the hit shape for overlap queries. 0 for rays and casts.</summary>
        public readonly float penetrationDepth => _penetrationDepth;

        /// <summary>
        /// Triangle index in the source mesh for a <see cref="MeshPhysicsShape"/> built with per-triangle
        /// user data, otherwise -1.
        /// </summary>
        public readonly int triangleIndex => _triangleIndex;

        /// <summary>The shape component that was hit, which is the child shape for compounds. Can be null for bodies built in code.</summary>
        public readonly PhysicsShape collider => _collider;

        /// <summary>The body that was hit. Null for an implicit static collider, which is a shape with no body.</summary>
        public readonly PhysicsBody body => _body;

        /// <summary>Same as <see cref="body"/>, named like <c>RaycastHit.rigidbody</c>.</summary>
        public readonly PhysicsBody rigidbody => _body;

        /// <summary>The body's Transform, or the collider's when there is no body, like <c>RaycastHit.transform</c>.</summary>
        public readonly Transform transform
        {
            get
            {
                if (_body) return _body.transform;

                return _collider ? _collider.transform : null;
            }
        }

        /// <summary>The GameObject of <see cref="transform"/>.</summary>
        public readonly GameObject gameObject
        {
            get
            {
                if (_body) return _body.gameObject;

                return _collider ? _collider.gameObject : null;
            }
        }

        /// <summary>Jolt id of the body that was hit. Also valid for implicit static colliders.</summary>
        public readonly BodyID bodyID => _bodyID;

        /// <summary>Jolt sub-shape id of the hit, relative to the body's root shape.</summary>
        public readonly SubShapeID subShapeID => _subShapeID;

        internal void Set(Vector3 point, Vector3 normal, float distance, float fraction, float penetrationDepth,
            BodyID bodyID, SubShapeID subShapeID, in QueryEngine.ResolvedHit resolved)
        {
            _point = point;
            _normal = normal;
            _distance = distance;
            _fraction = fraction;
            _penetrationDepth = penetrationDepth;
            _bodyID = bodyID;
            _subShapeID = subShapeID;
            _triangleIndex = resolved.Triangle;
            _collider = resolved.Shape;
            _body = resolved.Body;
        }
    }
}
