using Jolt.Physics.Configuration;
using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Inspector for the <see cref="Jolt"/> singleton. Adds a status panel in play mode that shows whether the
    /// world is initialized and which configuration it runs.
    /// </summary>
    [CustomEditor(typeof(Jolt))]
    public sealed class JoltEditor : JoltEditorBase
    {
        protected override void DrawAdditionalGUI()
        {
            if (!Application.isPlaying)
            {
                bool hasOwn = serializedObject.FindProperty("configuration").objectReferenceValue;
                EditorGUILayout.HelpBox(
                    (hasOwn
                        ? "This scene's physics world uses the configuration above."
                        : "No configuration set: the world uses the project configuration.") +
                    " Layers, gravity and other settings are edited in Project Settings > Jolt Physics. A scene without a " +
                    "Jolt object also works: the world then starts from the project configuration.",
                    MessageType.None);

                if (GUILayout.Button("Open Project Settings > Jolt Physics"))
                    JoltSettingsProvider.Open();

                return;
            }

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("Runtime Status", EditorStyles.boldLabel);

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.Toggle("Initialized", Jolt.IsInitialized);
                if (Jolt.IsInitialized)
                {
                    EditorGUILayout.ObjectField("Active Configuration", Jolt.Configuration, typeof(JoltConfiguration), false);
                    EditorGUILayout.LabelField("Bodies", Jolt.PhysicsSystem.GetNumBodies().ToString());
                }
            }

            if (!Jolt.IsInitialized)
            {
                EditorGUILayout.HelpBox(
                    "Jolt has not been initialized yet. The world initializes during this component's Awake; " +
                    "if you don't see it as Initialized after entering play mode, check the console for setup errors.",
                    MessageType.Warning);
            }
            else if (serializedObject.FindProperty("configuration").objectReferenceValue is JoltConfiguration own
                     && own != Jolt.Configuration)
            {
                EditorGUILayout.HelpBox(
                    "The running world uses a different configuration. Only one Jolt world exists at a time: it " +
                    "belongs to the first Jolt component to wake and is replaced, with the next scene's " +
                    "configuration, once its scene unloads and no bodies remain.",
                    MessageType.Info);
            }
        }
    }
}
