using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Layer name helpers that return plain <c>int</c> masks. <see cref="JoltLayerMask"/> is the main way to build query
    /// masks, with <see cref="JoltLayerMask.GetMask"/> and <see cref="JoltLayerMask.FromLayerMask"/>. These forward to it
    /// and are kept for code that stores masks as <c>int</c>. An <c>int</c> mask converts to <see cref="JoltLayerMask"/>
    /// implicitly.
    /// </summary>
    public static class JoltLayers
    {
        /// <summary>Name of Unity's built-in layer 0.</summary>
        public const string UnityDefaultLayerName = JoltLayerMask.UnityDefaultLayerName;

        /// <summary>The object layer named <paramref name="layerName"/>, or -1 when there is none, like <c>LayerMask.NameToLayer</c>.</summary>
        public static int NameToLayer(string layerName) => JoltLayerMask.NameToLayer(layerName);

        /// <summary>The name of object layer <paramref name="layer"/>, or an empty string when it does not exist, like <c>LayerMask.LayerToName</c>.</summary>
        public static string LayerToName(int layer) => JoltLayerMask.LayerToName(layer);

        /// <summary>The bits of <see cref="JoltLayerMask.GetMask"/>.</summary>
        public static int GetMask(params string[] layerNames) => JoltLayerMask.GetMask(layerNames).value;

        /// <summary>The bits of <see cref="JoltLayerMask.FromUnityLayer"/>.</summary>
        public static int FromUnityLayer(int unityLayer) => JoltLayerMask.FromUnityLayer(unityLayer).value;

        /// <summary>The bits of <see cref="JoltLayerMask.FromLayerMask"/>.</summary>
        public static int FromLayerMask(LayerMask unityMask) => JoltLayerMask.FromLayerMask(unityMask).value;
    }
}
