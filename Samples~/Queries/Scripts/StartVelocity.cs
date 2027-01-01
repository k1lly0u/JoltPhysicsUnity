using UnityEngine;

namespace Jolt.Physics.Examples.Queries
{
    /// <summary>Gives the body a velocity when the scene starts.</summary>
    [RequireComponent(typeof(RigidPhysicsBody))]
    public class StartVelocity : MonoBehaviour
    {
        /// <summary>World space velocity in metres per second given to the body in Start.</summary>
        public Vector3 velocity;

        private void Start() => GetComponent<RigidPhysicsBody>().velocity = velocity;
    }
}
