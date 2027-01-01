using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Standard wheeled vehicle such as a car or truck. Configures the engine, transmission, differentials
    /// and wheels that steer and brake. Driver inputs can be set at runtime with <see cref="SetDriverInput"/>.
    /// https://jrouwe.github.io/JoltPhysics/class_wheeled_vehicle_controller.html
    /// </summary>
    [AddComponentMenu("Jolt/Vehicles/Wheeled Vehicle - Constraint")]
    [JoltDocs("class_wheeled_vehicle_controller.html")]
    [JoltSource("Physics/Vehicle/WheeledVehicleController.h")]
    [JoltWraps("WheeledVehicleController", "WheeledVehicleControllerSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "WheeledVehiclePhysicsConstraint.html")]
    public unsafe class WheeledVehiclePhysicsConstraint : VehiclePhysicsConstraint
    {
        #region Fields

        /// <summary>The engine settings, copied into Jolt when the vehicle is built.</summary>
        [Header("Engine")]
        [SerializeField, Tooltip("The properties of the engine")]
        protected EngineConfig engineConfig = new EngineConfig();

        /// <summary>The gearbox and clutch settings, copied into Jolt when the vehicle is built.</summary>
        [SerializeField, Tooltip("The properties of the transmission (aka gear box)")]
        protected TransmissionConfig transmissionConfig = new TransmissionConfig();

        /// <summary>
        /// The differentials that carry engine torque to pairs of driven wheels. A car with front wheel drive has one for
        /// the front axle. A wheel left empty means that side has no wheel.
        /// </summary>
        [Header("Differentials")]
        [SerializeField, Tooltip("Differentials connecting pairs of driven wheels to the drive shaft.")]
        protected DifferentialConfig[] differentials = Array.Empty<DifferentialConfig>();

        /// <summary>
        /// The largest ratio between the average wheel speeds of the fastest and slowest differential, measured at the
        /// clutch. Past it all torque goes to the slowest differential. Defaults to 1.4. See <see cref="DifferentialLimitedSlipRatio"/>.
        /// </summary>
        [SerializeField, Tooltip("Global limited-slip ratio applied across differentials. Used to balance torque between them.")]
        protected float differentialLimitedSlipRatio = 1.4f;

        /// <summary>The wheels of the vehicle. Their order sets each wheel's index.</summary>
        [Header("Wheels")]
        [SerializeField, Tooltip("Wheel configurations. Indices into this array are referenced by anti-roll bars and differentials.")]
        protected WheeledVehicleWheel[] wheels = Array.Empty<WheeledVehicleWheel>();

        /// <summary>
        /// Scales the tire grip under throttle and braking. 1 keeps Jolt's model of friction times load. Other values
        /// install a small callback that runs per wheel per step. See <see cref="LongitudinalGripMultiplier"/>.
        /// </summary>
        [Header("Tires")]
        [SerializeField, Min(0.01f), Tooltip("Scales the maximum forward and backward tire impulse, which is the grip under throttle and braking. 1 keeps Jolt's physical model of friction times load. Jolt's own car sample uses 10 for arcade-like traction. Values other than 1 run a small callback per wheel per step.")]
        protected float longitudinalGripMultiplier = 1f;

        /// <summary>Scales the sideways tire grip used in corners. 1 keeps Jolt's model. See <see cref="LateralGripMultiplier"/>.</summary>
        [SerializeField, Min(0.01f), Tooltip("Scales the maximum sideways tire impulse, which is the cornering grip. 1 keeps Jolt's physical model.")]
        protected float lateralGripMultiplier = 1f;

        private bool _tireCallbackRegistered;

        #endregion

        #region Settings

        protected override int WheelCount => wheels?.Length ?? 0;

        protected override VehicleWheel GetWheelComponent(int index) => wheels[index];

        protected override Wheel WrapWheel(VehicleConstraint constraint, uint index)
            => constraint.GetWheel<WheelWV>(index, handle => new WheelWV(handle, ownsHandle: false));

        /// <summary>The wheel components, in wheel index order.</summary>
        public IReadOnlyList<WheeledVehicleWheel> Wheels => wheels;

        protected override VehicleControllerSettings CreateControllerSettings()
            => WheeledVehicleControllerSettings.Create();

        protected override VehicleController ResolveController(VehicleConstraint constraint)
            => constraint.GetController<WheeledVehicleController>(handle => new WheeledVehicleController(handle));

        protected override unsafe void ApplyControllerSettings(VehicleControllerSettings settings)
        {
            base.ApplyControllerSettings(settings);

            WheeledVehicleControllerSettings wheeledSettings = (WheeledVehicleControllerSettings)settings;

            engineConfig.ApplyToEngine(wheeledSettings.GetEngine());
            transmissionConfig.ApplyToTransmissionSettings(wheeledSettings.GetTransmission());

            ConfigureDifferentials(wheeledSettings);
        }

        /// <summary>
        /// Adds the <see cref="differentials"/> to the controller settings and sets the limited slip ratio between them.
        /// A differential ratio or limited slip ratio of zero or less falls back to 3.42 and 1.4.
        /// </summary>
        protected void ConfigureDifferentials(WheeledVehicleControllerSettings controller)
        {
            for (int i = 0; i < differentials?.Length; i++)
            {
                DifferentialConfig src = differentials[i];

                // An unassigned wheel maps to -1, meaning no wheel on that side, as in a motorcycle's rear-only drive.
                controller.AddDifferential(
                    ResolveWheelIndex(src.leftWheel),
                    ResolveWheelIndex(src.rightWheel),
                    src.differentialRatio > 0.0f ? src.differentialRatio : 3.42f,
                    src.leftRightSplit,
                    src.limitedSlipRatio > 0.0f ? src.limitedSlipRatio : 1.4f,
                    src.engineTorqueRatio);
            }

            controller.DifferentialLimitedSlipRatio = differentialLimitedSlipRatio;
        }

        /// <summary>Returns the wheel's index, or -1 when the wheel is unassigned.</summary>
        private static int ResolveWheelIndex(VehicleWheel wheel)
            => wheel && wheel.IsValid ? wheel.WheelIndex : -1;

        protected override WheelSettings CreateWheelSettings(int index)
        {
            WheelSettingsWV settings = WheelSettingsWV.Create();
            wheels[index].ApplyToWheelSettings(index, settings);
            return settings;
        }

        protected override void OnSetupCompleted()
        {
            base.OnSetupCompleted();
            _tireCallbackRegistered = false;
            UpdateTireImpulseCallback();
        }

        protected override void ApplyRuntimeSettings()
        {
            base.ApplyRuntimeSettings();
            UpdateTireImpulseCallback();
            DifferentialLimitedSlipRatio = differentialLimitedSlipRatio;
        }

        protected override void NativeDestroy()
        {
            if (_tireCallbackRegistered && WheeledVehicleController)
                WheeledVehicleController.OnTireMaxImpulseCallback -= OnTireMaxImpulse;

            _tireCallbackRegistered = false;
            base.NativeDestroy();
        }

        /// <summary>Jolt's default tire model needs no callback, so only hook it when a grip multiplier is set.</summary>
        private void UpdateTireImpulseCallback()
        {
            WheeledVehicleController controller = WheeledVehicleController;
            if (!controller)
                return;

            bool needed = !Mathf.Approximately(longitudinalGripMultiplier, 1f) || !Mathf.Approximately(lateralGripMultiplier, 1f);
            if (needed && !_tireCallbackRegistered)
            {
                controller.OnTireMaxImpulseCallback += OnTireMaxImpulse;
                _tireCallbackRegistered = true;
            }
            else if (!needed && _tireCallbackRegistered)
            {
                controller.OnTireMaxImpulseCallback -= OnTireMaxImpulse;
                _tireCallbackRegistered = false;
            }
        }

        // Worker thread, once per wheel per step.
        private unsafe void OnTireMaxImpulse(uint wheelIndex, float* outLongitudinalImpulse, float* outLateralImpulse, float suspensionImpulse, float longitudinalFriction, float lateralFriction, float longitudinalSlip, float lateralSlip, float deltaTime)
        {
            *outLongitudinalImpulse = longitudinalGripMultiplier * longitudinalFriction * suspensionImpulse;
            *outLateralImpulse = lateralGripMultiplier * lateralFriction * suspensionImpulse;
        }

        #endregion

        #region Controller

        private WheeledVehicleController WheeledVehicleController => Controller as WheeledVehicleController;

        private bool Automatic => transmissionConfig.mode == TransmissionMode.Auto;

        /// <summary>Forward grip multiplier from the Tires section. Applies live.</summary>
        public float LongitudinalGripMultiplier
        {
            get => longitudinalGripMultiplier;
            set
            {
                longitudinalGripMultiplier = Mathf.Max(0.01f, value);
                UpdateTireImpulseCallback();
            }
        }

        /// <summary>Sideways grip multiplier from the Tires section. Applies live.</summary>
        public float LateralGripMultiplier
        {
            get => lateralGripMultiplier;
            set
            {
                lateralGripMultiplier = Mathf.Max(0.01f, value);
                UpdateTireImpulseCallback();
            }
        }

        /// <summary>Current engine state.</summary>
        public override unsafe VehicleEngine* Engine
        {
            get
            {
                WheeledVehicleController controller = WheeledVehicleController;
                return controller ? controller.GetEngine() : null;
            }
        }

        /// <summary>Current transmission state.</summary>
        public override unsafe VehicleTransmission* Transmission
        {
            get
            {
                WheeledVehicleController controller = WheeledVehicleController;
                return controller ? controller.GetTransmission() : null;
            }
        }

        /// <summary>The number of differentials being used.</summary>
        public uint NumberOfDifferentials => WheeledVehicleController?.GetNumDifferentials() ?? 0;

        /// <summary>Get the differential settings at the specified index.</summary>
        public unsafe VehicleDifferentialSettings* GetDifferential(uint index)
        {
            if (WheeledVehicleController != null && index < NumberOfDifferentials)
                return WheeledVehicleController.GetDifferential(index);

            return null;
        }

        /// <summary>
        /// Set input from driver. Wakes the vehicle when any input is non-zero.
        /// </summary>
        /// <param name="forward">Gas pedal. -1..1 with an automatic transmission, 0..1 with a manual one.</param>
        /// <param name="right">Steering in -1..1. 1 turns right towards +X of the chassis and -1 turns left.</param>
        /// <param name="brake">0..1 brake pedal.</param>
        /// <param name="handbrake">0..1 hand brake.</param>
        public void SetDriverInput(float forward, float right, float brake, float handbrake)
        {
            // A sleeping vehicle ignores input, so wake it. Jolt's VehicleConstraintTest does the same.
            WakeOnInput(forward, right, brake, handbrake);
            WheeledVehicleController?.SetDriverInput(
                Mathf.Clamp(forward, Automatic ? -1f : 0f, 1f),
                ToJoltRight(right),
                Mathf.Clamp01(brake),
                Mathf.Clamp01(handbrake));
        }

        /// <summary>-1..1 with an automatic transmission, 0..1 with a manual one.</summary>
        public float ForwardInput
        {
            get => WheeledVehicleController?.ForwardInput ?? 0;
            set
            {
                WakeOnInput(value, 0f, 0f, 0f);
                if (WheeledVehicleController)
                    WheeledVehicleController.ForwardInput = Mathf.Clamp(value, Automatic ? -1f : 0f, 1f);
            }
        }

        /// <summary>Steering in -1..1. 1 turns right towards +X of the chassis and -1 turns left.</summary>
        public float RightInput
        {
            get => WheeledVehicleController ? ToJoltRight(WheeledVehicleController.RightInput) : 0f;
            set
            {
                WakeOnInput(value, 0f, 0f, 0f);
                if (WheeledVehicleController)
                    WheeledVehicleController.RightInput = ToJoltRight(value);
            }
        }

        // Jolt is right-handed, so its "right" input steers towards -X, which is left in Unity. The sign flips both ways.
        private static float ToJoltRight(float right) => -Mathf.Clamp(right, -1f, 1f);

        /// <summary>0..1 brake pedal.</summary>
        public float BrakeInput
        {
            get => WheeledVehicleController?.BrakeInput ?? 0;
            set
            {
                WakeOnInput(value, 0f, 0f, 0f);
                if (WheeledVehicleController)
                    WheeledVehicleController.BrakeInput = Mathf.Clamp01(value);
            }
        }

        /// <summary>0..1 hand brake.</summary>
        public float HandBrakeInput
        {
            get => WheeledVehicleController?.HandBrakeInput ?? 0f;
            set
            {
                WakeOnInput(value, 0f, 0f, 0f);
                if (WheeledVehicleController)
                    WheeledVehicleController.HandBrakeInput = Mathf.Clamp01(value);
            }
        }

        /// <summary>Ratio max / min average wheel speed of each differential (measured at the clutch).</summary>
        public float DifferentialLimitedSlipRatio
        {
            get => WheeledVehicleController?.DifferentialLimitedSlipRatio ?? 0f;
            set
            {
                differentialLimitedSlipRatio = value;
                if (WheeledVehicleController)
                    WheeledVehicleController.DifferentialLimitedSlipRatio = value;
            }
        }

        /// <summary>Average wheel speed of all driven wheels (measured at the clutch).</summary>
        public float WheelSpeedAtClutch => WheeledVehicleController?.GetWheelSpeedAtClutch() ?? 0f;

        #endregion

        /// <summary>
        /// One differential that splits engine torque between a left and a right wheel. Either wheel can be left empty,
        /// as on a motorcycle where only the rear wheel is driven.
        /// </summary>
        [Serializable]
        protected class DifferentialConfig
        {
            /// <summary>The left driven wheel, or null for none.</summary>
            [Tooltip("Left driven wheel. Leave empty for none.")]
            public VehicleWheel leftWheel;

            /// <summary>The right driven wheel, or null for none.</summary>
            [Tooltip("Right driven wheel. Leave empty for none.")]
            public VehicleWheel rightWheel;

            /// <summary>The ratio between drive shaft speed and wheel speed. A typical car uses 3.42, the default.</summary>
            [Tooltip("Differential ratio between drive shaft and wheels, for example 3.42 for a typical car.")]
            public float differentialRatio = 3.42f;

            /// <summary>How engine torque is split between the wheels. 0 sends it all to the left wheel, 1 to the right, and 0.5, the default, splits it evenly.</summary>
            [Range(0f, 1f), Tooltip("Left and right torque split. 0.5 sends equal torque to both wheels.")]
            public float leftRightSplit = 0.5f;

            /// <summary>
            /// The largest ratio between the faster and slower wheel speed. Past it all torque goes to the slower wheel, which
            /// makes this a limited slip differential. Use a value above 1. The default 1.4 is typical, and float.MaxValue gives an open differential.
            /// </summary>
            [Tooltip("Limited slip ratio. The max ratio between the left and right wheel speeds before the differential locks. Use 1.4 for typical limited-slip behaviour.")]
            public float limitedSlipRatio = 1.4f;

            /// <summary>The fraction of engine torque sent to this differential. The fractions of all differentials should add up to 1.</summary>
            [Range(0f, 1f), Tooltip("Fraction of engine torque routed to this differential. The fractions of all differentials should sum to 1.")]
            public float engineTorqueRatio = 1f;
        }
    }
}
