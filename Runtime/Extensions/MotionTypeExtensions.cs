namespace Jolt.Physics
{
    /// <summary>
    /// Extension methods for Jolt's <see cref="MotionType"/>.
    /// </summary>
    public static class MotionTypeExtensions
    {
        /// <summary>
        /// True for kinematic and dynamic bodies, the motion types that can move and so need their pose copied
        /// between Jolt and the Transform. Static bodies never move and return false.
        /// </summary>
        public static bool ShouldSync(this MotionType motionType) => motionType is MotionType.Kinematic or MotionType.Dynamic;
    }
}