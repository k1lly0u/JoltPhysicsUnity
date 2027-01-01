using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Examples.Editor
{
    /// <summary>
    /// Keeps the example menu's scene list, the <see cref="ExampleRegistry"/>, in step with the example scenes in the
    /// project. This matters after importing samples from the Package Manager, which puts the scenes in new folders.
    /// Example scenes are recognised by their <see cref="ExampleScene"/> component and the menu scene by its
    /// <see cref="ExampleMenu"/> component. Known scenes keep their title, description and order. A scene the registry
    /// does not know is added under its folder's group. Only a registry under Assets is ever changed, such as the copy an
    /// imported Common sample brings. The one inside the package is left alone, because a package from a git URL, a
    /// tarball or a registry is read-only and one from a local folder is shared with the project it comes from.
    /// </summary>
    public static class ExampleRegistryEditor
    {
        /// <summary>Menu path that the example menu items sit under.</summary>
        public const string MenuRoot = "Tools/Jolt/Examples/";

        /// <summary>File name of the menu scene without its extension.</summary>
        public const string MenuSceneName = "ExampleMenu";

        #region Menus

        [MenuItem(MenuRoot + "Add Example Scenes To Build Settings", false, 30)]
        private static void AddToBuildSettingsMenu() => AddToBuildSettings();

        [MenuItem(MenuRoot + "Refresh Example Menu", false, 31)]
        private static void RefreshMenu()
        {
            ExampleRegistry registry = Find();
            if (!registry)
            {
                Debug.LogWarning($"[Jolt Examples] There is no {nameof(ExampleRegistry)} asset ({ExampleRegistry.ResourceName}). Import the Common sample.");
                return;
            }

            if (!CanWrite(registry))
                Debug.Log($"[Jolt Examples] {AssetDatabase.GetAssetPath(registry)} is inside a package and is not changed.");
            else
                Refresh(registry);

            Debug.Log($"[Jolt Examples] Example menu lists {registry.AvailableScenes().Count} scene(s); menu scene: " +
                      $"{(string.IsNullOrEmpty(registry.MenuScenePath) ? "none" : registry.MenuScenePath)}.");
        }

        #endregion

        #region Registry

        /// <summary>
        /// Returns the registry asset, preferring the one in a Resources folder named <see cref="ExampleRegistry.ResourceName"/>
        /// and, of those, one that <see cref="CanWrite(string)"/> allows to change.
        /// </summary>
        public static ExampleRegistry Find()
        {
            string[] paths = AssetDatabase.FindAssets("t:" + nameof(ExampleRegistry)).Select(AssetDatabase.GUIDToAssetPath).ToArray();
            string best = paths.Where(p => p.Contains("/Resources/") && Path.GetFileNameWithoutExtension(p) == ExampleRegistry.ResourceName)
                              .OrderBy(p => CanWrite(p) ? 0 : 1)
                              .FirstOrDefault()
                          ?? paths.FirstOrDefault();

            return best != null ? AssetDatabase.LoadAssetAtPath<ExampleRegistry>(best) : null;
        }

        /// <summary>True when the registry at <paramref name="assetPath"/> may be changed, which is when it is under Assets.</summary>
        public static bool CanWrite(string assetPath) => !string.IsNullOrEmpty(assetPath) && assetPath.StartsWith("Assets/", StringComparison.Ordinal);

        /// <summary>True when <paramref name="registry"/> may be changed, which is when it is under Assets.</summary>
        public static bool CanWrite(ExampleRegistry registry) => registry && CanWrite(AssetDatabase.GetAssetPath(registry));

        /// <summary>
        /// Points the scene GUIDs of <paramref name="registry"/> at the example scenes in the project and saves it when
        /// something changed. A scene that is not in the project keeps its GUID, so it shows up again once its sample is
        /// imported. Does nothing to a registry that <see cref="CanWrite(ExampleRegistry)"/> does not allow to change.
        /// Returns true when it changed.
        /// </summary>
        public static bool Refresh(ExampleRegistry registry, bool save = true)
        {
            if (!CanWrite(registry))
                return false;

            string before = JsonUtility.ToJson(registry);

            string exampleGuid = ScriptGuid(typeof(ExampleScene));
            string menuGuid = ScriptGuid(typeof(ExampleMenu));
            string testBenchGuid = TestBenchScriptGuid();
            string samplesRoot = SamplesRoot(registry);

            ILookup<string, ExampleSceneInfo> byName = registry.scenes.Where(s => s != null).ToLookup(s => s.name, StringComparer.OrdinalIgnoreCase);
            Dictionary<ExampleSceneInfo, string> found = new Dictionary<ExampleSceneInfo, string>();
            string menu = null;

            foreach (string path in AssetDatabase.FindAssets("t:Scene").Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p, StringComparer.Ordinal))
            {
                string name = Path.GetFileNameWithoutExtension(path);
                bool known = byName.Contains(name);
                bool nearby = samplesRoot != null && path.StartsWith(samplesRoot + "/", StringComparison.Ordinal);
                if (!known && !nearby && name != MenuSceneName)
                    continue;

                SceneKind kind = Classify(path, exampleGuid, menuGuid, testBenchGuid, known);
                if (kind == SceneKind.Menu)
                {
                    if (menu == null || path == registry.MenuScenePath)
                        menu = path;

                    continue;
                }

                if (kind != SceneKind.Example)
                    continue;

                string folder = GroupFolder(path);

                ExampleSceneInfo info = Match(registry, byName[name].ToList(), folder, path);
                if (info == null)
                {
                    info = new ExampleSceneInfo
                    {
                        group = folder ?? "Other",
                        name = name,
                        title = ObjectNames.NicifyVariableName(name),
                        description = "",
                        order = 1000,
                    };

                    registry.scenes.Add(info);
                    if (registry.Group(info.group) == null)
                        registry.groups.Add(new ExampleGroupInfo { name = info.group, title = info.group, description = "" });
                }

                if (!found.ContainsKey(info) || path == info.ScenePath)
                    found[info] = path;
            }

            foreach (KeyValuePair<ExampleSceneInfo, string> pair in found)
                pair.Key.sceneGuid = AssetDatabase.AssetPathToGUID(pair.Value);

            if (menu != null)
            {
                registry.menuSceneGuid = AssetDatabase.AssetPathToGUID(menu);
                registry.menuSceneName = Path.GetFileNameWithoutExtension(menu);
            }

            if (JsonUtility.ToJson(registry) == before)
                return false;

            EditorUtility.SetDirty(registry);
            if (save)
                AssetDatabase.SaveAssetIfDirty(registry);

            return true;
        }

        private enum SceneKind
        {
            Other,
            Example,
            Menu,
        }

        // Text scenes are checked for the component's script. Binary ones go by name.
        private static SceneKind Classify(string path, string exampleGuid, string menuGuid, string testBenchGuid, bool knownName)
        {
            string text;
            try
            {
                text = File.ReadAllText(path);
            }
            catch (IOException)
            {
                return SceneKind.Other;
            }

            if (!text.StartsWith("%YAML", StringComparison.Ordinal))
            {
                if (Path.GetFileNameWithoutExtension(path) == MenuSceneName)
                    return SceneKind.Menu;

                return knownName ? SceneKind.Example : SceneKind.Other;
            }

            if (menuGuid != null && text.Contains("guid: " + menuGuid))
                return SceneKind.Menu;

            // Test bench copies of the examples carry the checks and are never listed in the menu.
            if (testBenchGuid != null && text.Contains("guid: " + testBenchGuid))
                return SceneKind.Other;

            if (exampleGuid != null && text.Contains("guid: " + exampleGuid))
                return SceneKind.Example;

            return SceneKind.Other;
        }

        // Finds the registry entry for a scene file by name. When several entries share the name, it picks the one whose
        // group or group title matches the scene's folder. An imported sample's folder is named after the group title.
        private static ExampleSceneInfo Match(ExampleRegistry registry, List<ExampleSceneInfo> candidates, string folder, string path)
        {
            if (candidates.Count == 0)
                return null;

            ExampleSceneInfo current = candidates.FirstOrDefault(s => s.ScenePath == path);
            if (current != null)
                return current;

            if (candidates.Count == 1)
                return candidates[0];

            return candidates.FirstOrDefault(s => string.Equals(s.group, folder, StringComparison.OrdinalIgnoreCase)
                                                  || string.Equals(registry.GroupTitle(s.group), folder, StringComparison.OrdinalIgnoreCase));
        }

        // Returns Group for ".../Group/Scenes/Name.unity", otherwise the scene's own folder.
        private static string GroupFolder(string path)
        {
            string dir = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(dir))
                return null;

            if (Path.GetFileName(dir) == "Scenes")
                dir = Path.GetDirectoryName(dir)?.Replace('\\', '/');

            return string.IsNullOrEmpty(dir) ? null : Path.GetFileName(dir);
        }

        // The folder that holds Common and the group samples. The registry sits at Root/Common/Resources/JoltExampleRegistry.asset.
        private static string SamplesRoot(ExampleRegistry registry)
        {
            string path = AssetDatabase.GetAssetPath(registry);
            if (string.IsNullOrEmpty(path))
                return null;

            string dir = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(path)));
            return string.IsNullOrEmpty(dir) ? null : dir.Replace('\\', '/');
        }

        private static readonly Dictionary<Type, string> ScriptGuids = new();

        private static string ScriptGuid(Type type)
        {
            if (ScriptGuids.TryGetValue(type, out string guid))
                return guid;

            foreach (string g in AssetDatabase.FindAssets($"{type.Name} t:MonoScript"))
            {
                MonoScript script = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(g));
                if (script && script.GetClass() == type)
                {
                    ScriptGuids[type] = g;
                    return g;
                }
            }

            return null;
        }

        // The test bench component lives in the package's Tests folder, which this assembly does not reference, so it is
        // found by file name. Imported samples have no test bench and get null.
        private static string TestBenchScriptGuid()
        {
            foreach (string g in AssetDatabase.FindAssets("ExampleTestBench t:MonoScript"))
                if (Path.GetFileName(AssetDatabase.GUIDToAssetPath(g)) == "ExampleTestBench.cs")
                    return g;

            return null;
        }

        #endregion

        #region Build settings

        /// <summary>
        /// Puts the menu scene first in the Build Settings, followed by every example scene in menu order, so the
        /// menu works in a player. Other scenes already in the list stay, after them.
        /// </summary>
        public static void AddToBuildSettings()
        {
            ExampleRegistry registry = Find();
            if (!registry)
            {
                Debug.LogWarning($"[Jolt Examples] There is no {nameof(ExampleRegistry)} asset ({ExampleRegistry.ResourceName}). Import the Common sample.");
                return;
            }

            Refresh(registry);

            List<string> ours = new List<string>();
            if (registry.HasMenu)
                ours.Add(registry.MenuScenePath);
            else
                Debug.LogWarning("[Jolt Examples] The example menu scene is not in the project; adding the example scenes only.");

            ours.AddRange(registry.AvailableScenes().Select(s => s.ScenePath));

            HashSet<string> set = new HashSet<string>(ours, StringComparer.Ordinal);
            List<EditorBuildSettingsScene> scenes = ours.Select(p => new EditorBuildSettingsScene(p, true)).ToList();
            scenes.AddRange(EditorBuildSettings.scenes.Where(s => !set.Contains(s.path)));
            EditorBuildSettings.scenes = scenes.ToArray();

            Debug.Log($"[Jolt Examples] Build Settings: {ours.Count} example scene(s) added at the top" +
                      $"{(registry.HasMenu ? ", the menu first" : "")}; {scenes.Count - ours.Count} other scene(s) kept after them.");
        }

        #endregion
    }

    /// <summary>Refreshes the example menu's registry when scenes are imported, moved or deleted, as a sample import does.</summary>
    internal sealed class ExampleRegistryPostprocessor : AssetPostprocessor
    {
        private static bool _scheduled;

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (_scheduled)
                return;

            if (imported.Concat(deleted).Concat(moved).Concat(movedFrom).Any(Relevant))
                Schedule();
        }

        private static bool Relevant(string path)
            => path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)
               || Path.GetFileNameWithoutExtension(path) == ExampleRegistry.ResourceName;

        private static void Schedule()
        {
            _scheduled = true;
            EditorApplication.delayCall += Run;
        }

        private static void Run()
        {
            _scheduled = false;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorApplication.playModeStateChanged -= AfterPlayMode;
                EditorApplication.playModeStateChanged += AfterPlayMode;
                return;
            }

            ExampleRegistry registry = ExampleRegistryEditor.Find();
            if (registry && ExampleRegistryEditor.Refresh(registry))
                Debug.Log($"[Jolt Examples] Example menu updated: {registry.AvailableScenes().Count} scene(s) found.");
        }

        private static void AfterPlayMode(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredEditMode)
                return;

            EditorApplication.playModeStateChanged -= AfterPlayMode;
            if (!_scheduled)
                Schedule();
        }
    }
}
