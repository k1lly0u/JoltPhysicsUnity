using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Player build hooks for the joltc libraries. They work out the player's scripting defines, which decide the
    /// variant JoltNative.Library names, warn when that variant is missing, and remove any joltc .pdb or .lib file
    /// that reached a Windows player.
    /// </summary>
    internal sealed class JoltNativeBuildProcessor : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        private static HashSet<string> _buildDefines;
        private static string[] _extraDefines;

        /// <summary>Order among Unity's build processors. 0 runs with the default order.</summary>
        public int callbackOrder => 0;

        /// <summary>Defines of the player being built, or of the active build target outside a build.</summary>
        internal static ISet<string> PlayerDefines()
        {
            if (_buildDefines != null && BuildPipeline.isBuildingPlayer)
                return _buildDefines;

            return CollectDefines(EditorUserBuildSettings.activeBuildTarget, null);
        }

        /// <summary>
        /// Records the player's scripting defines and warns when the native library variant they select is missing, or
        /// when an Android build includes ARMv7.
        /// </summary>
        public void OnPreprocessBuild(BuildReport report)
        {
            BuildTarget target = report.summary.platform;
            _buildDefines = CollectDefines(target, _extraDefines);
            _extraDefines = null;

            // Delegates are cleared on domain reload, so make sure they exist for this build.
            JoltNativePluginPostprocessor.Refresh(fixSettings: false);
            WarnIfVariantMissing(target, _buildDefines);

            // armeabi-v7a is not shipped because the C# structs use the 64-bit layout.
            if (target == BuildTarget.Android && (PlayerSettings.Android.targetArchitectures & AndroidArchitecture.ARMv7) != 0)
                Debug.LogWarning("[Jolt] The Android build includes ARMv7, which Jolt does not support. Use ARM64 (and x86-64) only in Player Settings > Target Architectures.");
        }

        /// <summary>Removes joltc debug files that reached a Windows player.</summary>
        public void OnPostprocessBuild(BuildReport report)
        {
            _buildDefines = null;

            BuildTarget target = report.summary.platform;
            if (target == BuildTarget.StandaloneWindows || target == BuildTarget.StandaloneWindows64)
                RemoveDebugFiles(report.summary.outputPath);
        }

        /// <summary>
        /// Remembers the extra scripting defines of the build about to start, which the build report does not carry.
        /// </summary>
        internal static void SetExtraDefines(string[] defines)
        {
            _extraDefines = defines;
        }

        private static HashSet<string> CollectDefines(BuildTarget target, string[] extraDefines)
        {
            HashSet<string> defines = new HashSet<string>(StringComparer.Ordinal);

            BuildTargetGroup group = BuildPipeline.GetBuildTargetGroup(target);
            NamedBuildTarget named = group == BuildTargetGroup.Standalone && EditorUserBuildSettings.standaloneBuildSubtarget == StandaloneBuildSubtarget.Server
                ? NamedBuildTarget.Server
                : NamedBuildTarget.FromBuildTargetGroup(group);

            PlayerSettings.GetScriptingDefineSymbols(named, out string[] playerDefines);
            defines.UnionWith(playerDefines);

            if (target == EditorUserBuildSettings.activeBuildTarget)
            {
                // Also covers defines that come from the active build profile.
                defines.UnionWith(EditorUserBuildSettings.activeScriptCompilationDefines);
                BuildProfile profile = BuildProfile.GetActiveBuildProfile();

                if (profile && profile.scriptingDefines != null)
                    defines.UnionWith(profile.scriptingDefines);
            }

            if (extraDefines != null)
                defines.UnionWith(extraDefines);

            return defines;
        }

        private static void WarnIfVariantMissing(BuildTarget target, ISet<string> defines)
        {
            bool wantDouble = defines.Contains(JoltNativePlugins.DoublePrecisionDefine);
            bool wantDebug = defines.Contains(JoltNativePlugins.DebugDefine);

            // Native/<rid> folders that serve this target, and whether each will ship a library.
            Dictionary<string, bool> folders = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            List<JoltNativePlugins.NativeLib> siblings = new List<JoltNativePlugins.NativeLib>();
            foreach (JoltNativePlugins.NativeLib lib in JoltNativePluginPostprocessor.Libraries.Values)
            {
                if (lib.IsImportLibrary || lib.Platform == null || lib.Platform.Target != target)
                    continue;

                siblings.Clear();
                foreach (JoltNativePlugins.NativeLib other in JoltNativePluginPostprocessor.Libraries.Values)
                {
                    if (string.Equals(other.Folder, lib.Folder, StringComparison.OrdinalIgnoreCase))
                        siblings.Add(other);
                }

                folders.TryGetValue(lib.Folder, out bool ships);
                folders[lib.Folder] = ships || JoltNativePlugins.ShouldShip(lib, defines, siblings);
            }

            if (folders.Count == 0)
            {
                Debug.LogWarning($"[Jolt] No joltc native library for {target} in the package's Native folder. The player will not be able to load Jolt.");
                return;
            }

            foreach (KeyValuePair<string, bool> folder in folders)
            {
                if (!folder.Value)
                {
                    Debug.LogWarning($"[Jolt] {folder.Key} has no {JoltNativePlugins.VariantName(wantDouble, wantDebug)} library, which this build's defines " +
                                     $"({JoltNativePlugins.DoublePrecisionDefine}={wantDouble}, {JoltNativePlugins.DebugDefine}={wantDebug}) select. " +
                                     "Build it with JoltCAPI/scripts or change the defines.");
                }
            }
        }

        // In Windows players Unity may copy a plugin's .pdb next to it when "Copy PDB files" is on. Jolt ships none.
        private static void RemoveDebugFiles(string outputPath)
        {
            string root = Path.GetDirectoryName(outputPath);
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                return;

            foreach (string dataDir in Directory.GetDirectories(root, "*_Data"))
            {
                string plugins = Path.Combine(dataDir, "Plugins");
                if (!Directory.Exists(plugins))
                    continue;

                foreach (string file in Directory.GetFiles(plugins, "joltc*", SearchOption.AllDirectories))
                {
                    string ext = Path.GetExtension(file);
                    if (string.Equals(ext, ".pdb", StringComparison.OrdinalIgnoreCase) || string.Equals(ext, ".lib", StringComparison.OrdinalIgnoreCase))
                        File.Delete(file);
                }
            }
        }
    }

    /// <summary>Picks up <c>BuildPlayerOptions.extraScriptingDefines</c>, which the build report does not carry.</summary>
    internal sealed class JoltNativeBuildPlayerProcessor : BuildPlayerProcessor
    {
        public override void PrepareForBuild(BuildPlayerContext buildPlayerContext)
        {
            JoltNativeBuildProcessor.SetExtraDefines(buildPlayerContext.BuildPlayerOptions.extraScriptingDefines);
        }
    }
}
