using System;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>Degrees of freedom of a <see cref="SixDOFPhysicsConstraint"/>, in Jolt's axis order.</summary>
    public enum SixDOFAxis
    {
        /// <summary>Movement along the constraint's X axis.</summary>
        TranslationX = 0,

        /// <summary>Movement along the constraint's Y axis.</summary>
        TranslationY = 1,

        /// <summary>Movement along the constraint's Z axis.</summary>
        TranslationZ = 2,

        /// <summary>Rotation around the constraint's X axis, the twist axis.</summary>
        RotationX = 3,

        /// <summary>Rotation around the constraint's Y axis, one of the two swing axes.</summary>
        RotationY = 4,

        /// <summary>Rotation around the constraint's Z axis, one of the two swing axes.</summary>
        RotationZ = 5,
    }

    /// <summary>How a <see cref="SixDOFPhysicsConstraint"/> axis moves, like Unity's ConfigurableJointMotion.</summary>
    public enum SixDOFAxisMode
    {
        /// <summary>The axis is not constrained.</summary>
        Free = 0,

        /// <summary>The axis moves within [min, max].</summary>
        Limited = 1,

        /// <summary>The axis cannot move.</summary>
        Locked = 2,
    }

    /// <summary>Settings of one <see cref="SixDOFPhysicsConstraint"/> axis. Translation in metres, rotation in degrees.</summary>
    [Serializable]
    public class SixDOFAxisSettings
    {
        /// <summary>Whether the axis is free, limited to the range from <see cref="min"/> to <see cref="max"/>, or locked. Defaults to free.</summary>
        [Tooltip("Free, Limited to [min, max], or Locked.")]
        public SixDOFAxisMode mode = SixDOFAxisMode.Free;

        /// <summary>
        /// Lower limit in metres for translation or degrees for rotation. Rotation X takes -180 to 180. Rotation Y
        /// and Z with the Cone swing type are symmetric, so only <see cref="max"/> is used there.
        /// </summary>
        [Tooltip("Lower limit in m for translation or degrees for rotation. Rotation X takes -180 to 180. Rotation Y and Z with the Cone swing type are symmetric, so only max is used.")]
        public float min;

        /// <summary>Upper limit in metres for translation or degrees for rotation.</summary>
        [Tooltip("Upper limit in m for translation or degrees for rotation.")]
        public float max;

        /// <summary>
        /// Spring that makes the translation limits soft. Only translation axes use it. A frequency of 0 gives hard
        /// limits.
        /// </summary>
        [Tooltip("Spring that makes the translation limits soft. Used on translation axes only. A frequency of 0 gives hard limits.")]
        public ConstraintSpringSettings limitsSpring = new ConstraintSpringSettings();

        /// <summary>
        /// Maximum friction while the motor is off. A force in newtons for translation, or a torque in newton metres
        /// for rotation.
        /// </summary>
        [Min(0f), Tooltip("Maximum friction force in N for translation, or torque in N m for rotation, when the motor is off.")]
        public float maxFriction;

        /// <summary>
        /// Motor state of this axis. Translation motors work in the connected body's constraint space and rotation
        /// motors in the body's own. Defaults to off.
        /// </summary>
        [Tooltip("Motor state of this axis. Translation motors work in the connected body's constraint space, rotation motors in the body's.")]
        public MotorState motorState = MotorState.Off;

        /// <summary>Force and torque limits of this axis' motor, and the spring used for position targets.</summary>
        [Tooltip("Force and torque limits of this axis' motor, and the spring used for position targets.")]
        public ConstraintMotorSettings motor = new ConstraintMotorSettings();

        /// <summary>Creates settings for a free axis with no motor.</summary>
        public SixDOFAxisSettings()
        {
        }

        /// <summary>Creates settings with the given mode and limits, in metres or degrees.</summary>
        public SixDOFAxisSettings(SixDOFAxisMode mode, float min = 0f, float max = 0f)
        {
            this.mode = mode;
            this.min = min;
            this.max = max;
        }
    }
}
