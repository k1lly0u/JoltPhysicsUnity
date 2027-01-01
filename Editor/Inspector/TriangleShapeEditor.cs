using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Inspector for <see cref="TrianglePhysicsShape"/>. Draws the triangle in the scene view with a handle on each
    /// corner.
    /// </summary>
    [CustomEditor(typeof(TrianglePhysicsShape))]
    [CanEditMultipleObjects]
    public class TriangleShapeEditor : PhysicsShapeEditor
    {
        private static readonly Color WireColor = new(0.20f, 0.85f, 1.0f, 1.0f);

        private SerializedProperty _v1;
        private SerializedProperty _v2;
        private SerializedProperty _v3;

        protected override void OnEnable()
        {
            base.OnEnable();
            _v1 = serializedObject.FindProperty("vertex1");
            _v2 = serializedObject.FindProperty("vertex2");
            _v3 = serializedObject.FindProperty("vertex3");
        }

        protected override void DrawSceneOverlay()
        {
            base.DrawSceneOverlay();

            if (targets.Length != 1 || target is not TrianglePhysicsShape shape) return;

            // Runtime frame including rotation and scale. The vertex handles map back to local space.
            Matrix4x4 ltw = JoltShapeTransform.GetShapeDrawMatrix(shape);
            Vector3 v1 = _v1.vector3Value, v2 = _v2.vector3Value, v3 = _v3.vector3Value;

            if (JoltShapeTransform.ShouldDrawOwnWireframe(shape))
            {
                Vector3 w1 = ltw.MultiplyPoint3x4(v1), w2 = ltw.MultiplyPoint3x4(v2), w3 = ltw.MultiplyPoint3x4(v3);
                JoltSceneDraw.Line(w1, w2, WireColor);
                JoltSceneDraw.Line(w2, w3, WireColor);
                JoltSceneDraw.Line(w3, w1, WireColor);
            }

            EditorGUI.BeginChangeCheck();
            Vector3 newV1 = JoltShapeHandles.LocalPoint(ltw, v1);
            Vector3 newV2 = JoltShapeHandles.LocalPoint(ltw, v2);
            Vector3 newV3 = JoltShapeHandles.LocalPoint(ltw, v3);

            if (!EditorGUI.EndChangeCheck()) return;

            Undo.RecordObject(shape, "Edit Triangle Vertices");
            _v1.vector3Value = newV1;
            _v2.vector3Value = newV2;
            _v3.vector3Value = newV3;
            serializedObject.ApplyModifiedProperties();
        }
    }
}
