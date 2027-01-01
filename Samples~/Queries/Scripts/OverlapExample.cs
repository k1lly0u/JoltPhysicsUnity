using System.Collections.Generic;
using UnityEngine;

namespace Jolt.Physics.Examples.Queries
{
    /// <summary>
    /// Finds the colliders inside a sphere, box or capsule at this object with JoltPhysics.OverlapSphereNonAlloc,
    /// OverlapBoxNonAlloc or OverlapCapsuleNonAlloc, which work like Unity's, or inside a cylinder with
    /// <see cref="PhysicsTrace.OverlapCylinder"/>, and tints what it found.
    /// </summary>
    public class OverlapExample : QueryExample
    {
        /// <summary>The shape the overlap query uses.</summary>
        public enum OverlapShape
        {
            /// <summary>JoltPhysics.OverlapSphereNonAlloc with <see cref="radius"/>.</summary>
            Sphere,

            /// <summary>
            /// JoltPhysics.OverlapBoxNonAlloc with <see cref="halfExtents"/>, turned like this object.
            /// </summary>
            Box,

            /// <summary>
            /// JoltPhysics.OverlapCapsuleNonAlloc with <see cref="radius"/> and <see cref="height"/> along this
            /// object's up axis.
            /// </summary>
            Capsule,

            /// <summary>
            /// PhysicsTrace.OverlapCylinder with <see cref="radius"/> and <see cref="height"/> along this object's up
            /// axis.
            /// </summary>
            Cylinder,
        }

        /// <summary>The shape the query uses.</summary>
        public OverlapShape shape;

        /// <summary>Sphere, capsule and cylinder radius, in metres.</summary>
        [Tooltip("Sphere, capsule and cylinder radius.")]
        public float radius = 0.5f;

        /// <summary>Box half extents in metres, oriented like this object.</summary>
        [Tooltip("Box half extents, oriented like this object.")]
        public Vector3 halfExtents = new(0.5f, 0.5f, 0.5f);

        /// <summary>
        /// Distance between the two sphere centers of a capsule, or the full height of a cylinder, in metres.
        /// </summary>
        [Tooltip("Distance between the two sphere centers of a capsule, or the full height of a cylinder, along this object's up axis.")]
        public float height = 1f;

        /// <summary>Tint given to the objects the query found.</summary>
        public Color foundColor = new(1f, 0.85f, 0.2f);

        private readonly PhysicsShape[] _colliders = new PhysicsShape[32];
        private readonly TraceResult[] _traces = new TraceResult[32];
        private readonly Dictionary<ExampleTint, Color> _tinted = new();

        protected override void RunQuery()
        {
            Vector3 center = transform.position;
            Quaternion rotation = transform.rotation;

            switch (shape)
            {
                case OverlapShape.Sphere:
                    AddColliders(JoltPhysics.OverlapSphereNonAlloc(center, radius, _colliders));
                    break;
                case OverlapShape.Box:
                    AddColliders(JoltPhysics.OverlapBoxNonAlloc(center, halfExtents, _colliders, rotation));
                    break;
                case OverlapShape.Capsule:
                    Vector3 halfAxis = transform.up * (height * 0.5f);
                    AddColliders(JoltPhysics.OverlapCapsuleNonAlloc(center - halfAxis, center + halfAxis, radius, _colliders));
                    break;
                default:
                    int count = PhysicsTrace.OverlapCylinder(center, height * 0.5f, radius, rotation).RunAll(_traces);
                    for (int i = 0; i < count; i++)
                        hits.Add(_traces[i].GameObject);
                    break;
            }

            Result = $"{hits.Count} colliders";
            Highlight();
        }

        private void AddColliders(int count)
        {
            for (int i = 0; i < count; i++)
                hits.Add(_colliders[i].gameObject);
        }

        // Restores the colors of last step's finds, then tints this step's.
        private void Highlight()
        {
            foreach (KeyValuePair<ExampleTint, Color> entry in _tinted)
                if (entry.Key)
                {
                    entry.Key.color = entry.Value;
                    entry.Key.Apply();
                }
            _tinted.Clear();

            foreach (GameObject hit in hits)
            {
                if (!hit || !hit.TryGetComponent(out ExampleTint tint) || _tinted.ContainsKey(tint))
                    continue;

                _tinted.Add(tint, tint.color);
                tint.color = foundColor;
                tint.Apply();
            }
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = foundColor;
            Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
            switch (shape)
            {
                case OverlapShape.Sphere:
                    Gizmos.DrawWireSphere(Vector3.zero, radius);
                    break;
                case OverlapShape.Box:
                    Gizmos.DrawWireCube(Vector3.zero, halfExtents * 2f);
                    break;
                default:
                    float half = shape == OverlapShape.Capsule ? height * 0.5f : height * 0.5f - radius;
                    Gizmos.DrawWireSphere(Vector3.up * half, radius);
                    Gizmos.DrawWireSphere(Vector3.down * half, radius);
                    break;
            }
        }
    }
}
