using System;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Tracked vehicle such as a tank or bulldozer. Uses tracks instead of differentials. Each track is a list of
    /// wheels rotated together by a single driven wheel, with skid-steering input through the left and right ratios.
    /// https://jrouwe.github.io/JoltPhysics/class_tracked_vehicle_controller.html
    /// </summary>
    [AddComponentMenu("Jolt/Vehicles/Tracked Vehicle - Constraint")]
    [JoltDocs("class_tracked_vehicle_controller.html")]
    [JoltSource("Physics/Vehicle/TrackedVehicleController.h")]
    [JoltWraps("TrackedVehicleController", "TrackedVehicleControllerSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "TrackedVehiclePhysicsConstraint.html")]
    public class TrackedVehiclePhysicsConstraint : VehiclePhysicsConstraint
    {
        #region Fields

        /// <summary>The engine settings, copied into Jolt when the vehicle is built. Defaults to 500 to 4000 RPM and 500 Nm.</summary>
        [Header("Engine")]
        [SerializeField, Tooltip("The properties of the engine")]
        protected EngineConfig engineConfig = new EngineConfig
        {
            minRpm = 500f,
            maxRpm = 4000f,
            maxTorque = 500f
        };

        /// <summary>
        /// The gearbox and clutch settings, copied into Jolt when the vehicle is built. Defaults to four forward and two
        /// reverse gears, shifting up at 3500 RPM and down at 1000 RPM.
        /// </summary>
        [SerializeField, Tooltip("The properties of the transmission")]
        protected TransmissionConfig transmissionConfig = new TransmissionConfig
        {
            shiftDownRpm = 1000f,
            shiftUpRpm = 3500f,
            gearRatios = new float[] { 4f, 3f, 2f, 1f },
            reverseGearRatios = new float[] { -4f, -3f }
        };

        /// <summary>The left track. The vehicle is not built until both tracks are assigned.</summary>
        [Header("Tracks")]
        [SerializeField, Tooltip("Track configurations. Tracked vehicles typically have exactly two tracks, left and right.")]
        protected TrackedVehicleTrack leftTrack;

        /// <summary>The right track. The vehicle is not built until both tracks are assigned.</summary>
        [SerializeField, Tooltip("Track configurations. Tracked vehicles typically have exactly two tracks, left and right.")]
        protected TrackedVehicleTrack rightTrack;

        #endregion

        #region Settings

        private int LeftTrackWheelCount => leftTrack ? leftTrack.Wheels?.Length ?? 0 : 0;

        private int RightTrackWheelCount => rightTrack ? rightTrack.Wheels?.Length ?? 0 : 0;

        protected override int WheelCount => LeftTrackWheelCount + RightTrackWheelCount;

        protected override VehicleWheel GetWheelComponent(int index) => GetVehicleWheel(index);

        protected override Wheel WrapWheel(VehicleConstraint constraint, uint index)
            => constraint.GetWheel<WheelTV>(index, handle => new WheelTV(handle, ownsHandle: false));

        /// <summary>The left track.</summary>
        public TrackedVehicleTrack LeftTrack => leftTrack;

        /// <summary>The right track.</summary>
        public TrackedVehicleTrack RightTrack => rightTrack;

        protected override CreateReadiness GetCreateReadiness(out string error)
        {
            if (!leftTrack || !rightTrack)
            {
                error = $"{GetType().Name} needs both a left and a right track.";
                return CreateReadiness.Invalid;
            }

            return base.GetCreateReadiness(out error);
        }

        protected override VehicleControllerSettings CreateControllerSettings()
            => TrackedVehicleControllerSettings.Create();

        protected override VehicleController ResolveController(VehicleConstraint constraint)
            => constraint.GetController<TrackedVehicleController>(handle => new TrackedVehicleController(handle));

        protected override unsafe void ApplyControllerSettings(VehicleControllerSettings settings)
        {
            base.ApplyControllerSettings(settings);

            TrackedVehicleControllerSettings trackedSettings = (TrackedVehicleControllerSettings)settings;

            engineConfig.ApplyToEngine(trackedSettings.GetEngine());
            transmissionConfig.ApplyToTransmissionSettings(trackedSettings.GetTransmission());

            leftTrack.ApplyToTrackSettings(trackedSettings.GetTrack(TrackSide.Left));
            rightTrack.ApplyToTrackSettings(trackedSettings.GetTrack(TrackSide.Right));
        }

        protected override WheelSettings CreateWheelSettings(int index)
        {
            WheelSettingsTV settings = WheelSettingsTV.Create();

            TrackedVehicleWheel wheel = GetVehicleWheel(index);
            wheel.ApplyToWheelSettings(index, settings);

            return settings;
        }

        private TrackedVehicleWheel GetVehicleWheel(int index)
        {
            if (index < LeftTrackWheelCount)
                return leftTrack.Wheels[index];

            return rightTrack.Wheels[index - LeftTrackWheelCount];
        }

        protected override void OnSetupCompleted()
        {
            base.OnSetupCompleted();

            leftTrack.OnPostSetup(this, TrackSide.Left);
            rightTrack.OnPostSetup(this, TrackSide.Right);
        }

        #endregion

        #region Controller

        private TrackedVehicleController TrackedVehicleController => (TrackedVehicleController)Controller;

        private bool Automatic => transmissionConfig.mode == TransmissionMode.Auto;

        /// <summary>
        /// Get current engine state
        /// </summary>
        public override unsafe VehicleEngine* Engine
        {
            get
            {
                if (!TrackedVehicleController)
                    return null;

                return TrackedVehicleController.GetEngine();
            }
        }

        /// <summary>
        /// Get current transmission state
        /// </summary>
        public override unsafe VehicleTransmission* Transmission {
            get
            {
                if (!TrackedVehicleController)
                    return null;

                return TrackedVehicleController.GetTransmission();
            }
        }

        /// <summary>
        /// Set input from driver
        /// </summary>
        /// <param name="forward">Forward Value between -1 and 1 for auto transmission and value between 0 and 1 indicating desired driving direction and amount the gas pedal is pressed</param>
        /// <param name="leftRatio">LeftRatio Value between -1 and 1 indicating an extra multiplier to the rotation rate of the left track (used for steering)</param>
        /// <param name="rightRatio">RightRatio Value between -1 and 1 indicating an extra multiplier to the rotation rate of the right track (used for steering)</param>
        /// <param name="brake">Brake Value between 0 and 1 indicating how strong the brake pedal is pressed</param>
        public void SetDriverInput(float forward, float leftRatio, float rightRatio, float brake)
        {
            // A sleeping vehicle ignores input, so wake it. Jolt's TankTest does the same.
            WakeOnInput(forward, leftRatio - 1f, rightRatio - 1f, brake);
            TrackedVehicleController?.SetDriverInput(
                Mathf.Clamp(forward, Automatic ? -1f : 0f, 1f), 
                Mathf.Clamp(leftRatio, -1f, 1f), 
                Mathf.Clamp(rightRatio, -1f, 1f), 
                Mathf.Clamp01(brake));
        }

        /// <summary>
        /// Value between -1 and 1 for auto transmission and value between 0 and 1 indicating desired driving direction and amount the gas pedal is pressed
        /// </summary>
        public float ForwardInput
        {
            get => TrackedVehicleController?.ForwardInput ?? 0;
            set
            {
                WakeOnInput(value, 0f, 0f, 0f);
                if (TrackedVehicleController)
                    TrackedVehicleController.ForwardInput = Mathf.Clamp(value, Automatic ? -1f : 0f, 1f);
            }
        }

        /// <summary>
        /// Value between -1 and 1 indicating an extra multiplier to the rotation rate of the left track (used for steering)
        /// </summary>
        public float LeftRatio
        {
            get => TrackedVehicleController?.LeftRatio ?? 0;
            set
            {
                if (TrackedVehicleController)
                    TrackedVehicleController.LeftRatio = Mathf.Clamp(value, -1f, 1f);
            }
        }

        /// <summary>
        /// Value between -1 and 1 indicating an extra multiplier to the rotation rate of the right track (used for steering)
        /// </summary>
        public float RightRatio
        {
            get => TrackedVehicleController?.RightRatio ?? 0;
            set
            {
                if (TrackedVehicleController)
                    TrackedVehicleController.RightRatio = Mathf.Clamp(value, -1f, 1f);
            }
        }

        /// <summary>
        /// Value between 0 and 1 indicating how strong the brake pedal is pressed
        /// </summary>
        public float BrakeInput
        {
            get => TrackedVehicleController?.BrakeInput ?? 0;
            set
            {
                if (TrackedVehicleController)
                    TrackedVehicleController.BrakeInput = Mathf.Clamp01(value);
            }
        }

        /// <summary>Returns the native Jolt track on the given side, or null while the vehicle is not built.</summary>
        public unsafe VehicleTrack* GetTrack(TrackSide side)
        {
            if (!TrackedVehicleController)
                return null;

            return TrackedVehicleController.GetTrack((uint)side);
        }

        #endregion
    }
}
