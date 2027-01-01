using UnityEngine;

namespace Jolt.Physics.Examples
{
    /// <summary>
    /// Colors this object's renderers without creating material assets, so the example scenes work with any render
    /// pipeline. A MaterialPropertyBlock sets both the URP and HDRP <c>_BaseColor</c> and the built-in <c>_Color</c>.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Jolt/Examples/Example Tint")]
    public class ExampleTint : MonoBehaviour
    {
        /// <summary>The color given to every renderer on this GameObject.</summary>
        public Color color = Color.white;

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColor = Shader.PropertyToID("_Color");
        private static MaterialPropertyBlock _block;

        private void OnEnable() => Apply();
        private void OnValidate() => Apply();

        /// <summary>
        /// Sets <see cref="color"/> on the renderers again. Call it after changing the color from a script.
        /// </summary>
        public void Apply()
        {
            _block ??= new MaterialPropertyBlock();
            foreach (Renderer r in GetComponents<Renderer>())
            {
                r.GetPropertyBlock(_block);
                _block.SetColor(BaseColor, color);
                _block.SetColor(LegacyColor, color);
                r.SetPropertyBlock(_block);
            }
        }
    }
}
