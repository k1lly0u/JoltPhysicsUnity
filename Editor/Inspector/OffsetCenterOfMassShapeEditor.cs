using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Inspector for <see cref="OffsetCenterOfMassPhysicsShape"/>. Draws the wrapped shape and the moved center of
    /// mass, with a handle to move it.
    /// </summary>
    [CustomEditor(typeof(OffsetCenterOfMassPhysicsShape))]
    [CanEditMultipleObjects]
    public class OffsetCenterOfMassShapeEditor : PhysicsShapeEditor
    {
        private static readonly Color WireColor = new(0.20f, 0.85f, 1.0f, 1.0f);
        // Its own color for the center of mass marker, so it stands out from the inner shape wireframe.
        private static readonly Color ComColor = new(1.0f, 0.65f, 0.0f, 1.0f);

        private SerializedProperty _offset;

        protected override void OnEnable()
        {
            base.OnEnable();
            _offset = serializedObject.FindProperty("offset");
        }

        protected override void DrawSceneOverlay()
        {
            base.DrawSceneOverlay();

            if (targets.Length != 1 || target is not OffsetCenterOfMassPhysicsShape shape) return;

            Matrix4x4 ltw = JoltShapeTransform.GetEffectiveDrawMatrix(shape);
            Quaternion handleRot = JoltShapeTransform.GetEffectiveDrawRotation(shape);

            // The offset doesn't change geometry, so the inner shape is drawn as is. When an outer decorator
            // wraps this one, that decorator's editor draws the inner shape instead.
            if (JoltShapeTransform.ShouldDrawOwnWireframe(shape) && shape.InnerShape)
                JoltShapeRenderer.DrawWireframe(shape.InnerShape, ltw, WireColor);

            // A small marker at the center of mass, with a line back to the origin.
            Vector3 worldOrigin = ltw.MultiplyPoint3x4(Vector3.zero);
            Vector3 worldCom = ltw.MultiplyPoint3x4(shape.Offset);
            JoltSceneDraw.Line(worldOrigin, worldCom, ComColor);
            float markerSize = HandleUtility.GetHandleSize(worldCom) * 0.1f;
            JoltSceneDraw.WireSphere(worldCom, markerSize, ComColor);

            EditorGUI.BeginChangeCheck();
            Vector3 newWorld = Handles.PositionHandle(worldCom, handleRot);

            if (!EditorGUI.EndChangeCheck()) return;

            Undo.RecordObject(shape, "Move Center Of Mass");
            _offset.vector3Value = ltw.inverse.MultiplyPoint3x4(newWorld);
            serializedObject.ApplyModifiedProperties();
        }
    }
}
