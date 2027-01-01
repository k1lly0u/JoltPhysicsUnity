namespace Jolt.Physics
{
    /// <summary>
    /// How the friction or bounciness of two touching surfaces is combined, like Unity's PhysicsMaterialCombine.
    /// It is named differently so files that use both UnityEngine and Jolt.Physics do not clash.
    /// When the two surfaces use different modes the higher one wins, in the order Average, Minimum, Multiply, Maximum.
    /// </summary>
    public enum JoltMaterialCombine : byte
    {
        /// <summary>(a + b) / 2</summary>
        Average = 0,

        /// <summary>min(a, b)</summary>
        Minimum = 1,

        /// <summary>a * b</summary>
        Multiply = 2,

        /// <summary>max(a, b)</summary>
        Maximum = 3,
    }
}
