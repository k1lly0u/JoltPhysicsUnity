using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// The Tools > Jolt > Convert window. It first lists what the PhysX to Jolt conversion would change as a dry run,
    /// then converts.
    /// </summary>
    internal sealed class PhysXConverterWindow : EditorWindow
    {
        private enum Scope
        {
            Scene,
            SelectedObjects,
            Prefabs,
        }

        private const string MenuRoot = "Tools/Jolt/";

        [SerializeField] private Scope scope;
        [SerializeField] private List<string> prefabPaths = new();
        [SerializeField] private List<GameObject> selectedObjects = new();
        [SerializeField] private PhysXComponentHandling handling = PhysXComponentHandling.Remove;
        [SerializeField] private bool mapLayers = true;
        [SerializeField] private bool createMaterials = true;

        private List<ConversionEntry> _entries = new();
        private bool _converted;
        private Vector2 _scroll;
        private bool _showSupported = true, _showPartial = true, _showUnsupported = true, _showSkipped = true;

        #region Menu

        [MenuItem(MenuRoot + "Convert Scene (PhysX to Jolt)...", false, 100)]
        private static void ConvertScene() => Open(Scope.Scene, null, null);

        [MenuItem(MenuRoot + "Convert Selected GameObjects (PhysX to Jolt)...", false, 101)]
        private static void ConvertSelection()
            => Open(Scope.SelectedObjects, Selection.GetFiltered<GameObject>(SelectionMode.TopLevel | SelectionMode.ExcludePrefab | SelectionMode.Editable).ToList(), null);

        [MenuItem(MenuRoot + "Convert Selected GameObjects (PhysX to Jolt)...", true)]
        private static bool ConvertSelectionValidate()
            => Selection.GetFiltered<GameObject>(SelectionMode.TopLevel | SelectionMode.ExcludePrefab | SelectionMode.Editable).Length > 0;

        [MenuItem(MenuRoot + "Convert Selected Prefabs (PhysX to Jolt)...", false, 102)]
        private static void ConvertPrefabs() => Open(Scope.Prefabs, null, FindSelectedPrefabs());

        [MenuItem(MenuRoot + "Convert Selected Prefabs (PhysX to Jolt)...", true)]
        private static bool ConvertPrefabsValidate() => FindSelectedPrefabs().Count > 0;

        [MenuItem(MenuRoot + "Project Settings...", false, 200)]
        private static void OpenSettings() => JoltSettingsProvider.Open();

        private static List<string> FindSelectedPrefabs()
        {
            HashSet<string> paths = new();
            List<string> folders = new();
            foreach (Object o in Selection.GetFiltered<Object>(SelectionMode.Assets))
            {
                string path = AssetDatabase.GetAssetPath(o);
                if (string.IsNullOrEmpty(path))
                    continue;

                if (AssetDatabase.IsValidFolder(path))
                    folders.Add(path);
                else if (path.EndsWith(".prefab"))
                    paths.Add(path);
            }

            if (folders.Count > 0)
            {
                foreach (string guid in AssetDatabase.FindAssets("t:Prefab", folders.ToArray()))
                    paths.Add(AssetDatabase.GUIDToAssetPath(guid));
            }

            // Base prefabs before their variants, so a variant inherits the converted components instead of adding its own.
            return paths.Where(p => !p.StartsWith("Packages/"))
                .OrderBy(p => PrefabUtility.GetPrefabAssetType(AssetDatabase.LoadAssetAtPath<GameObject>(p)) == PrefabAssetType.Variant ? 1 : 0)
                .ThenBy(p => p)
                .ToList();
        }

        private static void Open(Scope scope, List<GameObject> objects, List<string> prefabs)
        {
            PhysXConverterWindow window = GetWindow<PhysXConverterWindow>(true, "PhysX to Jolt", true);
            window.minSize = new Vector2(720f, 420f);
            window.scope = scope;
            window.selectedObjects = objects ?? new List<GameObject>();
            window.prefabPaths = prefabs ?? new List<string>();
            window.Analyze();
        }

        #endregion

        #region Run

        private ConversionOptions Options => new()
        {
            Handling = handling,
            MapLayers = mapLayers,
            CreateMaterials = createMaterials,
        };

        private void Analyze()
        {
            _converted = false;
            _entries = Run(apply: false);
        }

        private List<ConversionEntry> Run(bool apply)
        {
            switch (scope)
            {
                case Scope.Scene:
                {
                    Scene scene = SceneManager.GetActiveScene();
                    return RunOnObjects(scene.GetRootGameObjects(), apply, "Convert scene to Jolt");
                }
                case Scope.SelectedObjects:
                    return RunOnObjects(selectedObjects.Where(o => o).ToArray(), apply, "Convert selection to Jolt");
                default:
                    return RunOnPrefabs(apply);
            }
        }

        private List<ConversionEntry> RunOnObjects(GameObject[] roots, bool apply, string undoName)
        {
            if (!apply)
                return PhysXToJoltConverter.Run(roots, Options, false);

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(undoName);
            List<ConversionEntry> result = PhysXToJoltConverter.Run(roots, Options, true);
            Undo.CollapseUndoOperations(group);

            foreach (GameObject root in roots)
                if (root)
                    EditorSceneManager.MarkSceneDirty(root.scene);

            return result;
        }

        private List<ConversionEntry> RunOnPrefabs(bool apply)
        {
            List<ConversionEntry> all = new();
            for (int i = 0; i < prefabPaths.Count; i++)
            {
                string path = prefabPaths[i];
                if (EditorUtility.DisplayCancelableProgressBar("PhysX to Jolt", path, (float)i / prefabPaths.Count))
                    break;

                GameObject contents = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    List<ConversionEntry> entries = PhysXToJoltConverter.Run(new[] { contents }, Options, apply);
                    foreach (ConversionEntry e in entries)
                    {
                        e.ObjectPath = $"{path}: {e.ObjectPath}";
                        e.GameObject = null; // The prefab contents are unloaded below.
                    }

                    all.AddRange(entries);

                    if (apply && entries.Any(e => e.Status is ConversionStatus.Supported or ConversionStatus.Partial))
                        PrefabUtility.SaveAsPrefabAsset(contents, path);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(contents);
                }
            }

            EditorUtility.ClearProgressBar();
            return all;
        }

        private void Convert()
        {
            if (scope == Scope.Prefabs && !EditorUtility.DisplayDialog("Convert prefabs",
                    $"Convert {prefabPaths.Count} prefab asset(s)? Prefab assets are saved directly and cannot be undone with Edit > Undo. " +
                    "Use version control or a backup.", "Convert", "Cancel"))
                return;

            _entries = Run(apply: true);
            _converted = true;
            AssetDatabase.SaveAssets();
        }

        #endregion

        #region GUI

        private void OnGUI()
        {
            DrawHeader();

            EditorGUILayout.Space(4f);
            DrawOptions();

            EditorGUILayout.Space(4f);
            DrawSummary();
            DrawEntries();

            EditorGUILayout.Space(4f);
            DrawButtons();
        }

        private void DrawHeader()
        {
            string what = scope switch
            {
                Scope.Scene => $"Scene '{SceneManager.GetActiveScene().name}' (all GameObjects)",
                Scope.SelectedObjects => $"{selectedObjects.Count(o => o)} selected GameObject(s) and their children",
                _ => $"{prefabPaths.Count} prefab asset(s)",
            };

            EditorGUILayout.LabelField(_converted ? "Converted" : "Dry run: nothing has changed yet", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Scope", what);

            if (scope == Scope.Prefabs && prefabPaths.Count > 0)
                EditorGUILayout.LabelField(" ", string.Join(", ", prefabPaths.Take(4)) + (prefabPaths.Count > 4 ? ", ..." : ""), EditorStyles.miniLabel);
        }

        private void DrawOptions()
        {
            using (new EditorGUI.DisabledScope(_converted))
            {
                EditorGUI.BeginChangeCheck();

                handling = (PhysXComponentHandling)EditorGUILayout.EnumPopup(new GUIContent("PhysX Components",
                    "Remove: delete Rigidbody / Collider / Joint / CharacterController once converted.\n" +
                    "Disable: disable colliders and character controllers, make rigidbodies kinematic without gravity.\n" +
                    "Keep: leave them (PhysX keeps simulating them too)."), handling);

                mapLayers = EditorGUILayout.Toggle(new GUIContent("Map Unity Layers",
                    "Objects on a Unity layer other than Default get a Jolt object layer of the same name, with collisions " +
                    "copied from Unity's Layer Collision Matrix."), mapLayers);

                createMaterials = EditorGUILayout.Toggle(new GUIContent("Create Physics Materials",
                    "Create a Jolt Physics Material asset next to each PhysicsMaterial used (friction, bounciness, combine modes)."), createMaterials);

                if (EditorGUI.EndChangeCheck())
                    Analyze();
            }
        }

        private void DrawSummary()
        {
            int Count(ConversionStatus s) => _entries.Count(e => e.Status == s);
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                _showSupported = GUILayout.Toggle(_showSupported, $"Supported ({Count(ConversionStatus.Supported)})", EditorStyles.toolbarButton);
                _showPartial = GUILayout.Toggle(_showPartial, $"Partial ({Count(ConversionStatus.Partial)})", EditorStyles.toolbarButton);
                _showUnsupported = GUILayout.Toggle(_showUnsupported, $"Unsupported ({Count(ConversionStatus.Unsupported)})", EditorStyles.toolbarButton);
                _showSkipped = GUILayout.Toggle(_showSkipped, $"Skipped ({Count(ConversionStatus.Skipped)})", EditorStyles.toolbarButton);
                GUILayout.FlexibleSpace();

                if (GUILayout.Button("Copy Report", EditorStyles.toolbarButton))
                    EditorGUIUtility.systemCopyBuffer = BuildReport();
            }

            if (_entries.Count == 0)
                EditorGUILayout.HelpBox("No PhysX components found.", MessageType.Info);
        }

        private void DrawEntries()
        {
            using EditorGUILayout.ScrollViewScope scroll = new(_scroll);
            _scroll = scroll.scrollPosition;

            GUIStyle wrap = new(EditorStyles.miniLabel) { wordWrap = true };
            foreach (ConversionEntry e in _entries)
            {
                bool show = e.Status switch
                {
                    ConversionStatus.Supported => _showSupported,
                    ConversionStatus.Partial => _showPartial,
                    ConversionStatus.Unsupported => _showUnsupported,
                    _ => _showSkipped,
                };

                if (!show)
                    continue;

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label(StatusIcon(e.Status), GUILayout.Width(20f), GUILayout.Height(18f));
                        if (GUILayout.Button(e.ObjectPath, EditorStyles.linkLabel) && e.GameObject)
                        {
                            Selection.activeGameObject = e.GameObject;
                            EditorGUIUtility.PingObject(e.GameObject);
                        }

                        GUILayout.FlexibleSpace();
                        GUILayout.Label($"{e.Source}  →  {e.Target}", EditorStyles.boldLabel);
                    }

                    if (!string.IsNullOrEmpty(e.Note))
                        EditorGUILayout.LabelField(e.Note, wrap);
                }
            }
        }

        private void DrawButtons()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(_converted ? "Analyze Again" : "Refresh", GUILayout.Height(26f)))
                    Analyze();

                using (new EditorGUI.DisabledScope(_converted || !_entries.Any(e => e.Status is ConversionStatus.Supported or ConversionStatus.Partial)))
                {
                    if (GUILayout.Button("Convert", GUILayout.Height(26f)))
                        Convert();
                }
            }

            if (_converted && scope != Scope.Prefabs)
                EditorGUILayout.HelpBox("Done. Edit > Undo reverts the whole conversion. Enter play mode to check the result.", MessageType.Info);
        }

        private static GUIContent StatusIcon(ConversionStatus status) => status switch
        {
            ConversionStatus.Supported => EditorGUIUtility.IconContent("TestPassed"),
            ConversionStatus.Partial => EditorGUIUtility.IconContent("console.warnicon.sml"),
            ConversionStatus.Unsupported => EditorGUIUtility.IconContent("console.erroricon.sml"),
            _ => EditorGUIUtility.IconContent("console.infoicon.sml"),
        };

        private string BuildReport()
        {
            StringBuilder sb = new();
            sb.AppendLine("Status\tObject\tPhysX\tJolt\tNote");
            foreach (ConversionEntry e in _entries)
                sb.AppendLine($"{e.Status}\t{e.ObjectPath}\t{e.Source}\t{e.Target}\t{e.Note}");

            return sb.ToString();
        }

        #endregion
    }
}
