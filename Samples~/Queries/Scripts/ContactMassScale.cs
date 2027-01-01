using UnityEngine;

namespace Jolt.Physics.Examples.Queries
{
    /// <summary>
    /// In contacts with <see cref="other"/>, scales this body's inverse mass and inertia through
    /// ContactSettings.InvMassScale. 0.1 makes it act ten times heavier and 0 makes it immovable for that contact.
    /// </summary>
    [RequireComponent(typeof(RigidPhysicsBody))]
    public class ContactMassScale : ContactModifier
    {
        /// <summary>The body whose contacts with this one are changed.</summary>
        public PhysicsBody other;

        /// <summary>
        /// Scale for this body's inverse mass and inertia in those contacts. 0.1 acts ten times heavier and 0 is
        /// immovable.
        /// </summary>
        public float inverseMassScale = 0.1f;

        private uint _self, _other;

        protected override void Start()
        {
            _self = IdOf(GetComponent<RigidPhysicsBody>());
            _other = IdOf(other);
            base.Start();
        }

        protected override void ModifyContact(uint body1, uint body2, ref ContactSettings settings)
        {
            if (body1 == _self && body2 == _other)
            {
                settings.InvMassScale1 = inverseMassScale;
                settings.InvInertiaScale1 = inverseMassScale;
            }
            else if (body1 == _other && body2 == _self)
            {
                settings.InvMassScale2 = inverseMassScale;
                settings.InvInertiaScale2 = inverseMassScale;
            }
        }
    }
}
