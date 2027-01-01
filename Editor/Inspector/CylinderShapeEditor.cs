using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Inspector for <see cref="CylinderPhysicsShape"/>. Draws the cylinder in the scene view with handles for its
    /// radius and half height.
    /// </summary>
    [CustomEditor(typeof(CylinderPhysicsShape))]
    [CanEditMultipleObjects]
    public class CylinderShapeEditor : PhysicsShapeEditor
    {
        private static readonly Color WireColor = new(0.20f, 0.85f, 1.0f, 1.0f);
        private const int Segments = 24;

        private SerializedProperty _halfHeight;
        private SerializedProperty _radius;

        protected override void OnEnable()
        {
            base.OnEnable();
            _halfHeight = serializedObject.FindProperty("halfHeight");
            _radius     = serializedObject.FindProperty("radius");
        }

        protected override void DrawSceneOverlay()
        {
            base.DrawSceneOverlay();

            if (targets.Length != 1 || target is not CylinderPhysicsShape shape) return;

            // Runtime frame with the scale Jolt applies to a cylinder, X for the radius and Y for the height.
            Matrix4x4 ltw = JoltShapeTransform.GetShapeDrawMatrix(shape);
            float halfH = _halfHeight.floatValue;
            float r = _radius.floatValue;

            if (JoltShapeTransform.ShouldDrawOwnWireframe(shape))
                JoltSceneDraw.WireCylinder(ltw, r, halfH, WireColor, Segments);

            EditorGUI.BeginChangeCheck();
            float newRadius = JoltShapeHandles.RadiusOnAxis(ltw, Vector3.zero, Vector3.right, r);
            float newHalfH = JoltShapeHandles.HalfHeightOnAxis(ltw, Vector3.up, halfH);

            if (!EditorGUI.EndChangeCheck()) return;

            Undo.RecordObject(shape, "Resize Cylinder Shape");
            _radius.floatValue = newRadius;
            _halfHeight.floatValue = newHalfH;
            serializedObject.ApplyModifiedProperties();
        }
    }
}
