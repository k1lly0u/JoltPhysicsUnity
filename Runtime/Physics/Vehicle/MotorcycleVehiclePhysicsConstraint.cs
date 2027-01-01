using System;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Two-wheeled motorcycle vehicle. Inherits the wheeled controller setup and adds a lean-balancing controller
    /// that keeps the bike upright and tilts it during turns. Driver inputs work the same way as a wheeled vehicle.
    /// https://jrouwe.github.io/JoltPhysics/class_motorcycle_controller.html
    /// </summary>
    [AddComponentMenu("Jolt/Vehicles/Motorcycle Vehicle - Constraint")]
    [JoltDocs("class_motorcycle_controller.html")]
    [JoltSource("Physics/Vehicle/MotorcycleController.h")]
    [JoltWraps("MotorcycleController", "MotorcycleControllerSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "MotorcycleVehiclePhysicsConstraint.html")]
    public class MotorcycleVehiclePhysicsConstraint : WheeledVehiclePhysicsConstraint
    {
        #region Fields

        [Header("Lean Controller")]
        [SerializeField, Tooltip("If true the auto-balancing lean controller is active. Disable for manual lean control.")]
        private bool enableLeanController = true;

        [SerializeField, ShowIf(nameof(enableLeanController)), Tooltip("If true the steering input is limited based on the current lean angle. This helps prevent low-speed wobble.")]
        private bool enableLeanSteeringLimit = true;

        [SerializeField, Range(0f, 90f), ShowIf(nameof(enableLeanController)), Tooltip("Maximum angle in degrees the bike can lean to either side.")]
        private float maxLeanAngle = 45f;

        [Header("Lean Spring")]
        [SerializeField, ShowIf(nameof(enableLeanController)), Tooltip("Lean spring constant in Nm/rad. Higher values give stiffer self-righting.")]
        private float leanSpringConstant = 5000.0f;

        [SerializeField, ShowIf(nameof(enableLeanController)), Tooltip("Lean spring damping in Nm·s/rad. Higher values damp the lean motion more.")]
        private float leanSpringDamping = 1000.0f;

        [SerializeField, ShowIf(nameof(enableLeanController)), Tooltip("Integration coefficient applied to the lean spring's accumulated error term.")]
        private float leanSpringIntegrationCoefficient;

        [SerializeField, ShowIf(nameof(enableLeanController)), Tooltip("How fast the lean spring's summed error fades, per second, in steps where the lean controller applies no torque (for example with the wheels off the ground). 0 keeps it and higher values forget it faster. Jolt's default is 4.")]
        private float leanSpringIntegrationCoefficientDecay = 4.0f;

        [SerializeField, Range(0.0f, 1.0f), ShowIf(nameof(enableLeanController)), Tooltip("Smoothing applied to the lean target so it doesn't snap on input changes.")]
        private float leanSmoothingFactor = 0.8f;

        #endregion

        #region Properties

        private MotorcycleController MotorcycleController => (MotorcycleController)Controller;

        /// <summary>
        /// Whether the lean controller keeps the bike balanced and leans it into turns. Turn it off to let the bike fall
        /// over. Applies live, and can be set before the vehicle is built.
        /// </summary>
        public bool LeanController
        {
            get => MotorcycleController?.IsLeanControllerEnabled() ?? enableLeanController;
            set
            {
                enableLeanController = value;
                MotorcycleController?.EnableLeanController(value);
            }
        }

        /// <summary>
        /// Whether steering is limited by speed so a sharp turn cannot tip the bike over. Applies live, and can be set
        /// before the vehicle is built.
        /// </summary>
        public bool LeanSteeringLimit
        {
            get => MotorcycleController?.IsLeanSteeringLimitEnabled() ?? enableLeanSteeringLimit;
            set
            {
                enableLeanSteeringLimit = value;
                MotorcycleController?.EnableLeanSteeringLimit(value);
            }
        }

        /// <summary>The stiffness of the lean spring that pulls the bike to its target lean angle. Defaults to 5000. Applies live.</summary>
        public float LeanSpringConstant
        {
            get => MotorcycleController?.LeanSpringConstant ?? leanSpringConstant;
            set
            {
                leanSpringConstant = value;

                if (MotorcycleController != null)
                    MotorcycleController.LeanSpringConstant = value;
            }
        }

        /// <summary>The damping of the lean spring. Higher values slow the lean motion more. Defaults to 1000. Applies live.</summary>
        public float LeanSpringDamping
        {
            get => MotorcycleController?.LeanSpringDamping ?? leanSpringDamping;
            set
            {
                leanSpringDamping = value;

                if (MotorcycleController != null)
                    MotorcycleController.LeanSpringDamping = value;
            }
        }

        /// <summary>
        /// Adds a force proportional to the lean error summed over time, which turns the lean spring into a PID
        /// controller. Defaults to 0, which turns that term off. Applies live.
        /// </summary>
        public float LeanSpringIntegrationCoefficient
        {
            get => MotorcycleController?.LeanSpringIntegrationCoefficient ?? leanSpringIntegrationCoefficient;
            set
            { 
                leanSpringIntegrationCoefficient = value;

                if (MotorcycleController != null)
                    MotorcycleController.LeanSpringIntegrationCoefficient = value;
            }
        }

        /// <summary>
        /// How fast the summed lean error fades while the wheels are off the ground. Jolt scales it by e to the power of
        /// minus this value times the elapsed seconds. Applies live.
        /// </summary>
        public float LeanSpringIntegrationCoefficientDecay
        {
            get => MotorcycleController?.LeanSpringIntegrationCoefficientDecay ?? leanSpringIntegrationCoefficientDecay;
            set
            {
                leanSpringIntegrationCoefficientDecay = value;

                if (MotorcycleController != null)
                    MotorcycleController.LeanSpringIntegrationCoefficientDecay = value;
            }
        }

        /// <summary>
        /// How much the lean angle is smoothed, from 0 for none to 1 where it never changes. The smoothing runs once per
        /// step, so its effect depends on the step rate. Defaults to 0.8. Applies live.
        /// </summary>
        public float LeanSmoothingFactor
        {
            get => MotorcycleController?.LeanSmoothingFactor ?? leanSmoothingFactor;
            set
            {
                leanSmoothingFactor = value;

                if (MotorcycleController != null)
                    MotorcycleController.LeanSmoothingFactor = value;
            }
        }

        #endregion

        #region Settings

        protected override VehicleControllerSettings CreateControllerSettings()
            => MotorcycleControllerSettings.Create();

        protected override VehicleController ResolveController(VehicleConstraint constraint)
            => constraint.GetController<MotorcycleController>(handle => new MotorcycleController(handle));

        protected override void ApplyControllerSettings(VehicleControllerSettings settings)
        {
            base.ApplyControllerSettings(settings);

            MotorcycleControllerSettings motorcycleSettings = (MotorcycleControllerSettings)settings;
            motorcycleSettings.MaxLeanAngle = maxLeanAngle * Mathf.Deg2Rad;
            motorcycleSettings.LeanSpringConstant = leanSpringConstant;
            motorcycleSettings.LeanSpringDamping = leanSpringDamping;
            motorcycleSettings.LeanSpringIntegrationCoefficient = leanSpringIntegrationCoefficient;
            motorcycleSettings.LeanSpringIntegrationCoefficientDecay = leanSpringIntegrationCoefficientDecay;
            motorcycleSettings.LeanSmoothingFactor = leanSmoothingFactor;
        }

        protected override void OnSetupCompleted()
        {
            base.OnSetupCompleted();

            LeanController = enableLeanController;
            LeanSteeringLimit = enableLeanSteeringLimit;
        }

        #endregion
    }
}
