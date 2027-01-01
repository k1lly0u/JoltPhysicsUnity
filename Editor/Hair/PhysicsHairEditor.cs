using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Inspector for <see cref="PhysicsHair"/>. Adds a note on what hair collides with, Rebuild Hair and Teleport
    /// buttons for play mode, and live strand and vertex counts.
    /// </summary>
    [CustomEditor(typeof(PhysicsHair))]
    [CanEditMultipleObjects]
    public sealed class PhysicsHairEditor : JoltEditorBase
    {
        protected override void DrawAdditionalGUI()
        {
            EditorGUILayout.Space(6f);
            EditorGUILayout.HelpBox(
                "Jolt 5.7 hair collides only with Convex Hull shapes (Convex Hull Physics Shape, also inside compounds). " +
                "Boxes, spheres, capsules and meshes are ignored. The simulation runs on the CPU in the physics step.",
                MessageType.Info);

            using (new EditorGUI.DisabledScope(!Application.isPlaying))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent("Rebuild Hair", "Builds the strands and the native hair again from the current settings. Needed after changing the strands, grid or bounds at runtime.")))
                    {
                        foreach (Object t in targets)
                        {
                            if (t is PhysicsHair hair)
                                hair.Rebuild();
                        }
                    }

                    if (GUILayout.Button(new GUIContent("Teleport", "Resets the hair to its modeled pose at the attachment's current pose on the next step.")))
                    {
                        foreach (Object t in targets)
                        {
                            if (t is PhysicsHair hair)
                                hair.Teleport();
                        }
                    }
                }
            }

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("Runtime Stats", EditorStyles.boldLabel);

            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox("Runtime stats appear in play mode. The selected hair's strands are previewed in the Scene view.", MessageType.None);
                return;
            }

            if (targets.Length != 1 || target is not PhysicsHair h)
                return;

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.Toggle("Simulating", h.IsSimulating);
                EditorGUILayout.IntField("Strands", h.StrandCount);
                EditorGUILayout.IntField("Simulated Strands", h.SimulatedStrandCount);
                EditorGUILayout.IntField("Vertices", h.VertexCount);
                EditorGUILayout.IntField("Object Layer", (int)h.EffectiveObjectLayer);
            }
        }
    }

    /// <summary>Draws a <see cref="PhysicsHairGradient"/> on one line with the root value, the tip value and the strand range between them.</summary>
    [CustomPropertyDrawer(typeof(PhysicsHairGradient))]
    public sealed class PhysicsHairGradientDrawer : PropertyDrawer
    {
        private static readonly GUIContent[] Labels = { new("Root"), new("Tip"), new("From"), new("To") };

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);
            Rect content = EditorGUI.PrefixLabel(position, GUIUtility.GetControlID(FocusType.Passive), label);

            SerializedProperty[] fields =
            {
                property.FindPropertyRelative(nameof(PhysicsHairGradient.min)),
                property.FindPropertyRelative(nameof(PhysicsHairGradient.max)),
                property.FindPropertyRelative(nameof(PhysicsHairGradient.minFraction)),
                property.FindPropertyRelative(nameof(PhysicsHairGradient.maxFraction)),
            };

            int indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;
            float labelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 32f;

            float width = content.width / fields.Length;
            for (int i = 0; i < fields.Length; i++)
            {
                Rect cell = new Rect(content.x + i * width, content.y, width - 2f, EditorGUIUtility.singleLineHeight);
                EditorGUI.BeginChangeCheck();
                float value = EditorGUI.FloatField(cell, Labels[i], fields[i].floatValue);

                if (EditorGUI.EndChangeCheck())
                    fields[i].floatValue = i >= 2 ? Mathf.Clamp01(value) : value;
            }

            EditorGUIUtility.labelWidth = labelWidth;
            EditorGUI.indentLevel = indent;
            EditorGUI.EndProperty();
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) => EditorGUIUtility.singleLineHeight;
    }
}
