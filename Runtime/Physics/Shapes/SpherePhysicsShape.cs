using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Sphere collision shape.
    /// </summary>
    [AddComponentMenu("Jolt/Shapes/Sphere Shape")]
    [JoltDocs("class_sphere_shape.html")]
    [JoltSource("Physics/Collision/Shape/SphereShape.h")]
    [JoltWraps("SphereShape", "SphereShapeSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "SpherePhysicsShape.html")]
    public class SpherePhysicsShape : ConvexPhysicsShape
    {
        [SerializeField, Tooltip("Sphere radius in local space.")]
        private float radius = 0.5f;

        /// <summary>Sphere radius in local space.</summary>
        public float Radius => radius;

        protected override Shape CreateShape()
        {
            if (!Material)
                return SphereShape.Create(radius);

            using SphereShapeSettings settings = SphereShapeSettings.Create(radius);
            ApplyMaterial(settings);
            return CheckCreated(settings.CreateShape(out string error), error);
        }
    }
}