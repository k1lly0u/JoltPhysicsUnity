using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Inspector for <see cref="SpherePhysicsShape"/>. Draws the sphere in the scene view with a handle for its radius.
    /// </summary>
    [CustomEditor(typeof(SpherePhysicsShape))]
    [CanEditMultipleObjects]
    public class SphereShapeEditor : PhysicsShapeEditor
    {
        private static readonly Color WireColor = new(0.20f, 0.85f, 1.0f, 1.0f);

        private SerializedProperty _radius;

        protected override void OnEnable()
        {
            base.OnEnable();
            _radius = serializedObject.FindProperty("radius");
        }

        protected override void DrawSceneOverlay()
        {
            base.DrawSceneOverlay();

            if (targets.Length != 1 || target is not SpherePhysicsShape shape) return;

            // Runtime frame with the uniform scale Jolt applies to a sphere, so the wire and the
            // handle show the real radius and the handle edits the local one.
            Matrix4x4 frame = JoltShapeTransform.GetEffectiveDrawMatrix(shape);
            Matrix4x4 ltw = JoltShapeTransform.GetShapeDrawMatrix(shape, frame);

            if (JoltShapeTransform.ShouldDrawOwnWireframe(shape))
                JoltShapeRenderer.DrawWireframe(shape, frame, WireColor);

            EditorGUI.BeginChangeCheck();
            float newRadius = JoltShapeHandles.SphereRadius(ltw, _radius.floatValue);

            if (!EditorGUI.EndChangeCheck()) return;

            Undo.RecordObject(shape, "Resize Sphere Shape");
            _radius.floatValue = newRadius;
            serializedObject.ApplyModifiedProperties();
        }
    }
}
