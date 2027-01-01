namespace Jolt.Physics
{
    public partial class PhysicsSystem
    {
        /// <summary>
        /// Removes a body from the world and destroys it. The body must have been added. Use it for bodies you created
        /// through the body interface, not for bodies owned by a <see cref="PhysicsBody"/> component.
        /// </summary>
        public void RemoveAndDestroyBody(BodyID bodyID)
        {
            _bodyInterface.RemoveBody(bodyID);
            _bodyInterface.DestroyBody(bodyID);
        }

        /// <summary>Wakes a sleeping body, like <c>Rigidbody.WakeUp</c>.</summary>
        public void ActivateBody(BodyID bodyID)
            => _bodyInterface.ActivateBody(bodyID);

        /// <summary>Puts a body to sleep, like <c>Rigidbody.Sleep</c>.</summary>
        public void DeactivateBody(BodyID bodyID)
            => _bodyInterface.DeactivateBody(bodyID);
    }
}
