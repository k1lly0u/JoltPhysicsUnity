using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Inspector for every shape component. Notes when the Transform scale or a nearby body changes what the runtime
    /// builds, warns about a leftover PhysX Collider, and shows live shape data in play mode.
    /// </summary>
    [CustomEditor(typeof(PhysicsShape), editorForChildClasses: true)]
    [CanEditMultipleObjects]
    public class PhysicsShapeEditor : JoltEditorBase
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            DrawJoltHeader();
            EditorGUILayout.Space(4f);

            // Bodies and compounds honor the Transform's rotation and scale. Only real losses are noted, such
            // as a non-uniform scale on a shape that needs a uniform one, or a nearby body that builds from a
            // different shape.
            if (targets.Length == 1 && target is PhysicsShape shape)
            {
                JoltShapeTransform.DrawInspectorNotices(shape);

                if (shape.GetComponent<Collider>())
                {
                    EditorGUILayout.HelpBox(
                        "This GameObject also has a PhysX Collider, which PhysX simulates separately from Jolt. Remove it, " +
                        "or convert it with Tools > Jolt > Convert Selected GameObjects.",
                        MessageType.Warning);
                }
            }

            DrawDefaultJoltGUI();
            DrawAdditionalGUI();

            serializedObject.ApplyModifiedProperties();
        }

        // Decorators, compounds and empty shapes have no surface of their own.
        protected override bool ShouldHide(SerializedProperty property)
            => property.name == "material" && target is PhysicsShape shape && !shape.SupportsMaterial;

        protected override void DrawAdditionalGUI()
        {
            if (!Application.isPlaying || targets.Length != 1 || target is not PhysicsShape shape)
                return;

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("Runtime Stats", EditorStyles.boldLabel);

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.Toggle("Native Shape Built", shape.HasShape);
                if (shape.HasShape)
                {
                    EditorGUILayout.LabelField("Subtype", shape.GetSubType().ToString());
                    EditorGUILayout.FloatField("Volume", shape.GetVolume());
                    EditorGUILayout.FloatField("Inner Radius", shape.GetInnerRadius());
                    EditorGUILayout.Toggle("Must Be Static", shape.MustBeStatic());
                }
            }
        }
    }
}
