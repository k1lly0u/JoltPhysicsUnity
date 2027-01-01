using UnityEngine;
using UnityEngine.SceneManagement;

namespace Jolt.Physics.Examples
{
    /// <summary>
    /// Loads example scenes and the <see cref="ExampleMenu"/> scene by project path. In the Editor this works for any
    /// scene in the project without Build Settings. In a player the scene must be in the build, which Tools > Jolt > Examples >
    /// Add Example Scenes To Build Settings takes care of. Loading replaces the current scene. Its bodies leave the Jolt
    /// world as it unloads, and the next scene's Jolt component starts a fresh world.
    /// </summary>
    public static class ExampleNavigation
    {
        private static AsyncOperation _pending;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _pending = null;

        /// <summary>True while a scene started by <see cref="Load(string, LoadSceneMode)"/> is still loading.</summary>
        public static bool IsLoading => _pending != null && !_pending.isDone;

        /// <summary>True when the registry lists a menu scene that can be loaded.</summary>
        public static bool MenuAvailable => ExampleRegistry.Instance is { } r && r.HasMenu;

        /// <summary>True when the scene at <paramref name="scenePath"/> can be loaded right now.</summary>
        public static bool CanLoad(string scenePath)
        {
            if (string.IsNullOrEmpty(scenePath))
                return false;

#if UNITY_EDITOR
            return !string.IsNullOrEmpty(UnityEditor.AssetDatabase.AssetPathToGUID(scenePath, UnityEditor.AssetPathToGUIDOptions.OnlyExistingAssets));
#else
            return SceneUtility.GetBuildIndexByScenePath(scenePath) >= 0;
#endif
        }

        /// <summary>Loads the menu scene. Returns null when there is none, which <see cref="MenuAvailable"/> tells.</summary>
        public static AsyncOperation LoadMenu()
        {
            ExampleRegistry registry = ExampleRegistry.Instance;
            if (!registry || !registry.HasMenu)
            {
                Debug.LogWarning("[Jolt Examples] There is no example menu scene to go back to.");
                return null;
            }

            return Load(registry.MenuScenePath);
        }

        /// <summary>Loads <paramref name="scene"/> in place of the current scene.</summary>
        public static AsyncOperation Load(ExampleSceneInfo scene) => scene != null ? Load(scene.ScenePath) : null;

        /// <summary>
        /// Loads the scene at <paramref name="scenePath"/> in place of the current scene, or next to it with
        /// <see cref="LoadSceneMode.Additive"/>. Calls while that load is still running are ignored and return null,
        /// so a key press and a button click do not load twice.
        /// </summary>
        public static AsyncOperation Load(string scenePath, LoadSceneMode mode = LoadSceneMode.Single)
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("[Jolt Examples] Example scenes are loaded in play mode only.");
                return null;
            }

            if (!CanLoad(scenePath))
            {
                Debug.LogWarning($"[Jolt Examples] Cannot load '{scenePath}': it is not in the project or not in the build " +
                                 "(Tools > Jolt > Examples > Add Example Scenes To Build Settings).");

                return null;
            }

            if (IsLoading)
                return null;

#if UNITY_EDITOR
            _pending = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(scenePath, new LoadSceneParameters(mode));
#else
            _pending = SceneManager.LoadSceneAsync(scenePath, mode);
#endif
            return _pending;
        }
    }
}
