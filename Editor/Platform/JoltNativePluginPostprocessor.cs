using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Keeps the import settings of every joltc library under <c>Native/&lt;rid&gt;/</c> in line with
    /// <see cref="JoltNativePlugins"/>, and registers the include-in-build filter that ships one variant
    /// per player. Runs after imports and once per domain reload, so libraries that were imported with
    /// other settings or with Unity's path-based defaults are corrected too.
    /// </summary>
    /// <remarks>
    /// Uses OnPostprocessAllAssets rather than OnPreprocessAsset. A per-asset preprocess hook is a
    /// dependency of every importer type, so adding one would reimport the whole project.
    /// </remarks>
    [InitializeOnLoad]
    internal sealed class JoltNativePluginPostprocessor : AssetPostprocessor
    {
        private static readonly Dictionary<string, JoltNativePlugins.NativeLib> Libs =
            new Dictionary<string, JoltNativePlugins.NativeLib>(StringComparer.OrdinalIgnoreCase);
        private static bool _refreshQueued;

        static JoltNativePluginPostprocessor()
        {
            QueueRefresh();
        }

        private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets, string[] movedAssets, string[] movedFromAssetPaths)
        {
            if (AnyNativeLib(importedAssets) || AnyNativeLib(deletedAssets) || AnyNativeLib(movedAssets) || AnyNativeLib(movedFromAssetPaths))
                QueueRefresh();
        }

        /// <summary>All joltc libraries in the project by asset path, refreshed on demand.</summary>
        internal static IReadOnlyDictionary<string, JoltNativePlugins.NativeLib> Libraries => Libs;

        /// <summary>Scans the importers again, registers the build filter and, if asked, fixes settings that differ.</summary>
        internal static void Refresh(bool fixSettings)
        {
            Libs.Clear();
            List<PluginImporter> toReimport = new List<PluginImporter>();

            foreach (PluginImporter importer in PluginImporter.GetAllImporters())
            {
                if (!JoltNativePlugins.TryParse(importer.assetPath, out JoltNativePlugins.NativeLib lib))
                    continue;

                if (lib.Platform == null && !lib.IsImportLibrary)
                {
                    Debug.LogWarning($"[Jolt] Unknown native folder '{lib.Rid}' for {lib.AssetPath}; its import settings are left as they are.");
                    continue;
                }

                Libs[lib.AssetPath] = lib;
                importer.SetIncludeInBuildDelegate(ShouldIncludeInBuild);

                if (fixSettings && !JoltNativePlugins.HasExpectedSettings(importer, lib) && IsWritable(lib.AssetPath))
                {
                    JoltNativePlugins.ApplyExpectedSettings(importer, lib);
                    toReimport.Add(importer);
                }
            }

            if (toReimport.Count == 0)
                return;

            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (PluginImporter importer in toReimport)
                    importer.SaveAndReimport();
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            Debug.Log($"[Jolt] Updated import settings of {toReimport.Count} native librar{(toReimport.Count == 1 ? "y" : "ies")}.");
        }

        private static bool ShouldIncludeInBuild(string assetPath)
        {
            if (!Libs.TryGetValue(assetPath, out JoltNativePlugins.NativeLib lib))
                return true;

            List<JoltNativePlugins.NativeLib> siblings = new List<JoltNativePlugins.NativeLib>();
            foreach (JoltNativePlugins.NativeLib other in Libs.Values)
            {
                if (string.Equals(other.Folder, lib.Folder, StringComparison.OrdinalIgnoreCase))
                    siblings.Add(other);
            }

            return JoltNativePlugins.ShouldShip(lib, JoltNativeBuildProcessor.PlayerDefines(), siblings);
        }

        private static void QueueRefresh()
        {
            if (_refreshQueued)
                return;

            _refreshQueued = true;
            EditorApplication.delayCall += () =>
            {
                _refreshQueued = false;
                Refresh(fixSettings: true);
            };
        }

        private static bool AnyNativeLib(string[] paths)
        {
            foreach (string path in paths)
            {
                if (JoltNativePlugins.TryParse(path, out _))
                    return true;
            }

            return false;
        }

        // Registry and git packages are read-only, so their committed .meta files must already be right.
        private static bool IsWritable(string assetPath)
        {
            UnityEditor.PackageManager.PackageInfo package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(assetPath);
            return package == null || package.source == PackageSource.Embedded || package.source == PackageSource.Local;
        }
    }
}
