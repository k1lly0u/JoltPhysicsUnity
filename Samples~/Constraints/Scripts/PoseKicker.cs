using UnityEngine;

namespace Jolt.Physics.Examples.Constraints
{
    /// <summary>
    /// Teleports a jointed body once, at <see cref="atStep"/>, by <see cref="rotation"/> around the world space
    /// <see cref="pivot"/>, far from where its joint wants it. This is Jolt's "Constraint Singularity" test. The solver
    /// has to bring the body back from a pose where the joint's error has no clear direction.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Constraints/Pose Kicker")]
    public class PoseKicker : MonoBehaviour
    {
        /// <summary>The body to teleport.</summary>
        public RigidPhysicsBody body;

        /// <summary>World space point the body is turned around.</summary>
        public Vector3 pivot;

        /// <summary>Euler angles in degrees of the turn.</summary>
        public Vector3 rotation = new(0f, 180f, 0f);

        /// <summary>The FixedUpdate, counted from 1, in which the body is teleported.</summary>
        [Min(1)] public int atStep = 1;

        private int _steps;

        private void FixedUpdate()
        {
            if (++_steps != atStep || !body || !body.IsValid)
                return;

            Quaternion q = Quaternion.Euler(rotation);
            Vector3 position = pivot + q * (body.position - pivot);
            body.rotation = q * body.rotation;
            body.position = position;
        }
    }
}
