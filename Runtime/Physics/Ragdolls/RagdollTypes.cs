using System;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>How a ragdoll that follows an animation drives its bodies.</summary>
    public enum RagdollDriveMode
    {
        /// <summary>Bodies are fully simulated, like a limp ragdoll. The animation is ignored by physics.</summary>
        Simulated = 0,
        /// <summary>Every body is kinematic and moved to the animated pose each step. It pushes other bodies but is not pushed back.</summary>
        Kinematic = 1,
        /// <summary>Bodies are dynamic and the joint motors drive them toward the animated pose. This makes an active ragdoll that reacts to hits.</summary>
        Motors = 2,
    }

    /// <summary>Strength of the joint motors that drive an active ragdoll toward a pose.</summary>
    [Serializable]
    public struct RagdollMotorSettings
    {
        /// <summary>How quickly a joint reaches its target in Hz. Higher is stiffer. Keep it below half the physics rate.</summary>
        [Min(0f), Tooltip("How quickly a joint reaches its target (Hz). Higher values are stiffer and snappier. Keep it below half the physics rate.")]
        public float frequency;

        /// <summary>Damping ratio from 0 to 2. 1 is critically damped with no overshoot, and lower values are springy.</summary>
        [Range(0f, 2f), Tooltip("Damping ratio. 1 is critically damped with no overshoot. Values below 1 are springy.")]
        public float damping;

        /// <summary>Maximum torque in N m a joint motor can apply. Each part scales it by its motor strength. 0 means unlimited.</summary>
        [Min(0f), Tooltip("Maximum torque a joint motor can apply (N m). Each part scales it by its Motor Strength. 0 means unlimited.")]
        public float maxTorque;

        /// <summary>Creates motor settings from a frequency in Hz, a damping ratio and a torque limit in N m.</summary>
        public RagdollMotorSettings(float frequency, float damping, float maxTorque)
        {
            this.frequency = frequency;
            this.damping = damping;
            this.maxTorque = maxTorque;
        }

        /// <summary>10 Hz, critically damped, 500 N m.</summary>
        public static RagdollMotorSettings Default => new RagdollMotorSettings(10f, 1f, 500f);

        /// <summary>The settings as Jolt's MotorSettings, with the torque limit scaled by <paramref name="strength"/>.</summary>
        public MotorSettings ToNative(float strength = 1f)
        {
            float torque = maxTorque > 0f ? maxTorque * Mathf.Max(0f, strength) : float.MaxValue;
            SpringSettings spring = new SpringSettings(SpringMode.FrequencyAndDamping, Mathf.Max(0f, frequency), Mathf.Max(0f, damping));
            return new MotorSettings(spring, -float.MaxValue, float.MaxValue, -torque, torque);
        }
    }
}
