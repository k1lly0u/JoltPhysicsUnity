using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Inspector for <see cref="PlanePhysicsShape"/>. Draws the plane and its normal in the scene view with a rotation
    /// handle that turns the normal.
    /// </summary>
    [CustomEditor(typeof(PlanePhysicsShape))]
    [CanEditMultipleObjects]
    public class PlaneShapeEditor : PhysicsShapeEditor
    {
        private static readonly Color WireColor = new(0.20f, 0.85f, 1.0f, 1.0f);

        private SerializedProperty _normal;
        private SerializedProperty _distance;
        private SerializedProperty _halfExtent;

        protected override void OnEnable()
        {
            base.OnEnable();
            _normal     = serializedObject.FindProperty("normal");
            _distance   = serializedObject.FindProperty("distance");
            _halfExtent = serializedObject.FindProperty("halfExtent");
        }

        protected override void DrawSceneOverlay()
        {
            base.DrawSceneOverlay();

            if (targets.Length != 1 || target is not PlanePhysicsShape shape) return;

            Vector3 normal = _normal.vector3Value;
            float distance = _distance.floatValue;

            // The shared renderer handles the plane equation. It draws in the runtime frame, including rotation
            // and scale.
            Matrix4x4 ltw = JoltShapeTransform.GetShapeDrawMatrix(shape);
            if (JoltShapeTransform.ShouldDrawOwnWireframe(shape))
                JoltShapeRenderer.DrawWireframe(shape, ltw, WireColor);

            // A rotation handle on the plane center rotates the normal.
            Vector3 nNorm = normal.sqrMagnitude > 0f ? normal.normalized : Vector3.up;
            Vector3 planeCenterLocal = -distance * nNorm;
            Vector3 worldCenter = ltw.MultiplyPoint3x4(planeCenterLocal);
            Quaternion currentRot = Quaternion.LookRotation(JoltShapeRenderer.PlaneWorldNormal(ltw, nNorm));

            EditorGUI.BeginChangeCheck();
            Quaternion newRot = Handles.RotationHandle(currentRot, worldCenter);

            if (EditorGUI.EndChangeCheck())
            {
                // Normals transform by the inverse transpose, so going from world to local uses the transpose.
                Vector3 newWorldNormal = newRot * Vector3.forward;
                Vector3 newLocalNormal = ltw.transpose.MultiplyVector(newWorldNormal).normalized;

                Undo.RecordObject(shape, "Rotate Plane Normal");
                _normal.vector3Value = newLocalNormal;
                serializedObject.ApplyModifiedProperties();
            }
        }
    }
}
