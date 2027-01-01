using Unity.Mathematics;
using UnityEngine;

namespace Jolt.Physics.Examples.SoftBodies
{
    /// <summary>
    /// Pushes a soft body with a gusting force every physics step through <see cref="PhysicsBody.AddForce(in float3)"/>,
    /// which Jolt spreads over the particles. The direction swings around <see cref="direction"/>.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Soft Bodies/Soft Body Wind")]
    [RequireComponent(typeof(SoftPhysicsBody))]
    public class SoftBodyWind : MonoBehaviour
    {
        /// <summary>World space direction the wind blows in on average.</summary>
        public Vector3 direction = Vector3.forward;

        /// <summary>Average force in newtons.</summary>
        [Tooltip("Average force in newtons.")]
        public float force = 300f;

        /// <summary>How much the strength varies, from 0 to 1. 0 keeps it steady.</summary>
        [Range(0f, 1f), Tooltip("How much the strength varies. 0 keeps it steady.")]
        public float gust = 0.5f;

        /// <summary>How far the direction swings around the Y axis, in degrees.</summary>
        [Tooltip("How far the direction swings around the Y axis in degrees.")]
        public float swing = 30f;

        private SoftPhysicsBody _body;
        private float _time;

        private void Awake() => _body = GetComponent<SoftPhysicsBody>();

        private void FixedUpdate()
        {
            if (!_body.IsValid)
                return;

            _time += Time.fixedDeltaTime;
            float strength = force * (1f + gust * Mathf.Sin(_time * 2.3f) * Mathf.Sin(_time * 0.7f));
            Vector3 dir = Quaternion.AngleAxis(swing * Mathf.Sin(_time * 0.4f), Vector3.up) * direction.normalized;
            _body.AddForce((float3)(dir * strength));
            Debug.DrawRay(transform.position + Vector3.up * 2f, dir * (strength / force) * 2f, Color.green);
        }
    }
}
