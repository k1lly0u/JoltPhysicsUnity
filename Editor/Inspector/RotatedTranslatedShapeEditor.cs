using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Inspector for <see cref="RotatedTranslatedPhysicsShape"/>. Draws the wrapped shape at its offset with position
    /// and rotation handles.
    /// </summary>
    [CustomEditor(typeof(RotatedTranslatedPhysicsShape))]
    [CanEditMultipleObjects]
    public class RotatedTranslatedShapeEditor : PhysicsShapeEditor
    {
        private static readonly Color WireColor = new(0.20f, 0.85f, 1.0f, 1.0f);

        private SerializedProperty _localPosition;
        private SerializedProperty _localRotation;

        protected override void OnEnable()
        {
            base.OnEnable();
            _localPosition = serializedObject.FindProperty("localPosition");
            _localRotation = serializedObject.FindProperty("localRotation");
        }

        protected override void DrawSceneOverlay()
        {
            base.DrawSceneOverlay();

            if (targets.Length != 1 || target is not RotatedTranslatedPhysicsShape shape) return;

            if (!shape.InnerShape) return;

            // The decorator's frame is where its user places it. That can be a body's position, rotation and
            // scale, a compound child's relative transform or an outer decorator's offset. LocalPosition and
            // LocalRotation are applied on top.
            Matrix4x4 baseLtw = JoltShapeTransform.GetEffectiveDrawMatrix(shape);
            Quaternion baseRot = JoltShapeTransform.GetEffectiveDrawRotation(shape);

            if (JoltShapeTransform.ShouldDrawOwnWireframe(shape))
            {
                Matrix4x4 ltw = baseLtw * Matrix4x4.TRS(shape.LocalPosition, shape.LocalRotation, Vector3.one);
                JoltShapeRenderer.DrawWireframe(shape.InnerShape, ltw, WireColor);
            }

            // Position and rotation handles on the decorator's offset frame.
            Vector3 worldPos = baseLtw.MultiplyPoint3x4(shape.LocalPosition);
            Quaternion worldRot = baseRot * shape.LocalRotation;

            EditorGUI.BeginChangeCheck();
            Vector3 newWorldPos = Handles.PositionHandle(worldPos, worldRot);
            Quaternion newWorldRot = Handles.RotationHandle(worldRot, newWorldPos);

            if (!EditorGUI.EndChangeCheck()) return;

            Undo.RecordObject(shape, "Edit Rotated/Translated Shape");
            _localPosition.vector3Value = baseLtw.inverse.MultiplyPoint3x4(newWorldPos);
            _localRotation.quaternionValue = Quaternion.Inverse(baseRot) * newWorldRot;
            serializedObject.ApplyModifiedProperties();
        }
    }
}
