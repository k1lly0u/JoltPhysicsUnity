using System;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Inspector friendly copy of Jolt's MotorSettings. It holds the force and torque the motor may use, and the
    /// spring that drives it to a position target.
    /// </summary>
    [Serializable]
    public class ConstraintMotorSettings
    {
        /// <summary>
        /// The lowest force a linear motor may apply, in newtons. Usually the negative of
        /// <see cref="maxForceLimit"/>, unless the motor should push but not pull. Angular motors ignore it.
        /// </summary>
        [Tooltip("Minimum force to apply in case of a linear constraint (N). Usually this is -mMaxForceLimit unless you want a motor that can e.g. push but not pull. Not used when motor is an angular motor.")]
        public float minForceLimit = float.MinValue;

        /// <summary>The highest force a linear motor may apply, in newtons. Angular motors ignore it.</summary>
        [Tooltip("Maximum force to apply in case of a linear constraint (N). Not used when motor is an angular motor.")]
        public float maxForceLimit = float.MaxValue;

        /// <summary>
        /// The lowest torque an angular motor may apply, in newton metres. Usually the negative of
        /// <see cref="maxTorqueLimit"/>, unless the motor should push but not pull. Linear motors ignore it.
        /// </summary>
        [Tooltip("Minimum torque to apply in case of a angular constraint (N m). Usually this is -mMaxTorqueLimit unless you want a motor that can e.g. push but not pull. Not used when motor is a linear motor.")]
        public float minTorqueLimit = float.MinValue;

        /// <summary>The highest torque an angular motor may apply, in newton metres. Linear motors ignore it.</summary>
        [Tooltip("Maximum torque to apply in case of a angular constraint (N m). Not used when motor is a linear motor.")]
        public float maxTorqueLimit = float.MaxValue;

        /// <summary>
        /// The spring that pulls the motor toward its position target. Velocity motors do not use it.
        /// Defaults to 2 Hz with a damping ratio of 1.
        /// </summary>
        [Tooltip("Settings for the spring that is used to drive to the position target (not used when motor is a velocity motor).")]
        public ConstraintSpringSettings springSettings = new ConstraintSpringSettings(SpringMode.FrequencyAndDamping, 2f, 1f);

        /// <summary>Creates motor settings with unlimited force and torque and the default spring.</summary>
        public ConstraintMotorSettings()
        {
        }

        /// <summary>
        /// Creates motor settings with symmetric force and torque limits. Negative limits are treated as their
        /// absolute value.
        /// </summary>
        /// <param name="maxForce">Force limit in newtons, applied from -maxForce to maxForce.</param>
        /// <param name="maxTorque">Torque limit in newton metres, applied from -maxTorque to maxTorque.</param>
        /// <param name="spring">Spring for position targets. Null keeps the default spring.</param>
        public ConstraintMotorSettings(float maxForce, float maxTorque, ConstraintSpringSettings spring = null)
        {
            SetForceLimit(maxForce);
            SetTorqueLimit(maxTorque);

            if (spring != null)
                springSettings = spring;
        }

        /// <summary>Sets a symmetric force limit from -limit to limit, in N.</summary>
        public void SetForceLimit(float limit)
        {
            minForceLimit = -Mathf.Abs(limit);
            maxForceLimit = Mathf.Abs(limit);
        }

        /// <summary>Sets a symmetric torque limit from -limit to limit, in N m.</summary>
        public void SetTorqueLimit(float limit)
        {
            minTorqueLimit = -Mathf.Abs(limit);
            maxTorqueLimit = Mathf.Abs(limit);
        }

        /// <summary>
        /// Writes these settings into a native Jolt motor settings struct. A maximum below its minimum is raised to
        /// the minimum, and a missing spring is written as a default one.
        /// </summary>
        public unsafe void ApplyTo(MotorSettings* motorSettings)
        {
            motorSettings->MinForceLimit = minForceLimit;
            motorSettings->MaxForceLimit = Mathf.Max(minForceLimit, maxForceLimit);
            motorSettings->MinTorqueLimit = minTorqueLimit;
            motorSettings->MaxTorqueLimit = Mathf.Max(minTorqueLimit, maxTorqueLimit);

            SpringSettings* spring = motorSettings->GetSpringSettings();
            (springSettings ?? new ConstraintSpringSettings()).ApplyTo(spring);
        }

        /// <summary>The settings as Jolt's POD, for the runtime setters on the native constraints.</summary>
        public MotorSettings ToNative()
        {
            SpringSettings spring = (springSettings ?? new ConstraintSpringSettings()).ToNative();
            return new MotorSettings(spring, minForceLimit, Mathf.Max(minForceLimit, maxForceLimit), minTorqueLimit, Mathf.Max(minTorqueLimit, maxTorqueLimit));
        }
    }
}
