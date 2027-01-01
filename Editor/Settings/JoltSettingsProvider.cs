using System.Collections.Generic;
using Jolt.Physics.Configuration;
using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>The Project Settings > Jolt Physics page with the project configuration, layers and native library options.</summary>
    internal sealed class JoltSettingsProvider : SettingsProvider
    {
        /// <summary>Path of the page in the Project Settings window.</summary>
        public const string SettingsPath = "Project/Jolt Physics";

        private static readonly HashSet<string> SectionFields = new()
        {
            "m_Script", "autoCreateWorld", "gravity", "physicsLayers", "defaultStaticLayer", "defaultMovingLayer",
        };

        private JoltConfiguration _config;
        private SerializedObject _serialized;
        private Vector2 _scroll;
        private static bool _showWorld = true, _showLayers = true, _showSimulation, _showNative = true;

        private JoltSettingsProvider() : base(SettingsPath, SettingsScope.Project,
            new[] { "Jolt", "Physics", "Layer", "Collision Matrix", "Gravity", "Broad Phase", "Object Layer" })
        {
        }

        [SettingsProvider]
        private static SettingsProvider Create() => new JoltSettingsProvider();

        /// <summary>Opens Project Settings at the Jolt Physics page.</summary>
        public static void Open() => SettingsService.OpenProjectSettings(SettingsPath);

        public override void OnActivate(string searchContext, UnityEngine.UIElements.VisualElement rootElement)
        {
            Bind(JoltProjectSettings.GetOrCreateProjectConfiguration());
        }

        private void Bind(JoltConfiguration config)
        {
            _config = config;
            _serialized = config ? new SerializedObject(config) : null;
        }

        public override void OnGUI(string searchContext)
        {
            if (!_config)
                Bind(JoltProjectSettings.FindProjectConfiguration());

            using EditorGUILayout.ScrollViewScope scroll = new(_scroll);
            _scroll = scroll.scrollPosition;

            EditorGUIUtility.labelWidth = 240f;
            EditorGUILayout.HelpBox(
                "These settings apply to every scene. A scene without a Jolt object starts the physics world from this " +
                "configuration automatically; a Jolt object in a scene can point at a different configuration.",
                MessageType.None);

            if (!_config)
            {
                EditorGUILayout.HelpBox("There is no project configuration (Resources/JoltConfiguration).", MessageType.Warning);
                if (GUILayout.Button("Create Project Configuration"))
                    Bind(JoltProjectSettings.GetOrCreateProjectConfiguration());

                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.ObjectField("Configuration Asset", _config, typeof(JoltConfiguration), false);

                if (GUILayout.Button("Select", GUILayout.Width(60f)))
                {
                    Selection.activeObject = _config;
                    EditorGUIUtility.PingObject(_config);
                }
            }

            DrawOtherConfigurationsNote();

            _serialized.Update();

            _showWorld = Section("World", _showWorld, () =>
            {
                DrawIfExists("autoCreateWorld", "Auto Create World");
                DrawIfExists("gravity", "Gravity");
                DrawIfExists("defaultStaticLayer", "Default Static Layer");
                DrawIfExists("defaultMovingLayer", "Default Moving Layer");
                EditorGUILayout.HelpBox(
                    "Bodies use the default layer for their motion type unless they choose one (Override Object Layer). " +
                    "Shapes without a body are static colliders on the Default Static Layer.",
                    MessageType.None);
            });

            _showLayers = Section("Layers and Collision Matrix", _showLayers, () =>
            {
                EditorGUILayout.HelpBox(
                    "Object layers decide what collides (the matrix below). Each object layer maps to a broad phase layer: " +
                    "keep static geometry on its own broad phase layer (NonMoving) and moving objects on another, so the " +
                    "broad phase stays fast. Changes apply the next time the world starts (enter play mode again).",
                    MessageType.None);

                SerializedProperty layers = _serialized.FindProperty("physicsLayers");
                if (layers != null)
                {
                    layers.isExpanded = true;
                    EditorGUILayout.PropertyField(layers, new GUIContent("Object Layers"), true);
                }

                if (GUILayout.Button(new GUIContent("Add Object Layers From Unity Physics Layers",
                        "Adds an object layer for every named Unity layer that has none yet, with collisions copied from " +
                        "Unity's Layer Collision Matrix (Project Settings > Physics).")))
                {
                    int added = JoltLayerMapping.AddLayersForAllUnityLayers(_config);
                    _serialized.Update();
                    EditorUtility.DisplayDialog("Jolt Physics", added > 0 ? $"Added {added} object layer(s)." : "Every named Unity layer already has an object layer.", "OK");
                }
            });

            _showSimulation = Section("Simulation and Limits", _showSimulation, () =>
            {
                SerializedProperty it = _serialized.GetIterator();
                if (it.NextVisible(true))
                {
                    do
                    {
                        if (!SectionFields.Contains(it.name))
                            EditorGUILayout.PropertyField(it, true);
                    }
                    while (it.NextVisible(false));
                }
            });

            _serialized.ApplyModifiedProperties();

            _showNative = Section("Native Library", _showNative, DrawNativeLibrary);
        }

        private void DrawIfExists(string property, string label)
        {
            SerializedProperty p = _serialized.FindProperty(property);
            if (p != null)
                EditorGUILayout.PropertyField(p, new GUIContent(label, p.tooltip), true);
        }

        private static bool Section(string title, bool expanded, System.Action body)
        {
            EditorGUILayout.Space(6f);
            expanded = EditorGUILayout.BeginFoldoutHeaderGroup(expanded, title);
            EditorGUILayout.EndFoldoutHeaderGroup();

            if (expanded)
            {
                using (new EditorGUI.IndentLevelScope())
                    body();
            }

            return expanded;
        }

        private void DrawOtherConfigurationsNote()
        {
            List<string> others = JoltProjectSettings.FindConfigurationPaths();
            others.Remove(AssetDatabase.GetAssetPath(_config));

            if (others.Count == 0)
                return;

            EditorGUILayout.HelpBox(
                "Other configuration assets in the project are used only by Jolt objects that reference them:\n  " +
                string.Join("\n  ", others),
                MessageType.None);
        }

        private static void DrawNativeLibrary()
        {
            bool debug = JoltProjectSettings.HasDefine(JoltProjectSettings.NativeDebugDefine);
            EditorGUI.BeginChangeCheck();
            bool newDebug = EditorGUILayout.Toggle(new GUIContent("Use Debug Jolt Library",
                "Loads joltcd (Jolt asserts on, debuggable with its .pdb) instead of the optimized joltc, in the Editor and in builds. " +
                $"Sets the {JoltProjectSettings.NativeDebugDefine} scripting define."), debug);

            if (EditorGUI.EndChangeCheck() && newDebug != debug)
            {
                JoltProjectSettings.SetDefine(JoltProjectSettings.NativeDebugDefine, newDebug);
                GUIUtility.ExitGUI();
            }

            EditorGUILayout.HelpBox(debug
                    ? "Debug library: Jolt checks its own state with asserts (reported in the Console) but runs many times slower. Turn it off for profiling and release builds."
                    : "Release library (recommended). Turn on the debug library to track down a native crash or a Jolt assert.",
                debug ? MessageType.Warning : MessageType.None);

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.Toggle(new GUIContent("Double Precision",
                    $"Set by the {JoltProjectSettings.DoublePrecisionDefine} scripting define (Player Settings > Scripting Define Symbols). " +
                    "World positions use doubles and the package loads joltc_double (joltc_doubled with the debug library). " +
                    "The double precision libraries are built for Windows x64 and Windows ARM64 only."),
                    JoltProjectSettings.HasDefine(JoltProjectSettings.DoublePrecisionDefine));
            }
        }
    }
}
