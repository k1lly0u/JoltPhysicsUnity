namespace Jolt.Physics
{
    /// <summary>
    /// How a body's Transform is updated between physics steps, like <c>Rigidbody.interpolation</c>.
    /// </summary>
    public enum BodyInterpolation
    {
        /// <summary>The Transform is set to the simulated pose after every physics step.</summary>
        None = 0,

        /// <summary>
        /// The Transform is set once per frame, before Update, to a blend of the previous and the latest step's
        /// pose. Motion is smooth at any frame rate, but the rendered pose lags the simulation by up to one step.
        /// </summary>
        Interpolate = 1,
    }

    /// <summary>Managed checks on <see cref="BodyID"/> values, so hot paths and field initializers avoid a native call.</summary>
    internal static class JoltBodyIDs
    {
        /// <summary>Jolt's <c>BodyID::cInvalidBodyID</c>.</summary>
        public const uint InvalidValue = 0xffffffff;

        public static BodyID Invalid => new BodyID(InvalidValue);

        public static bool IsInvalid(BodyID id) => id.Id == InvalidValue;
    }
}
