using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Draws a <see cref="JoltLayerMask"/> like Unity's LayerMask field. It shows a multi-select dropdown of the object
    /// layers in the active configuration, read from <c>Jolt.Configuration</c>, with Nothing and Everything.
    /// </summary>
    [CustomPropertyDrawer(typeof(JoltLayerMask))]
    public class JoltLayerMaskDrawer : PropertyDrawer
    {
        private const string ExcludedBitsField = "m_ExcludedBits";

        // Masks are 32 bits. A configuration does not have more object layers than that.
        private const int MaxLayers = 32;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            SerializedProperty excluded = property.FindPropertyRelative(ExcludedBitsField);
            if (excluded == null)
            {
                EditorGUI.PropertyField(position, property, label, true);
                return;
            }

            string[] names = ObjectLayerDrawer.GetObjectLayerNames();
            if (names.Length > MaxLayers)
                System.Array.Resize(ref names, MaxLayers);

            EditorGUI.BeginProperty(position, label, property);
            EditorGUI.BeginChangeCheck();
            int bits = GetValue(property).value;
            int edited = names.Length == 0
                ? EditorGUI.IntField(position, label, bits) // Without a configuration the raw bits stay editable.
                : EditorGUI.MaskField(position, label, bits, names);

            if (EditorGUI.EndChangeCheck())
                SetValue(property, names.Length == 0 ? edited : FromMaskField(edited, names.Length));

            EditorGUI.EndProperty();
        }

        /// <summary>The mask stored in a serialized <see cref="JoltLayerMask"/> property.</summary>
        public static JoltLayerMask GetValue(SerializedProperty property)
            => (int)~property.FindPropertyRelative(ExcludedBitsField).uintValue;

        /// <summary>Stores <paramref name="mask"/> in a serialized <see cref="JoltLayerMask"/> property.</summary>
        public static void SetValue(SerializedProperty property, JoltLayerMask mask)
            => property.FindPropertyRelative(ExcludedBitsField).uintValue = ~(uint)mask.value;

        /// <summary>
        /// Returns the mask for a MaskField result over <paramref name="layerCount"/> layers. When every listed layer is
        /// selected the result is Everything, which filters nothing. Otherwise bits of layers that do not exist are dropped.
        /// </summary>
        public static JoltLayerMask FromMaskField(int fieldValue, int layerCount)
        {
            int all = layerCount >= MaxLayers ? ~0 : (1 << layerCount) - 1;
            return (fieldValue & all) == all ? JoltLayerMask.Everything : fieldValue & all;
        }
    }
}
