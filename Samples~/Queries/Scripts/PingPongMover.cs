using UnityEngine;

namespace Jolt.Physics.Examples.Queries
{
    /// <summary>Moves a kinematic body back and forth with MovePosition, from its start position to start + travel.</summary>
    [RequireComponent(typeof(RigidPhysicsBody))]
    public class PingPongMover : MonoBehaviour
    {
        /// <summary>Offset in metres from the start position to the far end.</summary>
        public Vector3 travel = new(4f, 0f, 0f);

        /// <summary>Seconds for one way.</summary>
        [Tooltip("Seconds for one way.")]
        public float duration = 2f;

        private RigidPhysicsBody _body;
        private Vector3 _start;
        private float _time;

        private void Start()
        {
            _body = GetComponent<RigidPhysicsBody>();
            _start = transform.position;
        }

        private void FixedUpdate()
        {
            _time += Time.fixedDeltaTime;
            _body.MovePosition(_start + travel * Mathf.PingPong(_time / duration, 1f));
        }
    }
}
