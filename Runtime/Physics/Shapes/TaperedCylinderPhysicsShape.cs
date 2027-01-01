using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Tapered cylinder collision shape.
    ///
    /// <para><c>TaperedCylinderShapeEditor</c> draws it in the Scene view with <c>JoltSceneDraw</c>. It draws a side
    /// line per segment so the taper reads from any view angle.</para>
    /// </summary>
    [AddComponentMenu("Jolt/Shapes/Tapered Cylinder Shape")]
    [JoltDocs("class_tapered_cylinder_shape.html")]
    [JoltSource("Physics/Collision/Shape/TaperedCylinderShape.h")]
    [JoltWraps("TaperedCylinderShape", "TaperedCylinderShapeSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "TaperedCylinderPhysicsShape.html")]
    public class TaperedCylinderPhysicsShape : ConvexPhysicsShape
    {
        [SerializeField, Tooltip("Half height of the tapered cylinder along local Y.")]
        private float halfHeightOfTaperedCylinder = 0.5f;

        [SerializeField, Tooltip("Radius at the top cap.")]
        private float topRadius = 0.2f;

        [SerializeField, Tooltip("Radius at the bottom cap.")]
        private float bottomRadius = 0.3f;

        [SerializeField, Tooltip("Convex radius used to slightly round sharp edges.")]
        private float convexRadius = 0.05f;

        /// <summary>Half height of the tapered cylinder along local Y. The full height is twice this.</summary>
        public float HalfHeightOfTaperedCylinder => halfHeightOfTaperedCylinder;
        /// <summary>Radius at the top cap, on the +Y side.</summary>
        public float TopRadius => topRadius;
        /// <summary>Radius at the bottom cap, on the -Y side.</summary>
        public float BottomRadius => bottomRadius;
        /// <summary>Convex radius that rounds the cap edges.</summary>
        public float ConvexRadius => convexRadius;

        protected override Shape CreateShape()
        {
            using TaperedCylinderShapeSettings settings = TaperedCylinderShapeSettings.Create(halfHeightOfTaperedCylinder, topRadius, bottomRadius, convexRadius);
            ApplyMaterial(settings);

            TaperedCylinderShape shape = settings.CreateShape(out string error);

            if (shape != null && string.IsNullOrEmpty(error))
                return shape;

            Debug.LogError($"{nameof(TaperedCylinderPhysicsShape)} on '{name}' creation failed: {error}");

            shape?.Dispose();
            return null;
        }
    }
}