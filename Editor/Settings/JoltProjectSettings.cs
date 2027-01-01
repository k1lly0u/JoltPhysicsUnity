using System.Collections.Generic;
using System.IO;
using System.Linq;
using Jolt.Physics.Configuration;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// The project's Jolt configuration. This is the <see cref="JoltConfiguration"/> asset named "JoltConfiguration"
    /// in a Resources folder, which <see cref="JoltConfiguration.LoadOrDefault"/> loads in the Editor and in players.
    /// Every scene without a Jolt component uses it, and so does every Jolt component with no configuration set.
    /// </summary>
    public static class JoltProjectSettings
    {
        /// <summary>Name of the project configuration asset, which must be in a Resources folder.</summary>
        public const string ResourceName = "JoltConfiguration";

        /// <summary>Where the project configuration is created when there is none.</summary>
        public const string DefaultAssetPath = "Assets/Resources/" + ResourceName + ".asset";

        /// <summary>Scripting define that loads the debug Jolt library, joltcd, with Jolt asserts on.</summary>
        public const string NativeDebugDefine = "JOLT_NATIVE_DEBUG";

        /// <summary>Scripting define for double precision world positions, which loads joltc_double.</summary>
        public const string DoublePrecisionDefine = "JOLT_DOUBLE_PRECISION";

        /// <summary>The configuration players load from Resources/JoltConfiguration, or null when there is none.</summary>
        public static JoltConfiguration FindProjectConfiguration()
        {
            foreach (string path in FindConfigurationPaths())
            {
                if (IsResourcesPath(path))
                    return AssetDatabase.LoadAssetAtPath<JoltConfiguration>(path);
            }

            return null;
        }

        /// <summary>Every JoltConfiguration asset in the project.</summary>
        public static List<string> FindConfigurationPaths()
            => AssetDatabase.FindAssets("t:" + nameof(JoltConfiguration))
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => !string.IsNullOrEmpty(p))
                .ToList();

        /// <summary>True when <paramref name="path"/> is a Resources/JoltConfiguration asset, the one players load.</summary>
        public static bool IsResourcesPath(string path)
        {
            if (string.IsNullOrEmpty(path) || Path.GetFileNameWithoutExtension(path) != ResourceName)
                return false;

            string dir = Path.GetDirectoryName(path)?.Replace('\\', '/');
            return dir != null && (dir.EndsWith("/Resources") || dir == "Resources");
        }

        /// <summary>
        /// The project configuration, created with default settings at <see cref="DefaultAssetPath"/> when there is
        /// none, so physics works without setup.
        /// </summary>
        public static JoltConfiguration GetOrCreateProjectConfiguration()
        {
            JoltConfiguration config = FindProjectConfiguration();
            if (config)
                return config;

            string dir = Path.GetDirectoryName(DefaultAssetPath);
            if (!AssetDatabase.IsValidFolder(dir))
            {
                Directory.CreateDirectory(dir);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }

            config = ScriptableObject.CreateInstance<JoltConfiguration>();
            AssetDatabase.CreateAsset(config, AssetDatabase.GenerateUniqueAssetPath(DefaultAssetPath));
            AssetDatabase.SaveAssets();
            Debug.Log($"[Jolt] Created the project configuration at {AssetDatabase.GetAssetPath(config)} " +
                      "(Project Settings > Jolt Physics).", config);

            return config;
        }

        // Creates the configuration before play mode starts, so the first play of a new project uses a saved asset.
        [InitializeOnLoadMethod]
        private static void RegisterHooks()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode && !FindProjectConfiguration())
                GetOrCreateProjectConfiguration();
        }

        #region Scripting defines

        private static readonly NamedBuildTarget[] DefineTargets =
        {
            NamedBuildTarget.Standalone, NamedBuildTarget.Android, NamedBuildTarget.iOS, NamedBuildTarget.Server,
        };

        /// <summary>True when the define is set for the active build target.</summary>
        public static bool HasDefine(string define)
        {
            NamedBuildTarget target = NamedBuildTarget.FromBuildTargetGroup(EditorUserBuildSettings.selectedBuildTargetGroup);
            PlayerSettings.GetScriptingDefineSymbols(target, out string[] defines);
            return defines.Contains(define);
        }

        /// <summary>Adds or removes a scripting define on the active target and the desktop and mobile targets. Recompiles.</summary>
        public static void SetDefine(string define, bool on)
        {
            HashSet<NamedBuildTarget> targets = new(DefineTargets)
            {
                NamedBuildTarget.FromBuildTargetGroup(EditorUserBuildSettings.selectedBuildTargetGroup),
            };

            foreach (NamedBuildTarget target in targets)
            {
                PlayerSettings.GetScriptingDefineSymbols(target, out string[] defines);
                List<string> list = defines.ToList();
                bool changed = on ? !list.Contains(define) : list.Remove(define);

                if (on && changed)
                    list.Add(define);

                if (changed)
                    PlayerSettings.SetScriptingDefineSymbols(target, list.ToArray());
            }
        }

        #endregion
    }
}
