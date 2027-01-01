using System;
using System.Text;
using Jolt.Physics.Configuration;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// A query layer mask over Jolt object layers where bit N selects object layer N, the Jolt counterpart of Unity's
    /// <c>LayerMask</c>. Every query, <see cref="PhysicsTraceBuilder.WithLayerMask"/> and the vehicle wheel filter take one.
    /// The object layers are set in Project Settings > Jolt Physics. There are at most 32, so the mask is 32 bits.
    /// <para>Build one from layer names with <see cref="GetMask"/>, like <c>LayerMask.GetMask</c>. A Unity layer maps to
    /// the object layer of the same name, and "Default" selects the configuration's Default Static and Default Moving
    /// layers. An <c>int</c> converts implicitly as object layer bits, so <c>~0</c> and <c>1 &lt;&lt; layer</c> keep
    /// working. A Unity <c>LayerMask</c> does not convert because its bits are Unity layer numbers. Use
    /// <see cref="FromLayerMask"/> instead, which maps each Unity layer by name.</para>
    /// <para><c>default</c> is <see cref="Everything"/>, the default of every query, and <see cref="Nothing"/> selects no
    /// layer. Object layers 32 and up are only selected by <see cref="Everything"/>.</para>
    /// <para>Names resolve against <see cref="JoltPhysics.Configuration"/>, so build masks once in Awake or Start, not
    /// every query. A serialized field also works and shows as a layer dropdown in the inspector.</para>
    /// </summary>
    [Serializable]
    public struct JoltLayerMask : IEquatable<JoltLayerMask>
    {
        /// <summary>Name of Unity's built-in layer 0, which maps to the default static and moving object layers.</summary>
        public const string UnityDefaultLayerName = "Default";

        // Stored inverted so that default(JoltLayerMask), an unset field and an omitted query argument mean Everything.
        [SerializeField]
        private uint m_ExcludedBits;

        private JoltLayerMask(int bits) => m_ExcludedBits = ~(uint)bits;

        /// <summary>The mask bits. Bit N selects object layer N, and -1 or ~0 is every layer.</summary>
        public int value
        {
            readonly get => (int)~m_ExcludedBits;
            set => m_ExcludedBits = ~(uint)value;
        }

        /// <summary>Selects every object layer, also those above 31. Same as <c>default</c>.</summary>
        public static JoltLayerMask Everything => default;

        /// <summary>Selects no object layer.</summary>
        public static JoltLayerMask Nothing => new(0);

        /// <summary>True for <see cref="Everything"/>. Queries then skip the layer filter.</summary>
        public readonly bool IsEverything => m_ExcludedBits == 0;

        /// <summary>True when the mask selects object layer <paramref name="layer"/>.</summary>
        public readonly bool Contains(int layer)
            => layer is >= 0 and < 32 ? (value & (1 << layer)) != 0 : layer >= 32 && IsEverything;

        /// <summary>True when the mask selects <paramref name="layer"/>.</summary>
        public readonly bool Contains(ObjectLayer layer)
            => layer.Value < 32 ? Contains((int)layer.Value) : IsEverything;

        #region Conversions and operators

        /// <summary>Object layer bits where bit N selects object layer N. A Unity <c>LayerMask</c> does not convert.</summary>
        public static implicit operator JoltLayerMask(int bits) => new(bits);

        /// <summary>The 64-bit mask of Jolt's native filter. <see cref="Everything"/> also selects layers 32 to 63.</summary>
        public static implicit operator ulong(JoltLayerMask mask) => mask.IsEverything ? ulong.MaxValue : (uint)mask.value;

        /// <summary>Selects the layers of either mask.</summary>
        public static JoltLayerMask operator |(JoltLayerMask a, JoltLayerMask b) => new(a.value | b.value);

        /// <summary>Selects only the layers both masks share.</summary>
        public static JoltLayerMask operator &(JoltLayerMask a, JoltLayerMask b) => new(a.value & b.value);

        /// <summary>
        /// Selects the layers the mask does not. <c>~Everything</c> is <see cref="Nothing"/> and <c>~Nothing</c> is
        /// <see cref="Everything"/>.
        /// </summary>
        public static JoltLayerMask operator ~(JoltLayerMask a) => new(~a.value);

        /// <summary>True when both masks select the same layers.</summary>
        public static bool operator ==(JoltLayerMask a, JoltLayerMask b) => a.m_ExcludedBits == b.m_ExcludedBits;

        /// <summary>True when the masks select different layers.</summary>
        public static bool operator !=(JoltLayerMask a, JoltLayerMask b) => a.m_ExcludedBits != b.m_ExcludedBits;

        /// <summary>True when both masks select the same layers.</summary>
        public readonly bool Equals(JoltLayerMask other) => m_ExcludedBits == other.m_ExcludedBits;
        public override readonly bool Equals(object obj) => obj is JoltLayerMask other && Equals(other);
        public override readonly int GetHashCode() => (int)m_ExcludedBits;

        #endregion

        #region Layer names

        /// <summary>
        /// A mask selecting the named layers, like <c>LayerMask.GetMask</c>. Each name is an object layer name or a Unity
        /// layer name. "Default" also selects the default static and moving layers. Unknown names add nothing.
        /// </summary>
        public static JoltLayerMask GetMask(params string[] layerNames)
        {
            if (layerNames == null)
                return Nothing;

            JoltConfiguration config = Jolt.Configuration;
            int mask = 0;
            foreach (string name in layerNames)
                mask |= MaskOfName(config, name);
            return new JoltLayerMask(mask);
        }

        /// <summary>
        /// Converts the Unity layer bits of a <c>LayerMask</c> to object layer bits, mapping each Unity layer by name.
        /// An unnamed Unity layer N maps to an object layer called "Layer N". Everything stays Everything.
        /// </summary>
        public static JoltLayerMask FromLayerMask(LayerMask unityMask)
        {
            int bits = unityMask.value;
            if (bits == ~0)
                return Everything;

            JoltConfiguration config = Jolt.Configuration;
            int mask = 0;
            for (int unityLayer = 0; unityLayer < 32; unityLayer++)
            {
                if ((bits & (1 << unityLayer)) != 0)
                    mask |= MaskOfName(config, UnityLayerName(unityLayer));
            }
            return new JoltLayerMask(mask);
        }

        /// <summary>The mask for the bodies on Unity layer <paramref name="unityLayer"/>, 0 to 31, mapped by name.</summary>
        public static JoltLayerMask FromUnityLayer(int unityLayer)
            => new(unityLayer is >= 0 and < 32 ? MaskOfName(Jolt.Configuration, UnityLayerName(unityLayer)) : 0);

        /// <summary>The object layer named <paramref name="layerName"/>, or -1 when there is none, like <c>LayerMask.NameToLayer</c>.</summary>
        public static int NameToLayer(string layerName) => NameToLayer(Jolt.Configuration, layerName);

        /// <summary>The name of object layer <paramref name="layer"/>, or an empty string when it does not exist, like <c>LayerMask.LayerToName</c>.</summary>
        public static string LayerToName(int layer)
        {
            PhysicsObjectLayer[] layers = ObjectLayers(Jolt.Configuration);
            return layer >= 0 && layer < layers.Length ? layers[layer].Name ?? string.Empty : string.Empty;
        }

        /// <summary>"Everything", "Nothing", or the selected object layer names joined with " | ".</summary>
        public override readonly string ToString()
        {
            if (IsEverything)
                return "Everything";

            int bits = value;
            if (bits == 0)
                return "Nothing";

            PhysicsObjectLayer[] layers;
            try
            {
                layers = ObjectLayers(Jolt.Configuration);
            }
            catch (UnityException)
            {
                // Off the main thread the configuration cannot be loaded.
                layers = Array.Empty<PhysicsObjectLayer>();
            }

            StringBuilder text = new StringBuilder();
            for (int layer = 0; layer < 32; layer++)
            {
                if ((bits & (1 << layer)) == 0)
                    continue;

                if (text.Length > 0)
                    text.Append(" | ");

                string name = layer < layers.Length ? layers[layer].Name : null;
                text.Append(string.IsNullOrEmpty(name) ? $"Layer {layer}" : name);
            }
            return text.ToString();
        }

        // Same naming as the editor's layer mapping. An unnamed Unity layer N maps to an object layer called "Layer N".
        private static string UnityLayerName(int unityLayer)
        {
            string name = LayerMask.LayerToName(unityLayer);
            return string.IsNullOrEmpty(name) ? $"Layer {unityLayer}" : name;
        }

        private static int MaskOfName(JoltConfiguration config, string name)
        {
            if (string.IsNullOrEmpty(name))
                return 0;

            int mask = Bit(NameToLayer(config, name));
            if (name == UnityDefaultLayerName && config)
                mask |= Bit((int)config.DefaultStaticLayer) | Bit((int)config.DefaultMovingLayer);

            return mask;
        }

        private static int NameToLayer(JoltConfiguration config, string layerName)
        {
            if (string.IsNullOrEmpty(layerName))
                return -1;

            return Array.FindIndex(ObjectLayers(config), l => l.Name == layerName);
        }

        private static PhysicsObjectLayer[] ObjectLayers(JoltConfiguration config)
            => (config ? config.PhysicsLayers?.objectLayers : null) ?? Array.Empty<PhysicsObjectLayer>();

        // C# masks shift counts to 5 bits, so 1 << 33 would silently select layer 1.
        private static int Bit(int layer) => layer is >= 0 and < 32 ? 1 << layer : 0;

        internal static JoltLayerMask FromLayer(ObjectLayer layer) => new(Bit(layer.Value < 32 ? (int)layer.Value : -1));

        internal static JoltLayerMask FromLayers(ObjectLayer[] layers)
        {
            int bits = 0;
            if (layers != null)
            {
                foreach (ObjectLayer layer in layers)
                    bits |= FromLayer(layer).value;
            }

            return new JoltLayerMask(bits);
        }

        #endregion
    }
}
