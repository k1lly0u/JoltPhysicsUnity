using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Inspector for <see cref="CapsulePhysicsShape"/>. Draws the capsule in the scene view with handles for its radius
    /// and height.
    /// </summary>
    [CustomEditor(typeof(CapsulePhysicsShape))]
    [CanEditMultipleObjects]
    public class CapsuleShapeEditor : PhysicsShapeEditor
    {
        private static readonly Color WireColor = new(0.20f, 0.85f, 1.0f, 1.0f);
        private const int Segments = 24;

        private SerializedProperty _halfHeight;
        private SerializedProperty _radius;

        protected override void OnEnable()
        {
            base.OnEnable();
            _halfHeight = serializedObject.FindProperty("halfHeightOfCylinder");
            _radius     = serializedObject.FindProperty("radius");
        }

        protected override void DrawSceneOverlay()
        {
            base.DrawSceneOverlay();

            if (targets.Length != 1 || target is not CapsulePhysicsShape shape) return;

            // Runtime frame with the uniform scale Jolt applies to a capsule.
            Matrix4x4 ltw = JoltShapeTransform.GetShapeDrawMatrix(shape);

            if (JoltShapeTransform.ShouldDrawOwnWireframe(shape))
                JoltSceneDraw.WireCapsule(ltw, _radius.floatValue, _halfHeight.floatValue, WireColor, Segments);

            EditorGUI.BeginChangeCheck();
            (float newRadius, float newHalfHeight) = JoltShapeHandles.Capsule(ltw, _radius.floatValue, _halfHeight.floatValue);

            if (!EditorGUI.EndChangeCheck()) return;

            Undo.RecordObject(shape, "Resize Capsule Shape");
            _radius.floatValue = newRadius;
            _halfHeight.floatValue = newHalfHeight;
            serializedObject.ApplyModifiedProperties();
        }
    }
}
