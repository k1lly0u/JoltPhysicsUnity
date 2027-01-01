using UnityEngine;

namespace Jolt.Physics.Examples.Queries
{
    /// <summary>
    /// Sweeps a sphere, box or capsule along this object's forward axis with JoltPhysics.SphereCast, BoxCast or
    /// CapsuleCast, which take the same parameters as Unity's, and moves the marker to where the shape stopped.
    /// </summary>
    public class ShapeCastExample : QueryExample
    {
        /// <summary>The shape the cast sweeps.</summary>
        public enum CastShape
        {
            /// <summary>JoltPhysics.SphereCast with <see cref="radius"/>.</summary>
            Sphere,

            /// <summary>JoltPhysics.BoxCast with <see cref="halfExtents"/>, turned like this object.</summary>
            Box,

            /// <summary>JoltPhysics.CapsuleCast with <see cref="radius"/> and <see cref="capsuleLength"/>.</summary>
            Capsule,
        }

        /// <summary>The shape to sweep.</summary>
        public CastShape shape;

        /// <summary>How far the shape is swept, in metres.</summary>
        public float maxDistance = 10f;

        /// <summary>Sphere and capsule radius, in metres.</summary>
        [Tooltip("Sphere and capsule radius.")]
        public float radius = 0.5f;

        /// <summary>Box half extents in metres, oriented like this object.</summary>
        [Tooltip("Box half extents, oriented like this object.")]
        public Vector3 halfExtents = new(0.5f, 0.5f, 0.5f);

        /// <summary>
        /// Distance between the two sphere centers of the capsule in metres, along this object's right axis.
        /// </summary>
        [Tooltip("Distance between the two sphere centers of the capsule, along this object's right axis.")]
        public float capsuleLength = 1f;

        protected override void RunQuery()
        {
            Vector3 origin = transform.position;
            Vector3 direction = transform.forward;

            JoltRaycastHit hit;
            bool didHit;
            switch (shape)
            {
                case CastShape.Sphere:
                    didHit = JoltPhysics.SphereCast(origin, radius, direction, out hit, maxDistance);
                    break;
                case CastShape.Box:
                    didHit = JoltPhysics.BoxCast(origin, halfExtents, direction, out hit, transform.rotation, maxDistance);
                    break;
                default:
                    Vector3 halfAxis = transform.right * (capsuleLength * 0.5f);
                    didHit = JoltPhysics.CapsuleCast(origin - halfAxis, origin + halfAxis, radius, direction, out hit, maxDistance);
                    break;
            }

            // hit.distance is how far the shape's center travelled before it touched something.
            Vector3 stop = origin + direction * (didHit ? hit.distance : maxDistance);
            ShowBeam(origin, stop);
            ShowMarker(stop);

            if (didHit)
            {
                hits.Add(hit.gameObject);
                Result = $"{NameOf(hit.gameObject)} after {hit.distance:0.00} m";
            }
            else
            {
                Result = "no hit";
            }
        }
    }
}
