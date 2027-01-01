using System;

namespace Jolt.Physics
{
    /// <summary>Replaced by <see cref="JoltLayerMask"/>, which it converts to implicitly.</summary>
    [Obsolete("Use JoltLayerMask.")]
    public readonly struct ObjectLayerMask
    {
        private readonly int _value;

        /// <summary>The mask bits. Bit N selects object layer N.</summary>
        public int Value => _value;

        /// <summary>True when the mask leaves out at least one layer, so a filter is needed.</summary>
        public bool HasValue => _value != ~0;

        /// <summary>A mask that selects every object layer.</summary>
        public static ObjectLayerMask All => new(~0);

        private ObjectLayerMask(int value)
        {
            _value = value;
        }

        /// <summary>Creates a mask from object layer bits.</summary>
        public static ObjectLayerMask FromMask(int value) => new(value);

        /// <summary>Creates a mask that selects the given object layers.</summary>
        public static ObjectLayerMask FromLayers(params ObjectLayer[] layers) => new(JoltLayerMask.FromLayers(layers).value);

        /// <summary>Creates a mask that selects one object layer.</summary>
        public static ObjectLayerMask FromLayer(ObjectLayer layer) => new(JoltLayerMask.FromLayer(layer).value);

        /// <summary>True when the mask selects <paramref name="layer"/>.</summary>
        public bool ShouldCollide(ObjectLayer layer) => ((JoltLayerMask)_value).Contains(layer);

        /// <summary>The 64-bit mask of Jolt's native filter.</summary>
        public ulong ToNativeMask() => (JoltLayerMask)_value;

        /// <summary>Object layer bits where bit N selects object layer N.</summary>
        public static implicit operator ObjectLayerMask(int mask) => new(mask);

        /// <summary>Converts to the <see cref="JoltLayerMask"/> with the same bits.</summary>
        public static implicit operator JoltLayerMask(ObjectLayerMask mask) => mask._value;
    }
}
