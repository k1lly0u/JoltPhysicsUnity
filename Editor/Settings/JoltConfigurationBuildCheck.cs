using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Makes sure players ship the project configuration. A player only finds it as Resources/JoltConfiguration.
    /// Without it, scenes with no Jolt object run with default layers and settings.
    /// </summary>
    internal sealed class JoltConfigurationBuildCheck : IPreprocessBuildWithReport
    {
        /// <summary>Order among Unity's build processors. 0 runs with the default order.</summary>
        public int callbackOrder => 0;

        /// <summary>
        /// Creates the default project configuration in Resources when there is none, so the player finds it.
        /// </summary>
        public void OnPreprocessBuild(BuildReport report)
        {
            if (JoltProjectSettings.FindProjectConfiguration())
                return;

            if (JoltProjectSettings.FindConfigurationPaths().Count > 0)
            {
                Debug.LogWarning("[Jolt] No configuration named 'JoltConfiguration' in a Resources folder, so scenes without a Jolt " +
                                 "object will use default layers in the player. A default one is being created at " +
                                 $"{JoltProjectSettings.DefaultAssetPath}; edit it in Project Settings > Jolt Physics.");
            }

            JoltProjectSettings.GetOrCreateProjectConfiguration();
        }
    }
}
