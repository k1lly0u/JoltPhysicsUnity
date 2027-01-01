using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Capsule collision shape.
    /// </summary>
    [AddComponentMenu("Jolt/Shapes/Capsule Shape")]
    [JoltDocs("class_capsule_shape.html")]
    [JoltSource("Physics/Collision/Shape/CapsuleShape.h")]
    [JoltWraps("CapsuleShape", "CapsuleShapeSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "CapsulePhysicsShape.html")]
    public class CapsulePhysicsShape : ConvexPhysicsShape
    {
        [SerializeField, Min(0.0001f), Tooltip("Half height of the cylindrical middle section.")]
        private float halfHeightOfCylinder = 0.5f;

        [SerializeField, Min(0.0001f), Tooltip("Radius of the capsule hemispheres and cylinder.")]
        private float radius = 0.25f;

        /// <summary>Half height of the cylindrical middle section. Its full height is twice this.</summary>
        public float HalfHeightOfCylinder => halfHeightOfCylinder;
        /// <summary>Radius of the capsule, shared by the hemispheres and the cylinder.</summary>
        public float Radius => radius;

        protected override Shape CreateShape()
        {
            using CapsuleShapeSettings settings = CapsuleShapeSettings.Create(halfHeightOfCylinder, radius);
            ApplyMaterial(settings);

            CapsuleShape shape = settings.CreateShape(out string error);

            if (shape != null && string.IsNullOrEmpty(error))
                return shape;

            Debug.LogError($"{nameof(CapsulePhysicsShape)} on '{name}' creation failed: {error}");

            shape?.Dispose();
            return null;
        }
    }
}