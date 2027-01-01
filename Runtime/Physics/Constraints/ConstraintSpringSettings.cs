using System;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Inspector friendly copy of Jolt's SpringSettings. It describes how soft a constraint limit or a motor's
    /// position target is, either as a frequency and damping ratio or as a stiffness and damping.
    /// Like the spring and damper of a Unity JointSpring or JointDrive.
    /// </summary>
    [Serializable]
    public class ConstraintSpringSettings
    {
        /// <summary>
        /// How <see cref="frequencyOrStiffness"/> and <see cref="damping"/> are read. Defaults to
        /// <see cref="SpringMode.FrequencyAndDamping"/>.
        /// </summary>
        [Tooltip("Selects the way in which the spring is defined. See the descriptions of the frequencyOrStiffness and damping properties.")]
        public SpringMode springMode = SpringMode.FrequencyAndDamping;

        /// <summary>
        /// In frequency mode, the oscillation frequency in Hz. A value of 0 or less makes the constraint hard and
        /// ignores <see cref="damping"/>. In stiffness mode, the spring stiffness k in N/m for a linear spring or
        /// N m/rad for an angular one. In mass normalized mode, the stiffness is multiplied by the constraint's
        /// effective mass, in 1/s² for a linear spring, so much smaller values work regardless of mass.
        /// Negative values are clamped to 0 when sent to Jolt.
        /// </summary>
        [Tooltip("When springMode = SpringMode.FrequencyAndDamping." +
                 "If > 0 the constraint will be soft and this specifies the oscillation frequency in Hz." +
                 "If <= 0, mDamping is ignored and the constraint will have hard limits (as hard as the time step / the number of velocity / position solver steps allows)." +
                 "" +
                 "When springMode = SpringMode.StiffnessAndDamping:" +
                 "Specifies the stiffness (k) in the spring equation F = -k * x - c * v for a linear or T = -k * theta - c * w for an angular spring." +
                 "Units are N / m for a linear spring and N m / rad for an angular spring." +
                 "Note that stiffness values are large numbers. To calculate a ballpark value for the needed stiffness you can use:" +
                 "force = stiffness * delta_spring_length = mass * gravity <=> stiffness = mass * gravity / delta_spring_length." +
                 "So if your object weighs 1500 kg and the spring compresses by 2 meters, you need a stiffness in the order of 1500 * 9.81 / 2 ~ 7500 N/m." +
                 "" +
                 "When springMode = SpringMode.MassNormalizedStiffnessAndDamping:" +
                 "specifies the stiffness (k) in the spring equation F = m_eff * (-k * x - c * v) for a linear or T = i_eff * (-k * theta - c * w) for an angular spring." +
                 "m_eff / i_eff is the effective mass / inertia of the constraint." +
                 "Units are 1 / s^2 for a linear spring and 1 / rad s^2 for an angular spring." +
                 "Since the stiffness is multiplied by the effective mass / inertia of the constraint, you can use much smaller stiffness values and they will be mass independent.")]
        public float frequencyOrStiffness;

        /// <summary>
        /// In frequency mode, the damping ratio where 0 is no damping and 1 is critical damping. In stiffness mode,
        /// the damping c in N s/m for a linear spring or N s m/rad for an angular one. In mass normalized mode, the
        /// damping is multiplied by the constraint's effective mass. Even 0 loses some energy each step, so the
        /// spring never oscillates forever. Negative values are clamped to 0 when sent to Jolt.
        /// </summary>
        [Tooltip("When springMode = SpringMode.FrequencyAndDamping this is the damping ratio (0 = no damping, 1 = critical damping)." +
                 "" +
                 "When springMode = SpringMode.StiffnessAndDamping this is the damping (c) in the spring equation F = -k * x - c * v for a linear or T = -k * theta - c * w for an angular spring." +
                 "Units are N s / m for a linear spring and N s m / rad for an angular spring." +
                 "" +
                 "When springMode = SpringMode.MassNormalizedStiffnessAndDamping this is the damping (c) in the spring equation F = m_eff * (-k * x - c * v) for a linear or T = i_eff * (-k * theta - c * w) for an angular spring." +
                 "m_eff / i_eff is the effective mass / inertia of the constraint." +
                 "Units are 1 / s for a linear spring and 1 / rad s for an angular spring." +
                 "Note that if you set this to 0, you will not get an infinite oscillation. Because we integrate physics using an explicit Euler scheme, there is always energy loss." +
                 "This is done to keep the simulation from exploding, because with a damping of 0 and even the slightest rounding error, the oscillation could become bigger and bigger until the simulation explodes.")]
        public float damping;

        /// <summary>Creates a frequency mode spring with a frequency of 0, which makes the constraint hard.</summary>
        public ConstraintSpringSettings(){}

        /// <summary>Creates a spring with the given mode, frequency or stiffness, and damping.</summary>
        public ConstraintSpringSettings(SpringMode springMode, float frequencyOrStiffness, float damping)
        {
            this.springMode = springMode;
            this.frequencyOrStiffness = frequencyOrStiffness;
            this.damping = damping;
        }

        /// <summary>Writes these settings into a native Jolt spring settings struct, the same way as <see cref="ToNative"/>.</summary>
        public unsafe void ApplyTo(SpringSettings* settings)
        {
            *settings = ToNative();
        }

        /// <summary>
        /// Returns the settings as Jolt's SpringSettings struct. Negative frequency, stiffness or damping is
        /// clamped to 0 because Jolt asserts on negative values.
        /// </summary>
        public SpringSettings ToNative() => new SpringSettings(springMode, Mathf.Max(0f, frequencyOrStiffness), Mathf.Max(0f, damping));
    }
}