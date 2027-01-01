using System;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Gearbox and clutch settings for a wheeled or tracked vehicle. The vehicle copies these into Jolt's
    /// VehicleTransmissionSettings when it is built.
    /// </summary>
    [Serializable]
    public class TransmissionConfig
    {
        /// <summary>Whether Jolt shifts gears by itself or your code sets the gear on the transmission. Defaults to automatic.</summary>
        [Tooltip("How to switch gears")]
        public TransmissionMode mode = TransmissionMode.Auto;

        /// <summary>The ratio between engine speed and gearbox speed for each forward gear, starting with first gear.</summary>
        [Tooltip("Ratio in rotation rate between engine and gear box, first element is 1st gear, 2nd element 2nd gear etc.")]
        public float[] gearRatios = new float[]{ 2.66f, 1.78f, 1.3f, 1.0f, 0.74f };

        /// <summary>The ratio between engine speed and gearbox speed for each reverse gear. These are negative.</summary>
        [Tooltip("Ratio in rotation rate between engine and gear box when driving in reverse")]
        public float[] reverseGearRatios = new float[]{ -2.90f };

        /// <summary>How long a gear change takes in seconds. Only used in automatic mode. Defaults to 0.5.</summary>
        [Tooltip("How long it takes to switch gears (s), only used in auto mode")]
        public float switchTime = 0.5f;

        /// <summary>How long the clutch takes to fully engage after a gear change, in seconds. Only used in automatic mode. Defaults to 0.3.</summary>
        [Tooltip("How long it takes to release the clutch (go to full friction), only used in auto mode")]
        public float clutchReleaseTime = 0.3f;

        /// <summary>How long to wait after the clutch is released before another gear change, in seconds. Only used in automatic mode. Defaults to 0.5.</summary>
        [Tooltip("How long to wait after releasing the clutch before another switch is attempted (s), only used in auto mode")]
        public float switchLatency = 0.5f;

        /// <summary>The engine speed in RPM above which the gearbox shifts up. Only used in automatic mode. Defaults to 4000.</summary>
        [Tooltip("If RPM of engine is bigger then this we will shift a gear up, only used in auto mode")]
        public float shiftUpRpm = 4000.0f;

        /// <summary>The engine speed in RPM below which the gearbox shifts down. Only used in automatic mode. Defaults to 2000.</summary>
        [Tooltip("If RPM of engine is smaller then this we will shift a gear down, only used in auto mode")]
        public float shiftDownRpm = 2000.0f;

        /// <summary>
        /// How strongly the fully engaged clutch pulls engine and wheel speeds together, in kg m² per second.
        /// The clutch torque is this value times the difference between engine speed and the average wheel speed. Defaults to 10.
        /// </summary>
        [Tooltip("Strength of the clutch when fully engaged. Total torque a clutch applies is Torque = ClutchStrength * (Velocity Engine - Avg Velocity Wheels At Clutch) (units: k m^2 s^-1)")]
        public float clutchStrength = 10.0f;

        /// <summary>Copies these values, including both gear ratio lists, into Jolt transmission settings.</summary>
        /// <param name="settings">The native transmission settings to fill in.</param>
        public unsafe void ApplyToTransmissionSettings(VehicleTransmissionSettings* settings)
        {
            settings->Mode = mode;
            settings->SwitchTime = switchTime;
            settings->ClutchReleaseTime = clutchReleaseTime;
            settings->SwitchLatency = switchLatency;
            settings->ShiftUpRPM = shiftUpRpm;
            settings->ShiftDownRPM = shiftDownRpm;
            settings->ClutchStrength = clutchStrength;
            settings->SetGearRatios(gearRatios);
            settings->SetReverseGearRatios(reverseGearRatios);
        }
    }
}