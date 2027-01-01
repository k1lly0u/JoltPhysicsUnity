using UnityEngine;

namespace Jolt.Physics.Examples.Queries
{
    /// <summary>
    /// Makes this body's surface move along its forward axis through ContactSettings.RelativeLinearSurfaceVelocity.
    /// Everything resting on it is carried along by friction, although the body itself never moves.
    /// </summary>
    [RequireComponent(typeof(RigidPhysicsBody))]
    public class ConveyorBelt : ContactModifier
    {
        /// <summary>Surface speed along this object's forward axis, in metres per second. Read once in Start.</summary>
        public float speed = 1.5f;

        private uint _belt;
        private Vector3 _velocity;

        protected override void Start()
        {
            _belt = IdOf(GetComponent<RigidPhysicsBody>());
            _velocity = transform.forward * speed;
            base.Start();
        }

        protected override void ModifyContact(uint body1, uint body2, ref ContactSettings settings)
        {
            // Jolt wants the surface velocity of body 2 relative to body 1.
            if (body1 == _belt)
                settings.RelativeLinearSurfaceVelocity = -_velocity;
            else if (body2 == _belt)
                settings.RelativeLinearSurfaceVelocity = _velocity;
        }
    }
}
