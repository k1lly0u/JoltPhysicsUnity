using UnityEngine;

namespace Jolt.Physics.Examples.Queries
{
    /// <summary>
    /// A box of water whose surface is at this object's position. Every physics step it finds the dynamic bodies in
    /// the water with an overlap query and applies Jolt's buoyancy and drag to them with PhysicsBody.ApplyBuoyancyImpulse.
    /// A <see cref="Buoyancy"/> component on a body overrides <see cref="buoyancy"/>.
    /// </summary>
    public class WaterVolume : MonoBehaviour
    {
        /// <summary>Width, depth and length of the water in metres. The surface is at this object's position.</summary>
        [Tooltip("Width, depth and length of the water. The surface is at this object's position.")]
        public Vector3 size = new(10f, 2f, 10f);

        /// <summary>1 is neutral, above 1 floats and below 1 sinks.</summary>
        [Tooltip("1 is neutral, above 1 floats and below 1 sinks.")]
        public float buoyancy = 1.5f;

        /// <summary>Drag on the linear velocity of the submerged part of a body.</summary>
        public float linearDrag = 0.5f;

        /// <summary>Drag on the angular velocity of the submerged part of a body.</summary>
        public float angularDrag = 0.05f;

        /// <summary>
        /// Velocity of the water in metres per second, such as a river current. Drag pulls floating bodies along with
        /// it.
        /// </summary>
        [Tooltip("Velocity of the water, such as a river current. Drag pulls floating bodies along with it.")]
        public Vector3 current;

        private readonly PhysicsBody[] _bodies = new PhysicsBody[64];

        private void FixedUpdate()
        {
            if (!Jolt.IsInitialized)
                return;

            Vector3 surface = transform.position;
            Vector3 halfExtents = size * 0.5f;
            Vector3 center = surface - Vector3.up * halfExtents.y;
            Vector3 gravity = Jolt.PhysicsSystem.Gravity;

            // The PhysicsBody[] overload lists each body once, so a compound body gets one impulse. Walls and the pool
            // floor have no body and are not listed.
            int count = JoltPhysics.OverlapBoxNonAlloc(center, halfExtents, _bodies);
            for (int i = 0; i < count; i++)
            {
                if (_bodies[i] is not RigidPhysicsBody body || body.MotionType != MotionType.Dynamic)
                    continue;

                float factor = body.TryGetComponent(out Buoyancy custom) ? custom.factor : buoyancy;
                body.ApplyBuoyancyImpulse(JoltMath.ToRVec3(surface), Vector3.up, factor, linearDrag, angularDrag,
                    current, gravity, Time.fixedDeltaTime);
            }
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.2f, 0.5f, 1f);
            Gizmos.DrawWireCube(transform.position - Vector3.up * (size.y * 0.5f), size);
        }
    }
}
