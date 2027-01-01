using UnityEngine;

namespace Jolt.Physics.Examples.Shapes
{
    /// <summary>Colors each submesh of this object's renderer, one color per material slot, without material assets.</summary>
    [ExecuteAlways]
    public class SubmeshColors : MonoBehaviour
    {
        /// <summary>One color per material slot, in order.</summary>
        public Color[] colors = { Color.white };

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColor = Shader.PropertyToID("_Color");
        private static MaterialPropertyBlock _block;

        private void OnEnable() => Apply();
        private void OnValidate() => Apply();

        /// <summary>
        /// Sets the colors on the renderer again. Call it after changing <see cref="colors"/> from a script.
        /// </summary>
        public void Apply()
        {
            if (!TryGetComponent(out Renderer r) || colors == null)
                return;

            _block ??= new MaterialPropertyBlock();
            int slots = r.sharedMaterials.Length;
            for (int i = 0; i < slots && i < colors.Length; i++)
            {
                _block.Clear();
                _block.SetColor(BaseColor, colors[i]);
                _block.SetColor(LegacyColor, colors[i]);
                r.SetPropertyBlock(_block, i);
            }
        }
    }
}
