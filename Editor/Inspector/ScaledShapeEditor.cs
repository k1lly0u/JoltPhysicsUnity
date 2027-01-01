using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Inspector for <see cref="ScaledPhysicsShape"/>. Draws the wrapped shape with its scale applied in the scene
    /// view.
    /// </summary>
    [CustomEditor(typeof(ScaledPhysicsShape))]
    [CanEditMultipleObjects]
    public class ScaledShapeEditor : PhysicsShapeEditor
    {
        private static readonly Color WireColor = new(0.20f, 0.85f, 1.0f, 1.0f);

        protected override void DrawSceneOverlay()
        {
            base.DrawSceneOverlay();

            if (targets.Length != 1 || target is not ScaledPhysicsShape shape) return;

            if (!shape.InnerShape) return;

            // When an outer decorator wraps this one, the outer editor already draws the inner shape.
            if (!JoltShapeTransform.ShouldDrawOwnWireframe(shape)) return;

            // The frame this shape's user places it in, rotation and scale included, plus the local scale.
            Matrix4x4 ltw = JoltShapeTransform.GetEffectiveDrawMatrix(shape) * Matrix4x4.Scale(shape.LocalScale);
            JoltShapeRenderer.DrawWireframe(shape.InnerShape, ltw, WireColor);
        }
    }
}
