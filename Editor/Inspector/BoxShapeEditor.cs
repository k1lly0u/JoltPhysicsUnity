using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Inspector for <see cref="BoxPhysicsShape"/>. Draws the box in the scene view with handles that edit its half
    /// extents.
    /// </summary>
    [CustomEditor(typeof(BoxPhysicsShape))]
    [CanEditMultipleObjects]
    public class BoxShapeEditor : PhysicsShapeEditor
    {
        private static readonly Color WireColor = new(0.20f, 0.85f, 1.0f, 1.0f);

        private SerializedProperty _halfExtent;

        protected override void OnEnable()
        {
            base.OnEnable();
            _halfExtent = serializedObject.FindProperty("halfExtent");
        }

        protected override void DrawSceneOverlay()
        {
            base.DrawSceneOverlay();

            if (targets.Length != 1 || target is not BoxPhysicsShape shape) return;

            // Runtime frame including rotation and scale. The handle works in it, so it edits local half extents.
            Matrix4x4 ltw = JoltShapeTransform.GetShapeDrawMatrix(shape);

            // A decorator sibling's editor already draws the wrapped shape at the offset, so only the
            // handles run here then.
            if (JoltShapeTransform.ShouldDrawOwnWireframe(shape))
                JoltSceneDraw.WireBox(ltw, _halfExtent.vector3Value, WireColor);

            EditorGUI.BeginChangeCheck();
            Vector3 newHalfExtents = JoltShapeHandles.BoxHalfExtents(ltw, _halfExtent.vector3Value);

            if (!EditorGUI.EndChangeCheck()) return;

            Undo.RecordObject(shape, "Resize Box Shape");
            _halfExtent.vector3Value = newHalfExtents;
            serializedObject.ApplyModifiedProperties();
        }
    }
}
