using UnityEngine;

namespace Jolt.Physics.Examples.SoftBodies
{
    /// <summary>Gives this rigid body a start velocity, such as a fast projectile.</summary>
    [AddComponentMenu("Jolt/Examples/Soft Bodies/Initial Velocity")]
    [RequireComponent(typeof(RigidPhysicsBody))]
    public class InitialVelocity : MonoBehaviour
    {
        /// <summary>World space velocity in metres per second given to the body in Start.</summary>
        public Vector3 velocity;

        private void Start()
        {
            RigidPhysicsBody body = GetComponent<RigidPhysicsBody>();
            if (body.IsValid)
                body.linearVelocity = velocity;
        }
    }
}
