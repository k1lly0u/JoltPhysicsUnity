using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Serialization;

namespace Jolt.Physics
{
    /// <summary>
    /// Abstract base for vehicle constraints. Handles the chassis body, vehicle frame, anti-roll bars, wheel
    /// collision with its cast shape, layers and ignored bodies, and the engine and transmission readouts.
    /// Subclasses provide the wheels and the wheeled, motorcycle or tracked vehicle controller.
    /// https://jrouwe.github.io/JoltPhysics/class_vehicle_constraint.html
    /// </summary>
    [JoltDocs("class_vehicle_constraint.html")]
    [JoltSource("Physics/Vehicle/VehicleConstraint.h")]
    [JoltWraps("VehicleConstraint", "VehicleConstraintSettings", "VehicleCollisionTester")]
    public abstract partial class VehiclePhysicsConstraint : PhysicsConstraint, ISerializationCallbackReceiver
    {
        #region Fields

        /// <summary>
        /// The rigid body that acts as the chassis. When left empty the vehicle uses the <see cref="RigidPhysicsBody"/> on its own
        /// GameObject. The vehicle is built once the chassis body exists.
        /// </summary>
        [Header("Chassis")]
        [SerializeField, Tooltip("Rigid body that acts as the vehicle's chassis. If left empty, the component will look for a RigidPhysicsBody on the same GameObject.")]
        protected RigidPhysicsBody chassis;

        /// <summary>The up direction in chassis local space. Jolt uses it to tell when the vehicle is upside down.</summary>
        [Header("Vehicle Constraint")]
        [SerializeField, Tooltip("Up direction in chassis-local space. Used to detect when the vehicle is on its roof.")]
        protected Vector3 up = Vector3.up;

        /// <summary>The forward direction of the vehicle in chassis local space. <see cref="ForwardSpeed"/> is measured along it.</summary>
        [SerializeField, Tooltip("Forward direction of the vehicle in chassis-local space.")]
        protected Vector3 forward = Vector3.forward;

        /// <summary>
        /// The largest pitch or roll angle in degrees at which the suspension still pushes. Past it the vehicle slides instead
        /// of sticking to walls. Defaults to 180, which never cuts the suspension. See <see cref="MaxPitchRollAngle"/>.
        /// </summary>
        [SerializeField, Range(0f, 180f), Tooltip("Maximum pitch and roll angle in degrees. Beyond this angle suspension forces become 0, which lets the vehicle slide rather than stick to walls. Applies live.")]
        protected float maxPitchRollAngle = 180f;

        /// <summary>Anti-roll bars that link pairs of wheels, usually one per axle. Bars with a missing wheel are skipped.</summary>
        [Header("Anti-Roll Bars")]
        [SerializeField, Tooltip("Anti-roll bars linking pairs of wheels, usually one per axle. Optional.")]
        protected AntiRollBarConfig[] antiRollBars = Array.Empty<AntiRollBarConfig>();

        /// <summary>
        /// The object layer the wheel casts use. The layer collision matrix decides what the wheels can hit. 0 means the
        /// configuration's default moving layer. See <see cref="EffectiveCollisionLayer"/>.
        /// </summary>
        [Header("Wheel Collision")]
        [SerializeField, Tooltip("Object layer of the wheel casts. The layer collision matrix decides which layers the wheels can hit. Layer 0 means the configuration's default moving layer, which hits static geometry.")]
        [ObjectLayer]
        protected uint collisionLayer;

        /// <summary>An extra layer filter for the wheel casts on top of the layer matrix. See <see cref="WheelCollisionMask"/>.</summary>
        [SerializeField, Tooltip("Wheels only hit these layers, on top of the layer matrix. Everything adds no extra filter.")]
        protected JoltLayerMask wheelCollisionMask = JoltLayerMask.Everything;

        // Scenes saved before the mask became a JoltLayerMask hold it as an int under the old name. OnAfterDeserialize reads it.
        [SerializeField, HideInInspector, FormerlySerializedAs("wheelCollisionMask")]
        private int legacyWheelCollisionMask = ~0;

        /// <summary>
        /// Bodies the wheels never hit, such as a towed trailer or cargo. The chassis is always ignored.
        /// Change it at runtime with <see cref="IgnoreBody"/> and <see cref="StopIgnoringBody"/>.
        /// </summary>
        [SerializeField, Tooltip("Bodies the wheels never hit, for example a towed trailer or cargo on the bed. The chassis is always ignored.")]
        protected PhysicsBody[] ignoredBodies = Array.Empty<PhysicsBody>();

        /// <summary>The steepest slope in degrees on which a wheel still counts as touching the ground. Used by the Ray and Sphere modes. Defaults to 80.</summary>
        [SerializeField, Range(0f, 90f), Tooltip("Maximum slope angle in degrees on which a wheel still counts as grounded. Used by the Ray and Sphere modes.")]
        protected float collisionMaxSlopeAngle = 80f;

        /// <summary>The shape each wheel casts to find the ground. Defaults to <see cref="CollisionMode.Cylinder"/>. See <see cref="WheelCollisionMode"/>.</summary>
        [SerializeField, Tooltip("Shape cast for each wheel. Ray is cheapest. Cylinder matches the wheel shape and handles curbs best. Applies live.")]
        protected CollisionMode collisionMode = CollisionMode.Cylinder;

        [SerializeField, Min(0f), ShowIf(nameof(collisionMode), CollisionMode.Sphere), Tooltip("Radius of the cast sphere. 0 uses the largest wheel radius.")]
        private float sphereTestRadius;

        [SerializeField, Range(0f, 1f), ShowIf(nameof(collisionMode), CollisionMode.Cylinder), Tooltip("Fraction of half the wheel width, or of the wheel radius if smaller, used as convex radius. 0 uses Jolt's default 0.1.")]
        private float cylinderTestRadiusFraction;

        [Header("Simulation")]
        [SerializeField, Min(1), Tooltip("Physics steps between wheel collision tests while the vehicle is active. 1 tests every step. Higher saves CPU for distant vehicles. Applies live.")]
        private int collisionTestIntervalActive = 1;

        [SerializeField, Min(0), Tooltip("Physics steps between wheel collision tests while the chassis is asleep. 0 never tests, and the vehicle wakes when something hits it. Applies live.")]
        private int collisionTestIntervalInactive = 1;

        [SerializeField, Tooltip("Use a custom gravity for this vehicle, for example on a planet or a wall. Applies live.")]
        private bool overrideGravity;

        [SerializeField, ShowIf(nameof(overrideGravity)), Tooltip("Gravity in m/s² used by the vehicle when Override Gravity is on.")]
        private Vector3 gravity = new Vector3(0f, -9.81f, 0f);

        private VehicleConstraint _constraint;
        private VehicleController _controller;

        private VehicleCollisionTester[] _collisionTesters;
        private PhysicsStepListener _stepListener;

        #endregion

        #region Properties

        /// <summary>The rigid body that acts as the chassis.</summary>
        public RigidPhysicsBody Chassis => chassis;

        /// <summary>The native Jolt engine of this vehicle, or null before the vehicle is built.</summary>
        public abstract unsafe VehicleEngine* Engine { get; }

        /// <summary>The native Jolt transmission of this vehicle, or null before the vehicle is built.</summary>
        public abstract unsafe VehicleTransmission* Transmission { get; }

        /// <summary>
        /// The Jolt controller that drives the vehicle, typed as the wheeled, motorcycle or tracked controller.
        /// Null until the vehicle is built.
        /// </summary>
        public VehicleController Controller => _controller;

        /// <summary>The native Jolt vehicle constraint, or null while the vehicle is not built.</summary>
        public new VehicleConstraint Constraint => IsValid ? (VehicleConstraint)NativeObject : null;

        /// <summary>Number of wheels this vehicle has.</summary>
        public int NumberOfWheels => WheelCount;

        /// <summary>Object layer of the wheel casts. The chosen one, or the default moving layer when 0 is chosen.</summary>
        public uint EffectiveCollisionLayer
        {
            get
            {
                if (collisionLayer != 0)
                    return collisionLayer;

                Configuration.JoltConfiguration config = Jolt.Configuration;
                return config ? config.DefaultMovingLayer : 1u;
            }
        }

        /// <summary>Wheel cast shape. Applies live.</summary>
        public CollisionMode WheelCollisionMode
        {
            get => collisionMode;
            set
            {
                collisionMode = value;
                ApplyCollisionTester();
            }
        }

        /// <summary>Wheels only hit object layers in this mask. Everything adds no extra filter. Applies live.</summary>
        public JoltLayerMask WheelCollisionMask
        {
            get => wheelCollisionMask;
            set
            {
                wheelCollisionMask = value;
                ApplyWheelCollisionFilters();
            }
        }

        /// <summary>Maximum pitch and roll angle in degrees. Applies live.</summary>
        public float MaxPitchRollAngle
        {
            get => maxPitchRollAngle;
            set
            {
                maxPitchRollAngle = Mathf.Clamp(value, 0f, 180f);
                if (_constraint != null)
                    _constraint.SetMaxPitchRollAngle(maxPitchRollAngle * Mathf.Deg2Rad);
            }
        }

        /// <summary>Custom gravity for this vehicle, or null to use the world's. Applies live.</summary>
        public Vector3? GravityOverride
        {
            get => overrideGravity ? gravity : null;
            set
            {
                overrideGravity = value.HasValue;
                if (value.HasValue)
                    gravity = value.Value;

                ApplyGravityOverride();
            }
        }

        /// <summary>Engine speed in revolutions per minute.</summary>
        public unsafe float EngineRPM
        {
            get
            {
                VehicleEngine* engine = Engine;
                return engine != null ? engine->GetCurrentRPM() : 0f;
            }
        }

        /// <summary>Current gear. 1, 2 and up are forward, -1, -2 and down are reverse, and 0 is neutral.</summary>
        public unsafe int CurrentGear
        {
            get
            {
                VehicleTransmission* transmission = Transmission;
                return transmission != null ? transmission->GetCurrentGear() : 0;
            }
        }

        /// <summary>Clutch engagement, from 0 when open to 1 when fully engaged.</summary>
        public unsafe float ClutchFriction
        {
            get
            {
                VehicleTransmission* transmission = Transmission;
                return transmission != null ? transmission->GetClutchFriction() : 0f;
            }
        }

        /// <summary>True while an automatic gear change is in progress.</summary>
        public unsafe bool IsSwitchingGear
        {
            get
            {
                VehicleTransmission* transmission = Transmission;
                return transmission != null && transmission->IsSwitchingGear();
            }
        }

        /// <summary>Speed of the chassis along its forward axis in m/s, negative when reversing.</summary>
        public float ForwardSpeed
        {
            get
            {
                if (!chassis || !chassis.IsValid)
                    return 0f;

                Vector3 velocity = (Vector3)chassis.GetLinearVelocity();
                Vector3 worldForward = chassis.transform.TransformDirection(forward.normalized);
                return Vector3.Dot(velocity, worldForward);
            }
        }

        #endregion

        #region Settings

        /// <summary>Number of wheels this vehicle has, including any non-driven ones.</summary>
        protected abstract int WheelCount { get; }

        /// <summary>The wheel component for wheel index <paramref name="index"/>.</summary>
        protected abstract VehicleWheel GetWheelComponent(int index);

        /// <summary>Allocates and configures a single wheel's settings. Called once per wheel during creation.</summary>
        protected abstract WheelSettings CreateWheelSettings(int index);

        /// <summary>Wraps native wheel <paramref name="index"/> as its concrete type, WheelWV or WheelTV.</summary>
        protected abstract Wheel WrapWheel(VehicleConstraint constraint, uint index);

        /// <summary>Builds the strongly typed <see cref="VehicleControllerSettings"/> that describes the engine, transmission and the rest.</summary>
        protected abstract VehicleControllerSettings CreateControllerSettings();

        /// <summary>
        /// Wraps the constraint's runtime controller as its concrete wheeled, tracked or motorcycle type.
        /// The generated <see cref="VehicleConstraint.GetController"/> only yields a base
        /// <see cref="VehicleController"/>, so each vehicle resolves the correctly typed wrapper itself.
        /// </summary>
        protected abstract VehicleController ResolveController(VehicleConstraint constraint);

        /// <summary>
        /// Called while the vehicle is built, after <see cref="CreateControllerSettings"/>, so a subclass can change the
        /// controller settings before Jolt creates the vehicle. The base does nothing.
        /// </summary>
        protected virtual void ApplyControllerSettings(VehicleControllerSettings settings)
        {
        }

        /// <summary>
        /// Called while the vehicle is built to fill in the constraint settings. The base adds the anti-roll bars, so
        /// overrides should call it.
        /// </summary>
        protected virtual void ApplyConstraintSettings(VehicleConstraintSettings settings)
        {
            for (int i = 0; i < antiRollBars?.Length; i++)
            {
                AntiRollBarConfig src = antiRollBars[i];
                if (src == null || !src.leftWheel || !src.rightWheel || !src.leftWheel.IsValid || !src.rightWheel.IsValid)
                    continue;

                settings.AddAntiRollBar((uint)src.leftWheel.WheelIndex, (uint)src.rightWheel.WheelIndex, src.stiffness);
            }
        }

        protected override CreateReadiness GetCreateReadiness(out string error)
        {
            error = null;

            if (!chassis)
                chassis = GetComponent<RigidPhysicsBody>();

            if (!chassis)
            {
                error = $"{GetType().Name} requires a RigidPhysicsBody chassis. Assign one or add it to this GameObject.";
                return CreateReadiness.Invalid;
            }

            if (WheelCount <= 0)
            {
                error = $"{GetType().Name} requires at least one wheel.";
                return CreateReadiness.Invalid;
            }

            for (int i = 0; i < WheelCount; i++)
            {
                if (!GetWheelComponent(i))
                {
                    error = $"{GetType().Name}: wheel {i} is not assigned.";
                    return CreateReadiness.Invalid;
                }
            }

            return chassis.IsValid ? CreateReadiness.Ready : CreateReadiness.Waiting;
        }

        protected override void OnConstraintCreated()
        {
            base.OnConstraintCreated();
            OnSetupCompleted();
        }

        /// <summary>
        /// Runs right after the native vehicle is created. The base resolves the controller, links each
        /// <see cref="VehicleWheel"/> to its native wheel, sets up wheel collision and gravity, and registers the vehicle
        /// as a step listener so it simulates. Overrides must call it first.
        /// </summary>
        protected virtual void OnSetupCompleted()
        {
            // The generated GetController() only returns a base VehicleController. Each vehicle resolves its
            // concrete controller type so subclass down-casts succeed.
            _controller = ResolveController(_constraint);
            _controller.ReleaseOwnership(); // Owned by the VehicleConstraint.

            for (int i = 0; i < WheelCount; i++)
            {
                VehicleWheel wheel = GetWheelComponent(i);
                if (!wheel || !wheel.IsValid)
                    continue;

                Wheel native = WrapWheel(_constraint, (uint)wheel.WheelIndex);
                native.ReleaseOwnership(); // Owned by the VehicleConstraint.
                wheel.SetWheel(native);
            }

            CreateCollisionTesters();
            ApplyCollisionTester();
            ApplyWheelCollisionFilters();
            ApplyStepIntervals();
            ApplyGravityOverride();

            // A vehicle must be a step listener for its integrator to run. AsPhysicsStepListener is only a view of
            // the VehicleConstraint itself through Jolt's multiple inheritance, so the wrapper must not own it.
            _stepListener = _constraint.AsPhysicsStepListener();
            _stepListener.ReleaseOwnership();
            Jolt.PhysicsSystem.AddStepListener(_stepListener);
        }

        #endregion

        #region Construction

        private VehicleConstraintSettings CreateVehicleConstraint()
        {
            VehicleConstraintSettings constraintSettings = VehicleConstraintSettings.Create();
            ApplyCommonSettings(constraintSettings);
            constraintSettings.Enabled = true;
            constraintSettings.Up = up.sqrMagnitude > 0f ? up.normalized : Vector3.up;
            constraintSettings.Forward = forward.sqrMagnitude > 0f ? forward.normalized : Vector3.forward;
            constraintSettings.MaxPitchRollAngle = maxPitchRollAngle * Mathf.Deg2Rad;

            return constraintSettings;
        }

        private void CreateWheels(VehicleConstraintSettings constraintSettings)
        {
            for (int i = 0; i < WheelCount; i++)
            {
                GetWheelComponent(i).Bind(this);
                WheelSettings wheelSettings = CreateWheelSettings(i);
                constraintSettings.AddWheel(wheelSettings);
            }
        }

        #endregion

        #region Native Factory

        private void BuildSettings(out VehicleControllerSettings controllerSettings, out VehicleConstraintSettings constraintSettings)
        {
            constraintSettings = CreateVehicleConstraint();

            // Wheels first so every VehicleWheel knows its index before differentials, tracks and anti-roll bars use it.
            CreateWheels(constraintSettings);

            controllerSettings = CreateControllerSettings();

            ApplyControllerSettings(controllerSettings);
            ApplyConstraintSettings(constraintSettings);

            constraintSettings.Controller = controllerSettings;
        }

        /// <summary>The settings objects are not needed once the constraint has been constructed.</summary>
        private void DisposeSettings(VehicleControllerSettings controllerSettings, VehicleConstraintSettings constraintSettings)
        {
            for (int i = 0; i < WheelCount; i++)
                constraintSettings.GetWheel((uint)i).Dispose();

            controllerSettings.Dispose();
            constraintSettings.Dispose();
        }

        protected override Constraint CreateConstraint()
        {
            BodyID chassisID = chassis.BodyID;

            BuildSettings(out VehicleControllerSettings controllerSettings, out VehicleConstraintSettings constraintSettings);

            // The Body view is only valid inside the lock. VehicleConstraint keeps the pointer internally.
            BodyLockInterface lockInterface = Jolt.PhysicsSystem.GetBodyLockInterface();
            using (BodyLockWrite chassisLock = BodyLockWrite.Create(lockInterface, chassisID))
            {
                if (!chassisLock.Succeeded())
                {
                    DisposeSettings(controllerSettings, constraintSettings);
                    throw new InvalidOperationException("Chassis body could not be locked for vehicle constraint creation.");
                }

                _constraint = VehicleConstraint.Create(chassisLock.GetBody(), constraintSettings);
            }

            DisposeSettings(controllerSettings, constraintSettings);

            return _constraint;
        }

        protected override void ApplyRuntimeSettings()
        {
            base.ApplyRuntimeSettings();
            MaxPitchRollAngle = maxPitchRollAngle;
            ApplyCollisionTester();
            ApplyWheelCollisionFilters();
            ApplyStepIntervals();
            ApplyGravityOverride();
        }

        protected override void NativeDestroy()
        {
            if (_stepListener != null)
            {
                Jolt.PhysicsSystem.RemoveStepListener(_stepListener);
                _stepListener.Dispose(); // Non-owning view.
                _stepListener = null;
            }

            for (int i = 0; i < WheelCount; i++)
            {
                VehicleWheel wheel = GetWheelComponent(i);
                if (wheel)
                    wheel.SetWheel(null);
            }

            if (_constraint != null)
                _constraint.VehicleCollisionTester = null;

            DestroyCollisionTesters();

            // The controller is owned by the native constraint and dies with it.
            _controller = null;

            base.NativeDestroy();
            _constraint = null;
        }

        #endregion

        #region Wheel Collision

        private void CreateCollisionTesters()
        {
            float3 worldUp = math.normalizesafe((float3)up, new float3(0f, 1f, 0f));
            float slope = collisionMaxSlopeAngle * Mathf.Deg2Rad;
            ObjectLayer layer = new ObjectLayer(EffectiveCollisionLayer);

            float sphereRadius = sphereTestRadius;
            if (sphereRadius <= 0f)
            {
                for (int i = 0; i < WheelCount; i++)
                {
                    VehicleWheel wheel = GetWheelComponent(i);
                    if (wheel)
                        sphereRadius = Mathf.Max(sphereRadius, wheel.Radius);
                }
                if (sphereRadius <= 0f)
                    sphereRadius = 0.3f;
            }

            float cylinderFraction = cylinderTestRadiusFraction > 0f ? cylinderTestRadiusFraction : 0.1f;

            _collisionTesters = new VehicleCollisionTester[]
            {
                VehicleCollisionTesterRay.Create(layer, worldUp, slope),
                VehicleCollisionTesterCastSphere.Create(layer, sphereRadius, worldUp, slope),
                VehicleCollisionTesterCastCylinder.Create(layer, cylinderFraction),
            };
        }

        private void DestroyCollisionTesters()
        {
            if (_collisionTesters != null)
            {
                for (int i = 0; i < _collisionTesters.Length; i++)
                {
                    VehicleCollisionTester tester = _collisionTesters[i];
                    if (tester == null)
                        continue;

                    ClearWheelCollisionFilters(tester);
                    tester.Dispose();
                }
                _collisionTesters = null;
            }

            DestroyWheelCollisionFilters();
        }

        private void ApplyCollisionTester()
        {
            if (_constraint == null || _collisionTesters == null)
                return;

            _constraint.VehicleCollisionTester = _collisionTesters[Mathf.Clamp((int)collisionMode, 0, _collisionTesters.Length - 1)];
        }

        /// <summary>Wheels will no longer hit <paramref name="body"/>, for example a trailer that was just attached.</summary>
        public void IgnoreBody(PhysicsBody body)
        {
            if (!body || Array.IndexOf(ignoredBodies, body) >= 0)
                return;

            Array.Resize(ref ignoredBodies, ignoredBodies.Length + 1);
            ignoredBodies[^1] = body;
            ApplyWheelCollisionFilters();
        }

        /// <summary>Wheels can hit <paramref name="body"/> again.</summary>
        public void StopIgnoringBody(PhysicsBody body)
        {
            int index = Array.IndexOf(ignoredBodies, body);
            if (index < 0)
                return;

            List<PhysicsBody> list = new(ignoredBodies);
            list.RemoveAt(index);
            ignoredBodies = list.ToArray();
            ApplyWheelCollisionFilters();
        }

        /// <summary>Bodies the wheels currently ignore. The chassis is always ignored too.</summary>
        public IReadOnlyList<PhysicsBody> IgnoredBodies => ignoredBodies;

        private void ApplyStepIntervals()
        {
            if (_constraint == null)
                return;

            _constraint.NumStepsBetweenCollisionTestActive = (uint)Mathf.Max(1, collisionTestIntervalActive);
            _constraint.NumStepsBetweenCollisionTestInactive = (uint)Mathf.Max(0, collisionTestIntervalInactive);
        }

        private void ApplyGravityOverride()
        {
            if (_constraint == null)
                return;

            if (overrideGravity)
                _constraint.OverrideGravity(gravity);
            else
                _constraint.ResetGravityOverride();
        }

        #endregion

        #region Driver Helpers

        /// <summary>Wakes the chassis when the driver gives any input, so a sleeping vehicle responds.</summary>
        protected void WakeOnInput(float a, float b, float c, float d)
        {
            if ((a != 0f || b != 0f || c != 0f || d != 0f) && chassis && chassis.IsValid)
                Jolt.PhysicsSystem.BodyInterface.ActivateBody(chassis.BodyID);
        }

        /// <summary>
        /// Puts a manual transmission in <paramref name="gear"/> with the given clutch engagement. 1 and up are
        /// forward, -1 and down are reverse, and 0 is neutral. In Auto mode the transmission may switch again on its own.
        /// </summary>
        public unsafe void SetGear(int gear, float clutchFriction = 1f)
        {
            VehicleTransmission* transmission = Transmission;
            if (transmission != null)
                transmission->Set(gear, Mathf.Clamp01(clutchFriction));
        }

        #endregion

        #region Editor

#if UNITY_EDITOR
        protected override void OnValidate()
        {
            base.OnValidate();
            collisionTestIntervalActive = Mathf.Max(1, collisionTestIntervalActive);
            collisionTestIntervalInactive = Mathf.Max(0, collisionTestIntervalInactive);
        }
#endif

        void ISerializationCallbackReceiver.OnBeforeSerialize()
        {
        }

        // An old int mask is read into the legacy field. Its default ~0 is also the new field's default.
        void ISerializationCallbackReceiver.OnAfterDeserialize()
        {
            if (legacyWheelCollisionMask == ~0)
                return;

            wheelCollisionMask = legacyWheelCollisionMask;
            legacyWheelCollisionMask = ~0;
        }

        #endregion
    }

    /// <summary>The shape each wheel casts against the ground to find its contact point.</summary>
    public enum CollisionMode
    {
        /// <summary>A single ray straight down the suspension. The cheapest, but it can fall into gaps and catch on curbs.</summary>
        Ray = 0,
        /// <summary>A sphere cast down the suspension. Smoother than a ray over small bumps.</summary>
        Sphere = 1,
        /// <summary>A cylinder cast that matches the wheel shape. Handles curbs and edges best.</summary>
        Cylinder = 2,
    }
}
