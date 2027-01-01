using System;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Engine settings for a wheeled or tracked vehicle. The vehicle copies these into Jolt's
    /// VehicleEngineSettings when it is built.
    /// </summary>
    [Serializable]
    public class EngineConfig
    {
        /// <summary>The most torque the engine can deliver, in Nm. Defaults to 500.</summary>
        [Tooltip("Max amount of torque (Nm) that the engine can deliver")]
        public float maxTorque = 500.0f;

        /// <summary>The lowest engine speed in revolutions per minute before it would stall. Defaults to 1000.</summary>
        [Tooltip("Min amount of revolutions per minute (rpm) the engine can produce without stalling")]
        public float minRpm = 1000.0f;

        /// <summary>The highest engine speed in revolutions per minute. Defaults to 6000.</summary>
        [Tooltip("Max amount of revolutions per minute (rpm) the engine can generate")]
        public float maxRpm = 6000.0f;

        /// <summary>
        /// The torque curve. The X axis runs from <see cref="minRpm"/> at 0 to <see cref="maxRpm"/> at 1, and the
        /// Y axis is the fraction of <see cref="maxTorque"/> the engine gives at that speed.
        /// </summary>
        [Tooltip("Y-axis: Curve that describes a ratio of the max torque the engine can produce (0 = 0, 1 = mMaxTorque). X-axis: the fraction of the RPM of the engine (0 = mMinRPM, 1 = mMaxRPM)")]
        public AnimationCurve normalizedTorque = new AnimationCurve(new Keyframe(0f, 0.8f), new Keyframe(0.66f, 1f), new Keyframe(1f, 0.8f));

        /// <summary>The moment of inertia of the engine in kg m². Higher values make the engine speed change more slowly. Defaults to 0.5.</summary>
        [Tooltip("Moment of inertia (kg m^2) of the engine")]
        public float inertia = 0.5f;

        /// <summary>How quickly the engine loses speed on its own. Use zero or a small positive value. Defaults to 0.2.</summary>
        [Tooltip("Angular damping factor of the wheel: dw/dt = -c * w. Value should be zero or positive and is usually close to 0.")]
        public float angularDamping = 0.2f;

        /// <summary>Copies these values, including the sampled torque curve, into Jolt engine settings.</summary>
        /// <param name="settings">The native engine settings to fill in.</param>
        public unsafe void ApplyToEngine(VehicleEngineSettings* settings)
        {
            settings->MaxTorque = maxTorque;
            settings->MinRPM = minRpm;
            settings->MaxRPM = maxRpm;
            settings->GetNormalizedTorque()->FromAnimationCurve(normalizedTorque);
            settings->Inertia = inertia;
            settings->AngularDamping = angularDamping;
        }
    }
}