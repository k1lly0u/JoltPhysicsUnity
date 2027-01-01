using System.Collections.Generic;
using UnityEngine;

namespace Jolt.Physics.Examples.Constraints
{
    /// <summary>
    /// Moves the center of mass of jointed bodies back and forth every <see cref="period"/> steps, like Jolt's
    /// "Constraint vs Center Of Mass Change" test. The joints must stay attached at the same points on the bodies.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Constraints/Center Of Mass Shifter")]
    public class CenterOfMassShifter : MonoBehaviour
    {
        /// <summary>The bodies whose center of mass is moved.</summary>
        public List<RigidPhysicsBody> bodies = new();

        /// <summary>Center of mass while shifted, local to the body.</summary>
        [Tooltip("Center of mass while shifted, relative to the body.")]
        public Vector3 offset = new(0f, -0.4f, 0f);

        /// <summary>Physics steps between two changes.</summary>
        [Min(1)] public int period = 60;

        /// <summary>Number of times the center of mass was changed.</summary>
        public int Changes { get; private set; }

        private int _steps;
        private bool _shifted;

        private void FixedUpdate()
        {
            if (++_steps % period != 0)
                return;

            _shifted = !_shifted;
            foreach (RigidPhysicsBody body in bodies)
            {
                if (!body || !body.IsValid)
                    continue;

                if (_shifted)
                    body.centerOfMass = offset;
                else
                    body.ResetCenterOfMass();
            }

            Changes++;
        }
    }
}
