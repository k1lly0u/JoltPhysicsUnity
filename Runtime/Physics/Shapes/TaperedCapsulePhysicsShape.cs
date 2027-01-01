using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Tapered capsule collision shape.
    /// </summary>
    [AddComponentMenu("Jolt/Shapes/Tapered Capsule Shape")]
    [JoltDocs("class_tapered_shape.html")]
    [JoltSource("Physics/Collision/Shape/TaperedShape.h")]
    [JoltWraps("TaperedShape", "TaperedShapeSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "TaperedCapsulePhysicsShape.html")]
    public class TaperedCapsulePhysicsShape : ConvexPhysicsShape
    {
        [SerializeField, Tooltip("Half height of the tapered cylindrical section.")]
        private float halfHeightOfTaperedCylinder = 0.5f;

        [SerializeField, Tooltip("Radius at the top cap.")]
        private float topRadius = 0.2f;

        [SerializeField, Tooltip("Radius at the bottom cap.")]
        private float bottomRadius = 0.3f;

        /// <summary>Half height of the tapered cylindrical section. Its full height is twice this.</summary>
        public float HalfHeightOfTaperedCylinder => halfHeightOfTaperedCylinder;
        /// <summary>Radius of the top hemisphere cap, on the +Y side.</summary>
        public float TopRadius => topRadius;
        /// <summary>Radius of the bottom hemisphere cap, on the -Y side.</summary>
        public float BottomRadius => bottomRadius;

        protected override Shape CreateShape()
        {
            using TaperedCapsuleShapeSettings settings = TaperedCapsuleShapeSettings.Create(halfHeightOfTaperedCylinder, topRadius, bottomRadius);
            ApplyMaterial(settings);

            TaperedCapsuleShape shape = settings.CreateShape(out string error);

            if (shape != null && string.IsNullOrEmpty(error))
                return shape;

            Debug.LogError($"{nameof(TaperedCapsulePhysicsShape)} on '{name}' creation failed: {error}");

            shape?.Dispose();
            return null;
        }
    }
}