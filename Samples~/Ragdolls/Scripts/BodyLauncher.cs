using UnityEngine;

namespace Jolt.Physics.Examples.Ragdolls
{
    /// <summary>
    /// Throws <see cref="body"/> at <see cref="target"/> after <see cref="launchAtStep"/> physics steps, on a
    /// ballistic arc that arrives after <see cref="flightTime"/> seconds. Space throws it again from its start.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Ragdolls/Body Launcher")]
    public class BodyLauncher : MonoBehaviour
    {
        /// <summary>The body to throw.</summary>
        public RigidPhysicsBody body;

        /// <summary>Where the body should land.</summary>
        public Transform target;

        /// <summary>Physics steps to wait before the first throw.</summary>
        [Min(1)] public int launchAtStep = 100;

        /// <summary>Seconds the body takes to reach the target.</summary>
        [Min(0.05f)] public float flightTime = 0.5f;

        private int _step;
        private Vector3 _start;
        private bool _relaunch;

        /// <summary>True once the body was thrown.</summary>
        public bool Launched { get; private set; }

        private void Start()
        {
            if (body)
                _start = body.transform.position;
        }

        private void Update()
        {
            if (ExampleInput.GetKeyDown(KeyCode.Space))
                _relaunch = true;
        }

        private void FixedUpdate()
        {
            if (!body || !body.IsValid || !target)
                return;

            _step++;
            if (_relaunch)
            {
                _relaunch = false;
                body.Teleport(_start, Quaternion.identity);
                Launch();
            }
            else if (_step == launchAtStep)
            {
                Launch();
            }
        }

        private void Launch()
        {
            Vector3 gravity = Jolt.IsInitialized ? (Vector3)Jolt.PhysicsSystem.Gravity : UnityEngine.Physics.gravity;
            float t = flightTime;
            body.angularVelocity = Vector3.zero;
            body.linearVelocity = (target.position - body.position) / t - 0.5f * t * gravity;
            Launched = true;
        }
    }
}
