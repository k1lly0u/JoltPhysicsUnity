using UnityEngine;

namespace Jolt.Physics.Examples
{
    /// <summary>
    /// Lets a component on the same GameObject as the <see cref="ExampleHud"/> add its own lines to the bottom of the
    /// HUD panel. The test bench uses it to show the step count and the check results.
    /// </summary>
    public interface IExampleHudSection
    {
        /// <summary>Draws the section with GUILayout calls inside the HUD panel. <paramref name="text"/> is the HUD's small text style.</summary>
        void OnHudGUI(GUIStyle text);
    }
}
