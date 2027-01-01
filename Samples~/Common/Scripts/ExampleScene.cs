using UnityEngine;
using UnityEngine.SceneManagement;

namespace Jolt.Physics.Examples
{
    /// <summary>
    /// One per example scene. Holds what the HUD shows, which is the title, what to look at and the scene-specific
    /// controls, and handles the keys every example shares.
    /// <para>R reloads the scene, F1 toggles the Jolt debug renderer and H hides the HUD.</para>
    /// <para>The package's test bench builds a second copy of every example with an extra component that counts the
    /// physics steps and decides the scene's checks. The scenes users open from the example menu have no checks.</para>
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Example Scene")]
    public class ExampleScene : MonoBehaviour
    {
        /// <summary>Title shown at the top of the HUD.</summary>
        [Header("Info")]
        public string title = "Example";

        /// <summary>What happens in the scene and what to look at.</summary>
        [TextArea(2, 6), Tooltip("What happens and what to look at.")]
        public string description;

        /// <summary>
        /// Controls that only this scene has. The HUD adds the camera controls and the R, F1 and H keys itself.
        /// </summary>
        [TextArea(1, 4), Tooltip("Scene-specific controls. The HUD lists the camera controls and the R, F1 and H keys itself.")]
        public string controls;

        /// <summary>The example scene that was enabled last, which is the one being shown.</summary>
        public static ExampleScene Active { get; private set; }

        /// <summary>
        /// True while the scene runs under the test bench, either from the PlayMode tests or from a test bench scene
        /// opened by hand. Scripts that normally wait for the user, such as a car or a character, should then drive
        /// themselves so the checks have something to measure.
        /// </summary>
        public static bool IsAutomatedRun { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Active = null;
            IsAutomatedRun = false;
        }

        #region Lifecycle

        private void OnEnable() => Active = this;

        private void OnDisable()
        {
            if (Active == this)
                Active = null;
        }

        private void Update()
        {
            if (ExampleInput.GetKeyDown(KeyCode.R))
                Reload();

            if (ExampleInput.GetKeyDown(KeyCode.F1))
                ToggleDebugRenderer();
        }

        #endregion

        #region Controls

        /// <summary>Loads this scene again from disk. Bound to the R key.</summary>
        public void Reload()
        {
            Scene scene = gameObject.scene;
#if UNITY_EDITOR
            // Works for scenes that are not in the build settings.
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene(scene.name);
#endif
        }

        /// <summary>Turns the scene's <see cref="JoltDebugRenderer"/> on or off. Bound to the F1 key.</summary>
        public void ToggleDebugRenderer()
        {
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
                foreach (JoltDebugRenderer r in root.GetComponentsInChildren<JoltDebugRenderer>(true))
                    r.enabled = !r.enabled;
        }

        #endregion
    }
}
