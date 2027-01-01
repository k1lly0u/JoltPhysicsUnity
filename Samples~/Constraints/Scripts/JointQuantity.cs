namespace Jolt.Physics.Examples.Constraints
{
    /// <summary>A readout of a joint, shown by <see cref="JointReadout"/> and checked by the test bench.</summary>
    public enum JointQuantity
    {
        /// <summary>
        /// Hinge Angle in degrees, Slider Position in metres, Path PathFraction, Distance CurrentDistance in metres or
        /// Pulley CurrentLength in metres.
        /// </summary>
        Value,

        /// <summary>CurrentForce in N.</summary>
        Force,

        /// <summary>CurrentTorque in N m.</summary>
        Torque,

        /// <summary>Twist in degrees around the constraint X axis, from the swing twist or six DOF CurrentRotation.</summary>
        Twist,

        /// <summary>Angle in degrees the constraint X axis swung, from the swing twist or six DOF CurrentRotation.</summary>
        Swing,

        /// <summary>Rotation in degrees around constraint Y, from the six DOF CurrentRotation.</summary>
        RotationY,

        /// <summary>Rotation in degrees around constraint Z, from the six DOF CurrentRotation.</summary>
        RotationZ,

        /// <summary>Six DOF CurrentTranslation.x in metres.</summary>
        TranslationX,

        /// <summary>Six DOF CurrentTranslation.y in metres.</summary>
        TranslationY,

        /// <summary>Six DOF CurrentTranslation.z in metres.</summary>
        TranslationZ,

        /// <summary>Path fraction travelled since the start, counting laps of a looping path. Negative means backwards.</summary>
        PathTravel,

        /// <summary>Hinge angle in degrees turned since the start, counting full turns without wrapping at 180.</summary>
        AngleTravel,
    }
}
