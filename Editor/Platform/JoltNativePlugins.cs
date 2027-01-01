using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// What each joltc native library is and where it may load, worked out from its path.
    /// The folder under <c>Native/</c> gives the OS and CPU. The file name gives the variant, one of <c>joltc</c>,
    /// <c>joltcd</c>, <c>joltc_double</c> or <c>joltc_doubled</c>, with a <c>lib</c> prefix outside Windows.
    /// </summary>
    internal static class JoltNativePlugins
    {
        /// <summary>
        /// Scripting define that selects the debug library. Must match the selection in Runtime/Native/JoltNative.cs.
        /// </summary>
        internal const string DebugDefine = "JOLT_NATIVE_DEBUG";

        /// <summary>
        /// Scripting define that selects the double precision library. Must match Runtime/Native/JoltNative.cs.
        /// </summary>
        internal const string DoublePrecisionDefine = "JOLT_DOUBLE_PRECISION";

        /// <summary>Importer settings for the libraries in one folder under Native/.</summary>
        internal sealed class Platform
        {
            /// <summary>
            /// Editor OS the library loads in, as a PluginImporter value. Null when the Editor never loads it.
            /// </summary>
            public readonly string EditorOS;

            /// <summary>Editor CPU the library loads on, as a PluginImporter value.</summary>
            public readonly string EditorCPU;

            /// <summary>The player build target the library ships with.</summary>
            public readonly BuildTarget Target;

            /// <summary>Player CPU the library is for, as a PluginImporter value.</summary>
            public readonly string TargetCPU;

            /// <summary>True when the library is linked into the player and called through "__Internal".</summary>
            public readonly bool StaticLink;

            /// <summary>Creates the settings for one folder under Native/.</summary>
            public Platform(string editorOS, string editorCPU, BuildTarget target, string targetCPU, bool staticLink = false)
            {
                EditorOS = editorOS;
                EditorCPU = editorCPU;
                Target = target;
                TargetCPU = targetCPU;
                StaticLink = staticLink;
            }
        }

        // Settings for each folder name under Native/. CPU strings are the PluginImporter platform data values.
        private static readonly Dictionary<string, Platform> Platforms = new Dictionary<string, Platform>(StringComparer.OrdinalIgnoreCase)
        {
            ["win-x64"]       = new Platform("Windows", "x86_64", BuildTarget.StandaloneWindows64, "x86_64"),
            ["win-arm64"]     = new Platform("Windows", "ARM64",  BuildTarget.StandaloneWindows64, "ARM64"),
            ["osx"]           = new Platform("OSX",     "AnyCPU", BuildTarget.StandaloneOSX,       "AnyCPU"),
            ["linux-x64"]     = new Platform("Linux",   "x86_64", BuildTarget.StandaloneLinux64,   "x86_64"),
            ["linux-arm64"]   = new Platform("Linux",   "ARM64",  BuildTarget.StandaloneLinux64,   "ARM64"),
            ["android-arm64"] = new Platform(null, null, BuildTarget.Android, "ARM64"),
            ["android-x64"]   = new Platform(null, null, BuildTarget.Android, "X86_64"),
            ["ios-arm64"]     = new Platform(null, null, BuildTarget.iOS,     "ARM64", staticLink: true),
        };

        // Targets checked when deciding whether an importer already has our settings. Parsed by name
        // so the list also works on Editor versions where some of them do not exist.
        private static readonly BuildTarget[] KnownTargets = ParseTargets(
            "StandaloneWindows", "StandaloneWindows64", "StandaloneOSX", "StandaloneLinux64", "Android", "iOS",
            "tvOS", "VisionOS", "WebGL", "WSAPlayer", "EmbeddedLinux", "QNX", "LinuxHeadlessSimulation",
            "PS4", "PS5", "Switch", "XboxOne", "GameCoreXboxOne", "GameCoreXboxSeries");

        // Matches .../Native/<rid>/[lib]joltc[_double][d].<ext>
        private static readonly Regex PathPattern = new Regex(
            @"(?:^|/)Native/(?<rid>[^/]+)/(?:lib)?joltc(?<double>_double)?(?<debug>d)?\.(?<ext>dll|so|dylib|bundle|a|lib)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>One joltc library file, described by its path.</summary>
        internal sealed class NativeLib
        {
            /// <summary>Project path of the library.</summary>
            public string AssetPath;

            /// <summary>Project path of the folder that holds the library.</summary>
            public string Folder;

            /// <summary>Name of that folder, such as win-x64, which names the OS and CPU.</summary>
            public string Rid;

            /// <summary>Settings for the folder. Null for an unknown folder name, which is left alone.</summary>
            public Platform Platform;

            /// <summary>True for a double precision build, joltc_double.</summary>
            public bool IsDouble;

            /// <summary>True for a debug build, whose name ends in d.</summary>
            public bool IsDebug;

            /// <summary>True for a Windows .lib, which is never loaded and never shipped.</summary>
            public bool IsImportLibrary;
        }

        /// <summary>
        /// Reads what a library is from its project path. Returns false when the path is not a joltc library under a
        /// Native/ folder.
        /// </summary>
        internal static bool TryParse(string assetPath, out NativeLib lib)
        {
            lib = null;
            if (string.IsNullOrEmpty(assetPath))
                return false;

            Match m = PathPattern.Match(assetPath.Replace('\\', '/'));
            if (!m.Success)
                return false;

            string rid = m.Groups["rid"].Value;
            Platforms.TryGetValue(rid, out Platform platform);
            lib = new NativeLib
            {
                AssetPath = assetPath,
                Folder = assetPath.Substring(0, assetPath.LastIndexOf('/')),
                Rid = rid,
                Platform = platform,
                IsDouble = m.Groups["double"].Success,
                IsDebug = m.Groups["debug"].Success,
                IsImportLibrary = string.Equals(m.Groups["ext"].Value, "lib", StringComparison.OrdinalIgnoreCase),
            };

            return true;
        }

        /// <summary>True when the importer already has the settings <paramref name="lib"/> should have.</summary>
        internal static bool HasExpectedSettings(PluginImporter importer, NativeLib lib)
        {
            Platform p = lib.IsImportLibrary ? null : lib.Platform;
            bool editor = p?.EditorOS != null;

            if (importer.GetCompatibleWithAnyPlatform() || importer.isPreloaded)
                return false;

            if (importer.GetCompatibleWithEditor() != editor)
                return false;

            if (editor && (importer.GetEditorData("OS") != p.EditorOS || importer.GetEditorData("CPU") != p.EditorCPU))
                return false;

            foreach (BuildTarget target in KnownTargets)
            {
                if (importer.GetCompatibleWithPlatform(target) != (p != null && target == p.Target))
                    return false;
            }

            return p == null || importer.GetPlatformData(p.Target, "CPU") == p.TargetCPU;
        }

        /// <summary>Writes the expected settings into the importer. Call SaveAndReimport afterwards.</summary>
        internal static void ApplyExpectedSettings(PluginImporter importer, NativeLib lib)
        {
            Platform p = lib.IsImportLibrary ? null : lib.Platform;

            importer.ClearSettings();
            importer.SetCompatibleWithAnyPlatform(false);
            importer.isPreloaded = false;

            importer.SetCompatibleWithEditor(p?.EditorOS != null);
            if (p?.EditorOS != null)
            {
                importer.SetEditorData("OS", p.EditorOS);
                importer.SetEditorData("CPU", p.EditorCPU);
            }

            if (p != null)
            {
                importer.SetCompatibleWithPlatform(p.Target, true);
                importer.SetPlatformData(p.Target, "CPU", p.TargetCPU);

                if (p.Target == BuildTarget.iOS)
                    importer.SetPlatformData(p.Target, "AddToEmbeddedBinaries", "false");
            }
        }

        /// <summary>
        /// Whether a player build gets this library. A player needs exactly the variant that
        /// JoltNative.Library names for its defines. Static-link platforms need exactly one archive, because two
        /// would clash on duplicate symbols, so they fall back to release single precision.
        /// </summary>
        internal static bool ShouldShip(NativeLib lib, ISet<string> playerDefines, IEnumerable<NativeLib> siblings)
        {
            if (lib.IsImportLibrary || lib.Platform == null)
                return false;

            bool wantDouble = playerDefines.Contains(DoublePrecisionDefine);
            bool wantDebug = playerDefines.Contains(DebugDefine);

            if (lib.IsDouble == wantDouble && lib.IsDebug == wantDebug)
                return true;

            if (!lib.Platform.StaticLink || lib.IsDouble || lib.IsDebug)
                return false;

            foreach (NativeLib other in siblings)
            {
                if (!other.IsImportLibrary && other.IsDouble == wantDouble && other.IsDebug == wantDebug)
                    return false;
            }

            return true;
        }

        /// <summary>File name of a library variant without prefix or extension, such as joltc_doubled.</summary>
        internal static string VariantName(bool isDouble, bool isDebug)
        {
            return "joltc" + (isDouble ? "_double" : "") + (isDebug ? "d" : "");
        }

        private static BuildTarget[] ParseTargets(params string[] names)
        {
            List<BuildTarget> targets = new List<BuildTarget>();
            foreach (string name in names)
            {
                if (Enum.TryParse(name, out BuildTarget target) && !targets.Contains(target))
                    targets.Add(target);
            }

            return targets.ToArray();
        }
    }
}
