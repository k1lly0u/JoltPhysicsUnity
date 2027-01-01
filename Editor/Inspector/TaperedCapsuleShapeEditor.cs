using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Inspector for <see cref="TaperedCapsulePhysicsShape"/>. Draws the shape in the scene view with handles for its
    /// two radii and half height.
    /// </summary>
    [CustomEditor(typeof(TaperedCapsulePhysicsShape))]
    [CanEditMultipleObjects]
    public class TaperedCapsuleShapeEditor : PhysicsShapeEditor
    {
        private static readonly Color WireColor = new(0.20f, 0.85f, 1.0f, 1.0f);
        private const int Segments = 24;

        private SerializedProperty _halfHeight;
        private SerializedProperty _topRadius;
        private SerializedProperty _bottomRadius;

        protected override void OnEnable()
        {
            base.OnEnable();
            _halfHeight   = serializedObject.FindProperty("halfHeightOfTaperedCylinder");
            _topRadius    = serializedObject.FindProperty("topRadius");
            _bottomRadius = serializedObject.FindProperty("bottomRadius");
        }

        protected override void DrawSceneOverlay()
        {
            base.DrawSceneOverlay();

            if (targets.Length != 1 || target is not TaperedCapsulePhysicsShape shape) return;

            // Runtime frame with the scale Jolt applies, X for the radii and signed Y for the height.
            Matrix4x4 ltw = JoltShapeTransform.GetShapeDrawMatrix(shape);
            float halfH = _halfHeight.floatValue;
            float topR = _topRadius.floatValue;
            float botR = _bottomRadius.floatValue;

            // Two spheres joined by a tapered cylinder, which approximates the tangent cone.
            if (JoltShapeTransform.ShouldDrawOwnWireframe(shape))
                JoltShapeRenderer.WireTaperedCapsule(ltw, topR, botR, halfH, WireColor, Segments);

            EditorGUI.BeginChangeCheck();
            float newTopR = JoltShapeHandles.RadiusOnAxis(ltw, new Vector3(0, halfH, 0), Vector3.right, topR);
            float newBotR = JoltShapeHandles.RadiusOnAxis(ltw, new Vector3(0, -halfH, 0), Vector3.right, botR);
            float newHalfH = JoltShapeHandles.HalfHeightOnAxis(ltw, Vector3.up, halfH);

            if (!EditorGUI.EndChangeCheck()) return;

            Undo.RecordObject(shape, "Edit Tapered Capsule");
            _topRadius.floatValue = newTopR;
            _bottomRadius.floatValue = newBotR;
            _halfHeight.floatValue = newHalfH;
            serializedObject.ApplyModifiedProperties();
        }
    }
}
