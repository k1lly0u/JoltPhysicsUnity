using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// A wheel of a tracked vehicle such as a tank. Add it to the wheel list of a <see cref="TrackedVehicleTrack"/>.
    /// The track drives it, so it has friction settings but no steering or brakes of its own.
    /// </summary>
    [AddComponentMenu("Jolt/Vehicles/Tracked Vehicle - Wheel")]
    [JoltDocs("class_wheel_settings_t_v.html")]
    [JoltSource("Physics/Vehicle/TrackedVehicleController.h")]
    [JoltWraps("WheelTV", "WheelSettingsTV")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "TrackedVehicleWheel.html")]
    public class TrackedVehicleWheel : VehicleWheel
    {
        #region Fields

        [SerializeField, Tooltip("Longitudinal friction coefficient along the track direction.")]
        private float longitudinalFriction = 4f;

        [SerializeField, Tooltip("Lateral friction coefficient across the track direction.")]
        private float lateralFriction = 2f;

        #endregion

        #region Properties

        /// <summary>The native Jolt tracked vehicle wheel, or null while the vehicle is not built.</summary>
        public WheelTV WheelTV => Wheel as WheelTV;

        /// <summary>
        /// Index in mTracks to which this wheel is attached (calculated on initialization)
        /// </summary>
        public int TrackIndex
        {
            get => WheelTV?.TrackIndex ?? 0;
        }

        /// <summary>
        /// Combined friction coefficient in longitudinal direction (combines terrain and track)
        /// </summary>
        public float CombinedLongitudinalFriction
        {
            get => WheelTV?.CombinedLongitudinalFriction ?? 0;
            set
            {
                if (WheelTV)
                    WheelTV.CombinedLongitudinalFriction = value;
            }
        }

        /// <summary>
        /// Combined friction coefficient in lateral direction (combines terrain and track)
        /// </summary>
        public float CombinedLateralFriction
        {
            get => WheelTV?.CombinedLateralFriction ?? 0;
            set
            {
                if (WheelTV)
                    WheelTV.CombinedLateralFriction = value;
            }
        }

        /// <summary>
        /// Amount of impulse that the brakes can apply to the floor (excluding friction), spread out from brake impulse applied on track
        /// </summary>
        public float BrakeImpulse
        {
            get => WheelTV?.BrakeImpulse ?? 0;
            set
            {
                if (WheelTV)
                    WheelTV.BrakeImpulse = value;
            }
        }

        #endregion

        /// <summary>Called by the vehicle while it is built. Fills in the shared wheel settings and the two friction coefficients.</summary>
        public void ApplyToWheelSettings(int index, WheelSettingsTV settings)
        {
            base.ApplyToWheelSettings(index, settings);
            settings.LongitudinalFriction = longitudinalFriction;
            settings.LateralFriction = lateralFriction;
        }
    }
}
