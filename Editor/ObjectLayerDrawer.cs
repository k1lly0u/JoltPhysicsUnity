using System;
using Jolt.Physics.Configuration;
using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Property drawer for fields marked with <see cref="ObjectLayerAttribute"/>.
    /// Shows the field as a dropdown of the object layers defined in the active <see cref="JoltConfiguration"/>,
    /// read from <c>Jolt.Configuration</c>. The selected layer's index is stored as the field's integer value.
    /// </summary>
    [CustomPropertyDrawer(typeof(ObjectLayerAttribute))]
    public class ObjectLayerDrawer : PropertyDrawer
    {
        // Resolving JoltConfiguration walks Resources and the AssetDatabase, so the layer names
        // are cached for a short time rather than fetched again on every repaint.
        private const double CacheLifetime = 0.5;
        private static string[] _cachedNames;
        private static double _cacheTime = double.NegativeInfinity;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            // [ObjectLayer] is meant for integer fields such as ushort, int or uint.
            // Anything else falls back to the default drawer.
            if (property.propertyType != SerializedPropertyType.Integer)
            {
                EditorGUI.PropertyField(position, property, label);
                return;
            }

            string[] layerNames = GetObjectLayerNames();
            if (layerNames.Length == 0)
            {
                // There is no JoltConfiguration or it has no object layers. Keep the raw value editable.
                EditorGUI.PropertyField(position, property, label);
                return;
            }

            int value = property.intValue;
            bool inRange = value >= 0 && value < layerNames.Length;

            // When the stored value points at a layer that no longer exists because a layer was removed or
            // reordered, an extra entry is added at the end. The user then sees the stale value instead of
            // it silently snapping to layer 0.
            GUIContent[] options = new GUIContent[inRange ? layerNames.Length : layerNames.Length + 1];
            for (int i = 0; i < layerNames.Length; i++)
                options[i] = new GUIContent(layerNames[i]);

            int displayIndex;
            if (inRange)
            {
                displayIndex = value;
            }
            else
            {
                options[layerNames.Length] = new GUIContent($"— missing layer {value} —");
                displayIndex = layerNames.Length;
            }

            EditorGUI.BeginProperty(position, label, property);

            EditorGUI.BeginChangeCheck();
            int selected = EditorGUI.Popup(position, label, displayIndex, options);

            // Only a real layer is written back. Picking the extra "missing layer" entry does nothing.
            if (EditorGUI.EndChangeCheck() && selected < layerNames.Length)
                property.intValue = selected;

            EditorGUI.EndProperty();
        }

        /// <summary>
        /// Names of the active configuration's object layers, each prefixed with its index, for a popup. Cached briefly
        /// so the inspector does not rebuild the list every repaint.
        /// </summary>
        internal static string[] GetObjectLayerNames()
        {
            double now = EditorApplication.timeSinceStartup;
            if (_cachedNames != null && now - _cacheTime < CacheLifetime)
                return _cachedNames;

            _cacheTime = now;
            _cachedNames = FetchObjectLayerNames();
            return _cachedNames;
        }

        private static string[] FetchObjectLayerNames()
        {
            JoltConfiguration config = Jolt.Configuration;
            PhysicsObjectLayer[] layers = config ? config.PhysicsLayers?.objectLayers : null;

            if (layers == null || layers.Length == 0)
                return Array.Empty<string>();

            string[] names = new string[layers.Length];
            for (int i = 0; i < layers.Length; i++)
            {
                string layerName = layers[i].Name;
                names[i] = string.IsNullOrWhiteSpace(layerName) ? $"{i}: (unnamed)" : $"{i}: {layerName}";
            }

            return names;
        }
    }
}
