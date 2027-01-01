using UnityEngine;

namespace Jolt.Physics.Examples.Queries
{
    /// <summary>Sets ContactSettings.CombinedFriction to <see cref="friction"/>, only for contacts between this body and <see cref="other"/>.</summary>
    [RequireComponent(typeof(RigidPhysicsBody))]
    public class PairFriction : ContactModifier
    {
        /// <summary>The body whose contacts with this one get the friction.</summary>
        public PhysicsBody other;

        /// <summary>Combined friction used for those contacts.</summary>
        public float friction;

        private uint _self, _other;

        protected override void Start()
        {
            _self = IdOf(GetComponent<RigidPhysicsBody>());
            _other = IdOf(other);
            base.Start();
        }

        protected override void ModifyContact(uint body1, uint body2, ref ContactSettings settings)
        {
            if ((body1 == _self && body2 == _other) || (body1 == _other && body2 == _self))
                settings.CombinedFriction = friction;
        }
    }
}
