namespace Jolt.Physics
{
    /// <summary>Phase of a contact between two objects, matching Unity's Enter / Stay / Exit messages.</summary>
    public enum ContactPhase : byte
    {
        /// <summary>The objects started touching this step.</summary>
        Enter = 0,

        /// <summary>The objects were touching last step and still are.</summary>
        Stay = 1,

        /// <summary>The objects stopped touching, or one of them was removed or destroyed.</summary>
        Exit = 2,
    }
}
