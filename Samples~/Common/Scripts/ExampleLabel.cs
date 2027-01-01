using System.Collections.Generic;
using UnityEngine;

namespace Jolt.Physics.Examples
{
    /// <summary>A text label that <see cref="ExampleHud"/> draws above this object in the game view, used to name a station.</summary>
    [AddComponentMenu("Jolt/Examples/Example Label")]
    public class ExampleLabel : MonoBehaviour
    {
        /// <summary>The text to show.</summary>
        public string text;
        /// <summary>World space offset from this object's position to the label, in metres.</summary>
        public Vector3 offset = new(0f, 1f, 0f);
        /// <summary>Text color.</summary>
        public Color color = Color.white;

        internal static readonly List<ExampleLabel> All = new();

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => All.Clear();
    }
}
