using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Inspector for the compound shapes. Draws every child shape the compound gathers in the scene view, each at its
    /// place in the compound.
    /// </summary>
    [CustomEditor(typeof(CompoundPhysicsShape), editorForChildClasses: true)]
    [CanEditMultipleObjects]
    public class CompoundShapeEditor : PhysicsShapeEditor
    {
        private static readonly Color WireColor = new(0.20f, 0.85f, 1.0f, 1.0f);

        protected override void DrawSceneOverlay()
        {
            base.DrawSceneOverlay();

            if (targets.Length != 1 || target is not CompoundPhysicsShape compound) return;

            // When a decorator sibling wraps the compound, that decorator's editor draws it.
            if (!JoltShapeTransform.ShouldDrawOwnWireframe(compound)) return;

            // The children the runtime gathers, each at its transform relative to the compound, in the frame
            // where the compound's user, usually a body, places it.
            JoltShapeRenderer.DrawWireframe(compound, JoltShapeTransform.GetEffectiveDrawMatrix(compound), WireColor);
        }
    }
}
