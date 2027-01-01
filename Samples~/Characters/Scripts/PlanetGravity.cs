using System.Collections.Generic;
using UnityEngine;

namespace Jolt.Physics.Examples.Characters
{
    /// <summary>
    /// Pulls the listed bodies toward this object's position, a planet, every fixed step. The bodies have a gravity
    /// factor of 0, so the world gravity does not act on them. Sleeping bodies are left alone, as in Jolt's sample.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Characters/Planet Gravity")]
    public class PlanetGravity : MonoBehaviour
    {
        /// <summary>Acceleration toward this object in m/s².</summary>
        [Min(0f)] public float gravity = 9.81f;

        /// <summary>The bodies to pull. Give them a gravity factor of 0.</summary>
        public List<RigidPhysicsBody> bodies = new();

        private void FixedUpdate()
        {
            Vector3 center = transform.position;
            foreach (RigidPhysicsBody body in bodies)
            {
                if (!body || !body.IsValid || body.IsSleeping())
                    continue;

                Vector3 toCenter = center - body.position;
                if (toCenter.sqrMagnitude > 1e-6f)
                    body.AddForce(toCenter.normalized * gravity, ForceMode.Acceleration);
            }
        }
    }
}
