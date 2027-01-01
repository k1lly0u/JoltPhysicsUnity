using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Jolt.Physics.Examples
{
    /// <summary>One example scene listed by the <see cref="ExampleMenu"/>.</summary>
    [Serializable]
    public sealed class ExampleSceneInfo
    {
        /// <summary>Group folder name, for example Basics.</summary>
        [Tooltip("Group folder name, e.g. \"Basics\".")]
        public string group;

        /// <summary>Scene file name without the extension, for example HelloWorld.</summary>
        [Tooltip("Scene file name without extension, e.g. \"HelloWorld\".")]
        public string name;

        /// <summary>Title shown in the menu and the HUD.</summary>
        public string title;

        /// <summary>What happens in the scene. The menu shows its first sentence.</summary>
        [TextArea(2, 6)]
        public string description;

        /// <summary>Sort order inside the group.</summary>
        [Tooltip("Sort order inside the group.")]
        public int order;

        /// <summary>
        /// GUID of the scene asset. The Editor finds the scene by it, wherever the package or the imported sample sits.
        /// Empty when the scene was never in the project.
        /// </summary>
        [Tooltip("GUID of the scene asset. The Editor finds the scene by it, wherever the package or sample sits.")]
        public string sceneGuid;

        /// <summary>
        /// Where the scene is now, as a path that <see cref="ExampleNavigation.Load(string, UnityEngine.SceneManagement.LoadSceneMode)"/>
        /// takes. In the Editor it is the project path of <see cref="sceneGuid"/>. In a player it is the build scene
        /// with this <see cref="name"/>, found by <see cref="ExampleRegistry.FindBuildScene"/>. Empty when there is none.
        /// </summary>
        public string ScenePath => ExampleRegistry.ResolveScene(sceneGuid, name, group);

        /// <summary>Unique id made of the group and the scene name, for example Basics/HelloWorld.</summary>
        public string Id => $"{group}/{name}";

        /// <summary>The first sentence of <see cref="description"/>, for one-line lists.</summary>
        public string Summary => ExampleRegistry.FirstSentence(description);
    }

    /// <summary>A group heading of the <see cref="ExampleMenu"/>.</summary>
    [Serializable]
    public sealed class ExampleGroupInfo
    {
        /// <summary>Group folder name, for example Basics. Matches <see cref="ExampleSceneInfo.group"/>.</summary>
        public string name;

        /// <summary>Heading shown in the menu.</summary>
        public string title;

        /// <summary>A short text shown under the heading.</summary>
        [TextArea(1, 4)]
        public string description;
    }

    /// <summary>
    /// The list of example scenes the <see cref="ExampleMenu"/> shows and the HUD's Menu button goes back to. It lives
    /// in a Resources folder under <see cref="ResourceName"/> so every scene and player build can find it. It is
    /// generated. The Tools > Jolt > Examples build menus write it, and in a project with imported samples an editor script
    /// keeps it in step with the scenes that are present. It stores scene GUIDs and names rather than paths, so it reads
    /// the same wherever the package is installed.
    /// </summary>
    [CreateAssetMenu(menuName = "Jolt/Examples/Example Registry", fileName = ResourceName)]
    public sealed class ExampleRegistry : ScriptableObject
    {
        /// <summary>Name of the registry asset in a Resources folder.</summary>
        public const string ResourceName = "JoltExampleRegistry";

        /// <summary>GUID of the menu scene asset. Empty when the menu scene was never in the project.</summary>
        [Tooltip("GUID of the menu scene asset. Empty when the menu scene was never in the project.")]
        public string menuSceneGuid;

        /// <summary>File name of the menu scene without its extension. A player finds the menu among the build scenes by it.</summary>
        [Tooltip("File name of the menu scene without its extension. A player finds the menu among the build scenes by it.")]
        public string menuSceneName;

        /// <summary>Where the menu scene is now, found the same way as <see cref="ExampleSceneInfo.ScenePath"/>. Empty when there is none.</summary>
        public string MenuScenePath => ResolveScene(menuSceneGuid, menuSceneName, null);

        /// <summary>The groups in display order.</summary>
        [Tooltip("Groups in display order.")]
        public List<ExampleGroupInfo> groups = new();

        /// <summary>
        /// Every known example, including ones whose scene is not in the project. Those have an empty scene path.
        /// </summary>
        [Tooltip("Every known example, including ones whose scene is not in the project. Those have an empty scene path.")]
        public List<ExampleSceneInfo> scenes = new();

        private static ExampleRegistry _instance;
        private static bool _searched;

        /// <summary>The registry in Resources, or null when there is none.</summary>
        public static ExampleRegistry Instance
        {
            get
            {
                if (!_searched || (!_instance && !ReferenceEquals(_instance, null)))
                {
                    _instance = Resources.Load<ExampleRegistry>(ResourceName);
                    _searched = true;
                }

                return _instance;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
            _searched = false;
        }

        /// <summary>True when the menu scene is in the project in the Editor, or in the build in a player.</summary>
        public bool HasMenu => ExampleNavigation.CanLoad(MenuScenePath);

        /// <summary>The examples that can be loaded, grouped in <see cref="groups"/> order, then by order and name.</summary>
        public List<ExampleSceneInfo> AvailableScenes()
        {
            List<ExampleSceneInfo> list = new List<ExampleSceneInfo>();
            foreach (ExampleSceneInfo s in scenes)
                if (s != null && ExampleNavigation.CanLoad(s.ScenePath))
                    list.Add(s);

            list.Sort(Compare);
            return list;
        }

        /// <summary>
        /// Returns the group with the folder name <paramref name="name"/>, or null when there is none.
        /// </summary>
        public ExampleGroupInfo Group(string name)
        {
            foreach (ExampleGroupInfo g in groups)
                if (g != null && string.Equals(g.name, name, StringComparison.Ordinal))
                    return g;

            return null;
        }

        /// <summary>Returns the display title of a group, or its folder name when it has no title.</summary>
        public string GroupTitle(string name) => Group(name) is { } g && !string.IsNullOrEmpty(g.title) ? g.title : name;

        /// <summary>
        /// Returns the position of a group in <see cref="groups"/>, or int.MaxValue for an unknown group so it sorts
        /// last.
        /// </summary>
        public int GroupIndex(string name)
        {
            for (int i = 0; i < groups.Count; i++)
                if (groups[i] != null && string.Equals(groups[i].name, name, StringComparison.Ordinal))
                    return i;

            return int.MaxValue;
        }

        /// <summary>Group order, then order inside the group, then name.</summary>
        public int Compare(ExampleSceneInfo a, ExampleSceneInfo b)
        {
            int c = GroupIndex(a.group).CompareTo(GroupIndex(b.group));
            if (c == 0)
                c = string.CompareOrdinal(a.group, b.group);

            if (c == 0)
                c = a.order.CompareTo(b.order);

            return c != 0 ? c : string.CompareOrdinal(a.name, b.name);
        }

        /// <summary>
        /// Returns the path of a scene in the build whose file name is <paramref name="name"/>, or an empty string when
        /// the build has none. When several build scenes share the name, the one inside a folder named after
        /// <paramref name="group"/> or its title wins, since imported samples sit in folders named after the title.
        /// </summary>
        public static string FindBuildScene(string name, string group)
        {
            if (string.IsNullOrEmpty(name))
                return "";

            string title = group != null && Instance ? Instance.GroupTitle(group) : group;
            string first = null;
            for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
            {
                string path = SceneUtility.GetScenePathByBuildIndex(i);
                if (!string.Equals(Path.GetFileNameWithoutExtension(path), name, StringComparison.Ordinal))
                    continue;

                if (group == null || InFolder(path, group) || InFolder(path, title))
                    return path;

                first ??= path;
            }

            return first ?? "";
        }

        private static bool InFolder(string path, string folder) => !string.IsNullOrEmpty(folder) && path.Contains("/" + folder + "/", StringComparison.Ordinal);

        // The Editor knows every scene in the project by GUID. A player has only the build scenes, which it knows by path.
        internal static string ResolveScene(string guid, string name, string group)
        {
#if UNITY_EDITOR
            return string.IsNullOrEmpty(guid) ? "" : UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
#else
            return FindBuildScene(name, group);
#endif
        }

        /// <summary>The text up to the first full stop that ends a sentence, which is ". " before a capital letter or digit.</summary>
        public static string FirstSentence(string text)
        {
            if (string.IsNullOrEmpty(text))
                return "";

            text = text.Trim();
            for (int i = 0; i < text.Length - 2; i++)
            {
                if (text[i] == '.' && text[i + 1] == ' ' && (char.IsUpper(text[i + 2]) || char.IsDigit(text[i + 2])))
                    return text.Substring(0, i + 1);

                if (text[i] == '\n')
                    return text.Substring(0, i).TrimEnd();
            }

            return text;
        }
    }
}
