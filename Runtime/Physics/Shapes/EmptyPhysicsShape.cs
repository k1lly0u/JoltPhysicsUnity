using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Shape with no collision geometry. Use it as a placeholder in a compound when a child should count
    /// toward the mass and center of mass without colliding, or to give a body a well-defined mass
    /// distribution without any contact surface.
    /// </summary>
    [AddComponentMenu("Jolt/Shapes/Empty Shape")]
    [JoltDocs("class_empty_shape.html")]
    [JoltSource("Physics/Collision/Shape/EmptyShape.h")]
    [JoltWraps("EmptyShape", "EmptyShapeSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "EmptyPhysicsShape.html")]
    public class EmptyPhysicsShape : PhysicsShape
    {
        [SerializeField, Tooltip("Local-space center of mass for this empty shape.")]
        private Vector3 centerOfMass = Vector3.zero;

        /// <summary>Local-space center of mass.</summary>
        public Vector3 CenterOfMass => centerOfMass;

        protected override Shape CreateShape()
        {
            return EmptyShape.Create(centerOfMass);
        }
    }
}
