using System;
using System.Collections.Generic;
using Jolt.Physics.Characters;
using Unity.Mathematics;
using Unity.Mathematics.Geometry;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.Serialization;

#if JOLT_DOUBLE_PRECISION
using JoltRVec3 = Unity.Mathematics.double4;
#else
using JoltRVec3 = Unity.Mathematics.float4;
#endif

namespace Jolt.Physics
{
    /// <summary>
    /// A rigid body, the Jolt counterpart of Unity's <c>Rigidbody</c>.
    ///
    /// <para>An assigned <c>Physics Shape</c> is used as is. Otherwise, like a Rigidbody with its colliders, the body
    /// gathers every enabled outermost shape on its GameObject and on child GameObjects, stopping at a child that
    /// has its own body, character or ragdoll. One shape on the body's own GameObject is used directly. Several
    /// shapes, or shapes on children, become a static compound with each child's transform relative to the body.
    /// Enabling or disabling a gathered shape rebuilds the compound at the next physics step.</para>
    ///
    /// <para>A kinematic body follows its Transform, moved by an Animator or a script, through MoveKinematic every
    /// physics step. A dynamic or static body whose Transform is moved from script is teleported. Dynamic bodies
    /// write their pose back to the Transform, interpolated when <see cref="interpolation"/> asks for it.</para>
    /// </summary>
    [AddComponentMenu("Jolt/Body/Rigid Body")]
    [JoltDocs("class_body_creation_settings.html")]
    [JoltSource("Physics/Body/Body.h")]
    [JoltWraps("Body", "BodyCreationSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "RigidPhysicsBody.html")]
    public class RigidPhysicsBody : PhysicsBody
    {
        #region Fields

        /// <summary>
        /// The shape the body is built from. When empty, the body gathers the shapes on its GameObject and children,
        /// the way a Rigidbody gathers its colliders.
        /// </summary>
        [SerializeField, Tooltip("Shape used to build this body. If left empty, the body gathers the shapes on this GameObject and on child GameObjects, like a Rigidbody gathers its colliders.")]
        protected PhysicsShape physicsShape;

        /// <summary>The motion type the body is created with. Defaults to dynamic.</summary>
        [SerializeField, Tooltip("Initial motion type of the body. Static, Kinematic or Dynamic.")]
        protected MotionType motionType = MotionType.Dynamic;

        [SerializeField, ShowIf(nameof(motionType), MotionType.Static), Tooltip("When this body is created as static, this setting tells the system to create a MotionProperties object so that the object can be switched to kinematic or dynamic.")]
        private bool allowDynamicOrKinematic;

        [SerializeField, ShowIf(nameof(motionType), MotionType.Kinematic), Tooltip("Move this kinematic body to its Transform every physics step, so an Animator or a script that moves the Transform drives it. MovePosition and MoveRotation work either way. When off, the Transform follows the body.")]
        private bool followTransform = true;

        [SerializeField, Tooltip("Which translational and rotational degrees of freedom are allowed for this body.")]
        private AllowedDOFs allowedDoFs = AllowedDOFs.All;

        [SerializeField, Tooltip("With None the Transform is set after every physics step. With Interpolate the Transform is blended between the last two physics steps every frame, for smooth motion at any frame rate.")]
        private BodyInterpolation interpolationMode = BodyInterpolation.None;

        [SerializeField, Tooltip("Rebuild the shape when the Transform scale of the body or of a gathered child shape changes at runtime, like Unity's colliders do. " +
                                 "Checked once per physics step. Turn off when you scale many bodies every step and rebuild them yourself with RebuildShape, or set the body's shape with BodyInterface.SetShape.")]
        private bool rebuildOnScaleChange = true;

        [Header("Motion")]
        [SerializeField, Tooltip("Motion quality mode used for continuous collision behavior and tunneling resistance.")]
        private MotionQuality motionQuality = MotionQuality.Discrete;

        // Field names differ from the serialized names so the Rigidbody-style properties can use Unity's names.
        [SerializeField, FormerlySerializedAs("angularDamping"), Tooltip("Angular damping factor applied every simulation step.")]
        private float angularDampingFactor = 0.05f;

        [SerializeField, FormerlySerializedAs("maxAngularVelocity"), Tooltip("Maximum allowed angular velocity magnitude in rad/s.")]
        private float maxAngularSpeed = 250.0f;

        [SerializeField, Tooltip("Scales inertia tensor, where values greater than 1 make rotation harder.")]
        private float inertiaMultiplier = 1.0f;

        [SerializeField, Tooltip("Controls how explicit mass properties are interpreted by the solver.")]
        private OverrideMassProperties overrideMassProperties = OverrideMassProperties.CalculateMassAndInertia;

        [SerializeField, FormerlySerializedAs("mass"), Min(0f), HideIf(nameof(overrideMassProperties), OverrideMassProperties.CalculateMassAndInertia), Tooltip("Explicit mass in kilograms. Used when Override Mass Properties is 'Calculate Inertia' or 'Mass And Inertia Provided', and ignored for 'Calculate Mass And Inertia'.")]
        private float explicitMass = 1.0f;

        [SerializeField, ShowIf(nameof(overrideMassProperties), OverrideMassProperties.MassAndInertiaProvided), Tooltip("Explicit inertia tensor diagonal in kg·m². Used only when Override Mass Properties is 'Mass And Inertia Provided'.")]
        private Vector3 inertiaDiagonal = Vector3.one;

        [SerializeField, Tooltip("Enable manifold reduction to reduce contact points for similar contact manifolds.")]
        private bool useManifoldReduction = true;

        [SerializeField, Tooltip("Enable enhanced internal edge removal for smoother contact behavior on stitched geometry.")]
        private bool enhancedInternalEdgeRemoval;

        [Header("Simulation")]
        [SerializeField, Tooltip("Treat this body as a sensor, like a trigger. It generates contacts but does not resolve collision impulses.")]
        private bool isSensor;

        [SerializeField, Tooltip("Enable gyroscopic force for more physically accurate angular response at high spin rates.")]
        private bool applyGyroscopicForce;

        [SerializeField, Tooltip("Allow a kinematic body to collide with non-dynamic bodies as configured by Jolt collision rules.")]
        private bool collideKinematicVsNonDynamic;

        [SerializeField, Tooltip("Override the number of position solver iterations for this body. 0 uses the system default.")]
        private uint numPositionStepsOverride;

        [SerializeField, Tooltip("Override the number of velocity solver iterations for this body. 0 uses the system default.")]
        private uint numVelocityStepsOverride;

        #endregion

        #region Private Fields

        // Shapes the body was built from, either the assigned shape or the gathered ones.
        private readonly List<PhysicsShape> _bodyShapes = new();
        private bool _usesAssignedShape;
        private PhysicsShape _claimedShape;

        // Mass and local center of mass of the shape the body was last built with.
        private float _builtMass;
        private Vector3 _builtCenterOfMass;

        private Vector3? _centerOfMassOverride;
        private float _gravityFactorBeforeDisable = 1f;
        private bool _warnedNoShape;

        private static readonly HashSet<RigidPhysicsBody> PendingShapeRebuild = new();

        // Transforms whose lossyScale went into the built shape, with that scale, for rebuildOnScaleChange.
        private readonly List<Transform> _scaleSources = new();
        private readonly List<Vector3> _builtScales = new();

        // Enabled bodies with rebuildOnScaleChange on, checked before every physics step.
        private static readonly List<RigidPhysicsBody> ScaleWatched = new();
        private int _scaleWatchIndex = -1;

        static RigidPhysicsBody()
        {
            Jolt.OnShutdown += () => PendingShapeRebuild.Clear();
        }

        #endregion

        #region Properties

        public override bool ShouldSyncTransform => true;

        protected override BodySyncMode SyncMode => motionType switch
        {
            MotionType.Static => BodySyncMode.Static,
            MotionType.Kinematic => followTransform ? BodySyncMode.Kinematic : BodySyncMode.KinematicWriteBack,
            _ => BodySyncMode.Dynamic,
        };

        protected override bool InterpolatesTransform => interpolationMode == BodyInterpolation.Interpolate && motionType != MotionType.Static;

        protected override MotionType LayerMotionType => motionType;

        /// <summary>
        /// Whether the body is static, kinematic or dynamic, like toggling <c>Rigidbody.isKinematic</c>. Changing it on a
        /// live body switches it in place, or rebuilds it when it was created static without
        /// the Allow Dynamic Or Kinematic option. A body whose mass is zero or invalid cannot become dynamic and keeps its old type.
        /// </summary>
        public MotionType MotionType
        {
            get => motionType;
            set
            {
                if (value == motionType)
                    return;

                MotionType previous = motionType;
                motionType = value;

                if (!IsValid)
                    return;

                // A body created static without motion properties can only change by being rebuilt.
                if (previous == MotionType.Static && !CanBeKinematicOrDynamic())
                {
                    RebuildNativeBody();
                    return;
                }

                if (value == MotionType.Dynamic && !(float.IsFinite(_builtMass) && _builtMass > 0f))
                {
                    Debug.LogWarning($"[Jolt] RigidPhysicsBody '{name}' cannot become Dynamic: its mass resolves to {_builtMass}. " +
                                     "Set Override Mass Properties and a positive Mass, or use a shape that has volume.", this);

                    motionType = previous;
                    return;
                }

                BI.SetMotionType(BodyID, value, value == MotionType.Static ? Activation.DontActivate : Activation.Activate);
                if (!UsesExplicitObjectLayer)
                    BI.SetObjectLayer(BodyID, EffectiveObjectLayer);

                RefreshTransformSync();
            }
        }

        /// <summary>True when a kinematic body follows its Transform every physics step, as the inspector tooltip explains.</summary>
        public bool FollowTransform
        {
            get => followTransform;
            set
            {
                if (followTransform == value)
                    return;

                followTransform = value;
                RefreshTransformSync();
            }
        }

        /// <summary>
        /// True by default, to rebuild the shape at the next physics step when the Transform scale of the body or of a
        /// gathered child shape changed, like Unity's colliders do. When false, call <see cref="RebuildShape"/> yourself.
        /// </summary>
        public bool RebuildOnScaleChange
        {
            get => rebuildOnScaleChange;
            set
            {
                rebuildOnScaleChange = value;
                UpdateScaleWatch();
            }
        }

        /// <summary>Allowed degrees of freedom. Changing them on a live body rebuilds its mass properties.</summary>
        public AllowedDOFs AllowedDOFs
        {
            get => allowedDoFs;
            set
            {
                if (value == allowedDoFs)
                    return;

                if (value == AllowedDOFs.None)
                {
                    Debug.LogWarning($"[Jolt] RigidPhysicsBody '{name}': a body needs at least one degree of freedom (Jolt cannot lock " +
                                     "all of them). Make it kinematic or static instead. The change was ignored.", this);

                    return;
                }

                allowedDoFs = value;
                ApplyBodySettingsLive(rebuildShape: false);
            }
        }

        /// <summary>The shapes this body was built from. Empty until the body exists.</summary>
        public IReadOnlyList<PhysicsShape> Colliders => _bodyShapes;

        /// <summary>
        /// The material of the body's root shape, or null. The root shape is the assigned shape, else the gathered shape
        /// on this GameObject, else the only gathered shape. When set, the body's friction and restitution come from it
        /// instead of the body's own values, so contacts against surfaces without a material behave like the material says.
        /// </summary>
        public PhysicsMaterialAsset RootSurfaceMaterial
        {
            get
            {
                PhysicsShape root = physicsShape;
                if (!root)
                {
                    foreach (PhysicsShape shape in _bodyShapes)
                    {
                        if (shape && shape.gameObject == gameObject)
                        {
                            root = shape;
                            break;
                        }
                    }
                }

                if (!root && _bodyShapes.Count == 1)
                    root = _bodyShapes[0];

                return root ? root.SurfaceMaterial : null;
            }
        }

        #endregion

        #region Rigidbody-style API

        // These mirror UnityEngine.Rigidbody so gameplay code ports with few changes. Members below keep Unity's
        // lower-case names. The float3 and JoltRVec3 methods on PhysicsBody remain the Jolt-style API.

        /// <summary>Linear velocity of the center of mass in world space, like <c>Rigidbody.velocity</c>.</summary>
        // ReSharper disable InconsistentNaming
        public Vector3 velocity
        {
            get => linearVelocity;
            set => linearVelocity = value;
        }

        /// <summary>Linear velocity of the center of mass in world space, like <c>Rigidbody.linearVelocity</c>.</summary>
        public Vector3 linearVelocity
        {
            get => IsValid ? (Vector3)BI.GetLinearVelocity(BodyID) : Vector3.zero;
            set { if (IsValid && motionType != MotionType.Static) { BI.SetLinearVelocity(BodyID, value); BI.ResetSleepTimer(BodyID); } }
        }

        /// <summary>Angular velocity in world space, radians per second.</summary>
        public Vector3 angularVelocity
        {
            get => IsValid ? (Vector3)BI.GetAngularVelocity(BodyID) : Vector3.zero;
            set { if (IsValid && motionType != MotionType.Static) { BI.SetAngularVelocity(BodyID, value); BI.ResetSleepTimer(BodyID); } }
        }

        /// <summary>
        /// The body's position in the simulation. Setting it teleports the body without interpolation. The Transform
        /// follows after the next physics step, or at once for static and Transform-following kinematic bodies.
        /// </summary>
        public Vector3 position
        {
            get => IsValid ? ToVector3(BI.GetPosition(BodyID)) : transform.position;
            set => Teleport(value, IsValid ? (Quaternion)BI.GetRotation(BodyID) : transform.rotation);
        }

        /// <summary>The body's rotation in the simulation. Setting it teleports the body without interpolation.</summary>
        public Quaternion rotation
        {
            get => IsValid ? (Quaternion)BI.GetRotation(BodyID) : transform.rotation;
            set => Teleport(IsValid ? ToVector3(BI.GetPosition(BodyID)) : transform.position, value);
        }

        /// <summary>
        /// Mass in kilograms. Setting it switches "Calculate Mass And Inertia" to "Calculate Inertia", which scales the
        /// inertia of the shapes to the new mass, and applies it to the live body.
        /// </summary>
        public float mass
        {
            get => overrideMassProperties == OverrideMassProperties.CalculateMassAndInertia ? _builtMass : explicitMass;
            set
            {
                if (!(float.IsFinite(value) && value > 0f))
                {
                    Debug.LogWarning($"[Jolt] RigidPhysicsBody '{name}': mass must be positive (got {value}). Ignored.", this);
                    return;
                }

                explicitMass = value;
                if (overrideMassProperties == OverrideMassProperties.CalculateMassAndInertia)
                    overrideMassProperties = OverrideMassProperties.CalculateInertia;

                ApplyBodySettingsLive(rebuildShape: false);
            }
        }

        /// <summary>Center of mass relative to the Transform's position and rotation. Setting it overrides the computed one.</summary>
        public Vector3 centerOfMass
        {
            get
            {
                if (!IsValid)
                    return _centerOfMassOverride ?? _builtCenterOfMass;

                float3 offset = ToFloat3(BI.GetCenterOfMassPosition(BodyID)) - ToFloat3(BI.GetPosition(BodyID));
                return math.mul(math.inverse(BI.GetRotation(BodyID)), offset);
            }
            set
            {
                _centerOfMassOverride = value;
                ApplyBodySettingsLive(rebuildShape: true);
            }
        }

        /// <summary>Goes back to the center of mass computed from the shapes.</summary>
        public void ResetCenterOfMass()
        {
            if (_centerOfMassOverride == null)
                return;

            _centerOfMassOverride = null;
            ApplyBodySettingsLive(rebuildShape: true);
        }

        /// <summary>World-space center of mass.</summary>
        public Vector3 worldCenterOfMass => IsValid ? ToVector3(BI.GetCenterOfMassPosition(BodyID)) : transform.TransformPoint(centerOfMass);

        /// <summary>True for a kinematic body, like <c>Rigidbody.isKinematic</c>. Setting false makes a kinematic body dynamic.</summary>
        public bool isKinematic
        {
            get => motionType == MotionType.Kinematic;
            set
            {
                if (value)
                    MotionType = MotionType.Kinematic;
                else if (motionType == MotionType.Kinematic)
                    MotionType = MotionType.Dynamic;
            }
        }

        /// <summary>Whether gravity affects the body. Off sets the gravity factor to 0 and on restores the previous factor.</summary>
        public bool useGravity
        {
            get => gravityFactor != 0f;
            set
            {
                if (value == useGravity)
                    return;

                if (value)
                {
                    GravityFactor = _gravityFactorBeforeDisable != 0f ? _gravityFactorBeforeDisable : 1f;
                }
                else
                {
                    _gravityFactorBeforeDisable = gravityFactor;
                    GravityFactor = 0f;
                }
            }
        }

        /// <summary>Multiplier on the world gravity for this body. 1 is normal gravity.</summary>
        public float GravityFactor
        {
            get => gravityFactor;
            set
            {
                gravityFactor = value;
                if (IsValid && motionType != MotionType.Static)
                {
                    BI.SetGravityFactor(BodyID, value);
                    // A sleeping body would otherwise stay where it is. Unity wakes it on a useGravity change too.
                    if (BI.IsAdded(BodyID))
                        BI.ActivateBody(BodyID);
                }
            }
        }

        /// <summary>Linear damping, like <c>Rigidbody.linearDamping</c>.</summary>
        public new float linearDamping
        {
            get => base.linearDamping;
            set
            {
                base.linearDamping = value;
                WithMotionProperties(mp => mp.LinearDamping = value);
            }
        }

        /// <summary>Angular damping, like <c>Rigidbody.angularDamping</c>.</summary>
        public float angularDamping
        {
            get => angularDampingFactor;
            set
            {
                angularDampingFactor = value;
                WithMotionProperties(mp => mp.AngularDamping = value);
            }
        }

        /// <summary>Maximum angular speed in radians per second.</summary>
        public float maxAngularVelocity
        {
            get => maxAngularSpeed;
            set
            {
                maxAngularSpeed = value;
                if (IsValid && motionType != MotionType.Static)
                    BI.SetMaxAngularVelocity(BodyID, value);
            }
        }

        /// <summary>Maximum linear speed in meters per second.</summary>
        public new float maxLinearVelocity
        {
            get => base.maxLinearVelocity;
            set
            {
                base.maxLinearVelocity = value;
                if (IsValid && motionType != MotionType.Static)
                    BI.SetMaxLinearVelocity(BodyID, value);
            }
        }

        /// <summary>
        /// Frozen axes like <c>Rigidbody.constraints</c>, mapped onto Jolt's allowed degrees of freedom in world axes.
        /// Jolt does not support freezing every axis, so make the body kinematic instead.
        /// </summary>
        public RigidbodyConstraints constraints
        {
            get => (RigidbodyConstraints)((~(int)allowedDoFs & 0x3f) << 1);
            set => AllowedDOFs = (AllowedDOFs)(~((int)value >> 1) & 0x3f);
        }

        /// <summary>Render interpolation, like <c>Rigidbody.interpolation</c>.</summary>
        public BodyInterpolation interpolation
        {
            get => interpolationMode;
            set
            {
                if (interpolationMode == value)
                    return;

                interpolationMode = value;
                RefreshTransformSync();
            }
        }

        /// <summary>Puts the body to sleep, like <c>Rigidbody.Sleep</c>.</summary>
        public void Sleep()
        {
            if (IsInWorld && motionType != MotionType.Static)
                BI.DeactivateBody(BodyID);
        }

        /// <summary>Wakes the body up, like <c>Rigidbody.WakeUp</c>.</summary>
        public void WakeUp()
        {
            if (IsInWorld && motionType != MotionType.Static)
                BI.ActivateBody(BodyID);
        }

        /// <summary>True when the body is asleep or not in the world, like <c>Rigidbody.IsSleeping</c>.</summary>
        public bool IsSleeping() => !IsInWorld || motionType == MotionType.Static || !BI.IsActive(BodyID);

        /// <summary>Velocity of a world-space point on the body.</summary>
        public Vector3 GetPointVelocity(Vector3 worldPoint) => IsValid ? (Vector3)BI.GetPointVelocity(BodyID, ToRVec3(worldPoint)) : Vector3.zero;

        // ReSharper restore InconsistentNaming

        /// <summary>Adds a force, impulse or velocity change at the center of mass, like <c>Rigidbody.AddForce</c>.</summary>
        public void AddForce(Vector3 force, ForceMode mode = ForceMode.Force) => AddForce((float3)force, mode);

        /// <summary>Adds a force, impulse or velocity change at the center of mass.</summary>
        public void AddForce(in float3 force, ForceMode mode)
        {
            if (!CanReceiveForces)
                return;

            BodyID id = BodyID;
            switch (mode)
            {
                case ForceMode.Force:          BI.AddForce(id, force); break;
                case ForceMode.Impulse:        BI.AddImpulse(id, force); break;
                case ForceMode.VelocityChange: BI.AddLinearVelocity(id, force); break;
                case ForceMode.Acceleration:   BI.AddLinearVelocity(id, force * Time.fixedDeltaTime); break;
            }
            BI.ResetSleepTimer(id);
        }

        /// <summary>Adds a force in the body's local space, like <c>Rigidbody.AddRelativeForce</c>.</summary>
        public void AddRelativeForce(Vector3 force, ForceMode mode = ForceMode.Force) => AddRelativeForce((float3)force, mode);

        /// <summary>Adds a force in the body's local space.</summary>
        public void AddRelativeForce(in float3 force, ForceMode mode)
        {
            if (CanReceiveForces)
                AddForce(math.mul(BI.GetRotation(BodyID), force), mode);
        }

        /// <summary>Adds a force at a world-space position, which also produces a torque, like <c>Rigidbody.AddForceAtPosition</c>.</summary>
        public void AddForceAtPosition(Vector3 force, Vector3 position, ForceMode mode = ForceMode.Force)
            => AddForceAtPosition((float3)force, (float3)position, mode);

        /// <summary>Adds a force at a world-space position, which also produces a torque.</summary>
        public void AddForceAtPosition(in float3 force, in float3 position, ForceMode mode)
        {
            if (!CanReceiveForces)
                return;

            BodyID id = BodyID;
            JoltRVec3 point = ToRVec3(position);
            switch (mode)
            {
                case ForceMode.Force:          BI.AddForceAtPoint(id, force, point); break;
                case ForceMode.Impulse:        BI.AddImpulseAtPoint(id, force, point); break;
                case ForceMode.VelocityChange: BI.AddImpulseAtPoint(id, force * mass, point); break;
                case ForceMode.Acceleration:   BI.AddForceAtPoint(id, force * mass, point); break;
            }
            BI.ResetSleepTimer(id);
        }

        /// <summary>Adds a torque, angular impulse or angular velocity change, like <c>Rigidbody.AddTorque</c>.</summary>
        public void AddTorque(Vector3 torque, ForceMode mode = ForceMode.Force) => AddTorque((float3)torque, mode);

        /// <summary>Adds a torque, angular impulse or angular velocity change.</summary>
        public void AddTorque(in float3 torque, ForceMode mode)
        {
            if (!CanReceiveForces)
                return;

            BodyID id = BodyID;
            switch (mode)
            {
                case ForceMode.Force:          BI.AddTorque(id, torque); break;
                case ForceMode.Impulse:        BI.AddAngularImpulse(id, torque); break;
                case ForceMode.VelocityChange: BI.AddLinearAndAngularVelocity(id, float3.zero, torque); break;
                case ForceMode.Acceleration:   BI.AddLinearAndAngularVelocity(id, float3.zero, torque * Time.fixedDeltaTime); break;
            }
            BI.ResetSleepTimer(id);
        }

        /// <summary>Adds a torque in the body's local space, like <c>Rigidbody.AddRelativeTorque</c>.</summary>
        public void AddRelativeTorque(Vector3 torque, ForceMode mode = ForceMode.Force) => AddRelativeTorque((float3)torque, mode);

        /// <summary>Adds a torque in the body's local space.</summary>
        public void AddRelativeTorque(in float3 torque, ForceMode mode)
        {
            if (CanReceiveForces)
                AddTorque(math.mul(BI.GetRotation(BodyID), torque), mode);
        }

        /// <summary>
        /// Applies an explosion force, like <c>Rigidbody.AddExplosionForce</c>. The force points from the explosion to
        /// the closest point of the body's bounds and is applied at that point. It falls off linearly to 0 at
        /// <paramref name="explosionRadius"/>, and a radius of 0 means no falloff. <paramref name="upwardsModifier"/>
        /// moves the apparent explosion position down for the direction only, which lifts bodies.
        /// </summary>
        public void AddExplosionForce(float explosionForce, Vector3 explosionPosition, float explosionRadius, float upwardsModifier = 0f, ForceMode mode = ForceMode.Force)
            => AddExplosionForce(explosionForce, (float3)explosionPosition, explosionRadius, upwardsModifier, mode);

        /// <inheritdoc cref="AddExplosionForce(float, Vector3, float, float, ForceMode)"/>
        public void AddExplosionForce(float explosionForce, in float3 explosionPosition, float explosionRadius, float upwardsModifier, ForceMode mode)
        {
            if (!CanReceiveForces)
                return;

            MinMaxAABB bounds = GetWorldSpaceBounds();
            float3 closest = math.clamp(explosionPosition, bounds.Min, bounds.Max);

            float distance = math.distance(closest, explosionPosition);
            if (explosionRadius > 0f && distance > explosionRadius)
                return;

            float falloff = explosionRadius > 0f ? 1f - distance / explosionRadius : 1f;
            float3 origin = explosionPosition - new float3(0f, upwardsModifier, 0f);

            float3 direction = closest - origin;
            if (math.lengthsq(direction) < 1e-10f)
                direction = ToFloat3(BI.GetCenterOfMassPosition(BodyID)) - origin;

            if (math.lengthsq(direction) < 1e-10f)
                direction = new float3(0f, 1f, 0f);

            AddForceAtPosition(math.normalize(direction) * (explosionForce * falloff), closest, mode);
        }

        /// <summary>
        /// Applies buoyancy and drag for one physics step from a flat fluid surface with Jolt's Body::ApplyBuoyancyImpulse,
        /// using the world gravity and <c>Time.fixedDeltaTime</c>. Call it every physics step while the body is in the
        /// fluid, for example from FixedUpdate or <see cref="PhysicsWorld.OnPrePhysicsTick"/>.
        /// </summary>
        /// <param name="surfacePosition">A point on the fluid surface in world space.</param>
        /// <param name="surfaceNormal">Normal of the fluid surface, pointing up out of the fluid.</param>
        /// <param name="buoyancy">Fluid density relative to the body's density. 1 floats neutrally and above 1 floats up.</param>
        /// <param name="linearDrag">Linear drag coefficient, around 0.5.</param>
        /// <param name="angularDrag">Angular drag coefficient, around 0.01.</param>
        /// <param name="fluidVelocity">Velocity of the fluid in world space, such as a current.</param>
        /// <returns>True when the body is at least partly submerged and an impulse was applied.</returns>
        public bool ApplyBuoyancyImpulse(Vector3 surfacePosition, Vector3 surfaceNormal, float buoyancy, float linearDrag, float angularDrag, Vector3 fluidVelocity = default)
            => ApplyBuoyancyImpulse(surfacePosition, surfaceNormal, buoyancy, linearDrag, angularDrag, fluidVelocity,
                                    Jolt.IsInitialized ? (Vector3)Jolt.PhysicsSystem.Gravity : UnityEngine.Physics.gravity, Time.fixedDeltaTime);

        /// <inheritdoc cref="ApplyBuoyancyImpulse(Vector3, Vector3, float, float, float, Vector3)"/>
        /// <param name="gravity">Gravity acting on the body in world space.</param>
        /// <param name="deltaTime">Length in seconds of the step the impulse is for.</param>
        public bool ApplyBuoyancyImpulse(Vector3 surfacePosition, Vector3 surfaceNormal, float buoyancy, float linearDrag, float angularDrag, Vector3 fluidVelocity,
                                         Vector3 gravity, float deltaTime)
        {
            if (!CanReceiveForces)
                return false;

            return BI.ApplyBuoyancyImpulse(BodyID, ToRVec3(surfacePosition), math.normalizesafe((float3)surfaceNormal, new float3(0f, 1f, 0f)),
                                           buoyancy, linearDrag, angularDrag, fluidVelocity, gravity, deltaTime);
        }

        /// <summary>
        /// Moves the body to <paramref name="position"/>, like <c>Rigidbody.MovePosition</c>. A kinematic body travels
        /// there during the next physics step and pushes dynamic bodies on the way. A dynamic body is moved there and
        /// interpolation stays smooth. A static body is teleported.
        /// </summary>
        public void MovePosition(Vector3 position) => MovePosition((float3)position);

        /// <inheritdoc cref="MovePosition(Vector3)"/>
        public void MovePosition(in float3 position)
        {
            if (!IsValid)
            {
                transform.position = position;
                return;
            }

            switch (motionType)
            {
                case MotionType.Kinematic when IsInWorld && Jolt.PhysicsWorld.IsSyncedBody(BodyID):
                    Jolt.PhysicsWorld.SetKinematicTargetPosition(BodyID, ToRVec3(position));
                    break;
                case MotionType.Dynamic:
                    BI.SetPosition(BodyID, ToRVec3(position), Activation.Activate);
                    break;
                default:
                    this.position = position;
                    break;
            }
        }

        /// <summary>Rotates the body to <paramref name="rotation"/>, like <c>Rigidbody.MoveRotation</c>. Works like <see cref="MovePosition(Vector3)"/>.</summary>
        public void MoveRotation(Quaternion rotation) => MoveRotation((quaternion)rotation);

        /// <inheritdoc cref="MoveRotation(Quaternion)"/>
        public void MoveRotation(in quaternion rotation)
        {
            if (!IsValid)
            {
                transform.rotation = rotation;
                return;
            }

            switch (motionType)
            {
                case MotionType.Kinematic when IsInWorld && Jolt.PhysicsWorld.IsSyncedBody(BodyID):
                    Jolt.PhysicsWorld.SetKinematicTargetRotation(BodyID, math.normalize(rotation));
                    break;
                case MotionType.Dynamic:
                    BI.SetRotation(BodyID, math.normalize(rotation), Activation.Activate);
                    break;
                default:
                    this.rotation = rotation;
                    break;
            }
        }

        /// <summary>
        /// Teleports the body to a pose without interpolating from the old pose. Velocities are kept. Static and
        /// Transform-following kinematic bodies also move their Transform at once.
        /// </summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            if (!IsValid)
            {
                transform.SetPositionAndRotation(position, rotation);
                return;
            }

            JoltRVec3 p = ToRVec3(position);
            quaternion r = math.normalize((quaternion)rotation);
            BI.SetPositionAndRotation(BodyID, p, r, motionType == MotionType.Static ? Activation.DontActivate : Activation.Activate);

            bool moveTransform = motionType == MotionType.Static || (motionType == MotionType.Kinematic && followTransform);
            if (moveTransform)
                transform.SetPositionAndRotation(position, r);

            Jolt.PhysicsWorld.NotifyTeleported(BodyID, p, r, moveTransform);
        }

        private bool CanReceiveForces => IsValid && motionType == MotionType.Dynamic;

        private void WithMotionProperties(Action<MotionProperties> apply)
        {
            if (!IsValid || motionType == MotionType.Static)
                return;

            using BodyLockWrite lockWrite = BodyLockWrite.Create(Jolt.PhysicsSystem.GetBodyLockInterface(), BodyID);
            if (!lockWrite.Succeeded())
                return;

            MotionProperties mp = lockWrite.GetBody().GetMotionProperties();
            if (mp != null && !mp.IsNull)
                apply(mp);
        }

        #endregion

        #region Unity Lifecycle

#if UNITY_EDITOR
        /// <summary>
        /// Editor only. Applies inspector edits made in play mode to the transform sync and scale watch. Overrides must
        /// call base.
        /// </summary>
        protected virtual void OnValidate()
        {
            ValidateObjectLayer();

            // Inspector edits in play mode for the settings the sync owns.
            if (Application.isPlaying && IsValid)
                RefreshTransformSync();

            if (Application.isPlaying)
                UpdateScaleWatch();
        }
#endif

        protected override void OnEnable()
        {
            base.OnEnable();

            // Children may have changed while the body was disabled.
            QueueShapeRebuild();
            UpdateScaleWatch();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            UnwatchScale();
        }

        protected override void OnDestroy()
        {
            PendingShapeRebuild.Remove(this);
            UnwatchScale();
            base.OnDestroy();
            ReleaseClaim();
        }

        private void OnTransformChildrenChanged()
        {
            QueueShapeRebuild();
        }

        protected override void OnBeforeAddToWorld()
        {
            // Pick up Transform moves made while the body was out of the world.
            transform.GetPositionAndRotation(out Vector3 position, out Quaternion rot);
            BI.SetPositionAndRotation(BodyID, ToRVec3(position), rot, Activation.DontActivate);
        }

        #endregion

        #region Native Factory

        protected override BodyID CreateSettingsAndBody()
        {
            Shape shape = BuildBodyShape();

            transform.GetPositionAndRotation(out Vector3 startPosition, out Quaternion startRotation);

            BodyID id;
            using (BodyCreationSettings settings = BodyCreationSettings.Create(shape, ToRVec3(startPosition), startRotation, motionType, EffectiveObjectLayer))
            {
                ApplyCreationSettings(settings);

                // A Dynamic body must have a finite, positive mass. Degenerate geometry, most commonly a PlaneShape
                // that is static-only and reports zero mass, would hand Jolt an infinite inverse mass and trap on the
                // first integration step. Demote the body to Static instead of letting the native simulation crash.
                float resolvedMass = settings.HasMassProperties() ? settings.GetMassProperties().Mass : 0f;
                if (motionType == MotionType.Dynamic && !(float.IsFinite(resolvedMass) && resolvedMass > 0f))
                {
                    Debug.LogWarning(
                        $"[Jolt] RigidPhysicsBody '{name}' is set to Dynamic but its mass resolves to {resolvedMass}. " +
                        "A dynamic body needs a finite, positive mass — a PlaneShape is static-only, and the " +
                        "'Calculate Inertia' / 'Mass And Inertia Provided' modes require a positive Mass value. " +
                        "Falling back to Static so the simulation does not crash.", this);

                    motionType = MotionType.Static;
                    settings.MotionType = MotionType.Static;
                    settings.ObjectLayer = EffectiveObjectLayer;
                }

                _builtMass = resolvedMass;
                _builtCenterOfMass = (Vector3)shape.GetCenterOfMass();

                id = BI.CreateBody(settings);
            }

            DisposeIfTemporary(shape);

            if (id.Id == JoltBodyIDs.InvalidValue)
            {
                Debug.LogError($"[Jolt] RigidPhysicsBody '{name}' could not be created: the world is out of bodies (raise Max Bodies in the Jolt configuration).", this);
                return id;
            }

            // Shapes under this body that became static colliders before it existed now belong to it.
            PhysicsShape.RefreshCollidersUnder(this);
            return id;
        }

        private void ApplyCreationSettings(BodyCreationSettings settings)
        {
            PhysicsMaterialAsset surface = RootSurfaceMaterial;
            settings.AllowSleeping = allowSleeping;
            settings.Friction = surface ? surface.Friction : friction;
            settings.GravityFactor = gravityFactor;
            settings.LinearDamping = base.linearDamping;
            settings.MaxLinearVelocity = base.maxLinearVelocity;
            settings.ObjectLayer = EffectiveObjectLayer;
            settings.Restitution = surface ? surface.Bounciness : restitution;
            settings.UserData = userData;
            settings.AllowDynamicOrKinematic = allowDynamicOrKinematic;
            settings.AngularDamping = angularDampingFactor;
            settings.ApplyGyroscopicForce = applyGyroscopicForce;
            settings.CollideKinematicVsNonDynamic = collideKinematicVsNonDynamic;
            settings.EnhancedInternalEdgeRemoval = enhancedInternalEdgeRemoval;
            settings.IsSensor = isSensor;
            settings.MaxAngularVelocity = maxAngularSpeed;
            settings.MotionQuality = motionQuality;
            settings.MotionType = motionType;
            settings.NumPositionStepsOverride = numPositionStepsOverride;
            settings.NumVelocityStepsOverride = numVelocityStepsOverride;
            settings.UseManifoldReduction = useManifoldReduction;
            ApplyMassSettings(settings);
        }

        // The mass, inertia and DOF part of the settings, shared by creation and live changes.
        private void ApplyMassSettings(BodyCreationSettings settings)
        {
            settings.AllowedDOFs = allowedDoFs;
            settings.InertiaMultiplier = inertiaMultiplier;
            settings.OverrideMassProperties = overrideMassProperties;

            if (overrideMassProperties != OverrideMassProperties.CalculateMassAndInertia)
                settings.MassPropertiesOverride = BuildMassPropertiesOverride();
        }

        /// <summary>
        /// Builds the explicit <see cref="MassProperties"/> for the non-automatic override modes.
        /// <see cref="OverrideMassProperties.CalculateInertia"/> uses only the mass, and Jolt scales the inertia of
        /// the shape to it. <see cref="OverrideMassProperties.MassAndInertiaProvided"/> uses the mass and the
        /// explicit diagonal inertia tensor.
        /// </summary>
        private MassProperties BuildMassPropertiesOverride()
        {
            float4x4 inertia = float4x4.zero;
            if (overrideMassProperties == OverrideMassProperties.MassAndInertiaProvided)
            {
                inertia = new float4x4(
                    inertiaDiagonal.x, 0f,                0f,                0f,
                    0f,                inertiaDiagonal.y, 0f,                0f,
                    0f,                0f,                inertiaDiagonal.z, 0f,
                    0f,                0f,                0f,                1f);
            }

            return new MassProperties(explicitMass, inertia);
        }

        /// <summary>
        /// Applies shape, mass, inertia and allowed DOF changes to the live body without recreating it. The body
        /// leaves the broad phase, takes the new settings and is added back. Jolt's ApplyBodyCreationSettings keeps
        /// its pose and velocities.
        /// </summary>
        private void ApplyBodySettingsLive(bool rebuildShape)
        {
            if (!IsValid || !Jolt.IsInitialized)
                return;

            BodyID id = BodyID;
            BodyInterface bi = BI;
            Shape newShape = rebuildShape ? BuildBodyShape() : null;

            bool wasAdded = bi.IsAdded(id);
            bool wasActive = wasAdded && bi.IsActive(id);
            bool applied = false;
            Vector3 comDelta = Vector3.zero;

            if (wasAdded)
                bi.RemoveBody(id);

            try
            {
                using BodyLockWrite lockWrite = BodyLockWrite.Create(Jolt.PhysicsSystem.GetBodyLockInterface(), id);
                if (lockWrite.Succeeded())
                {
                    Body body = lockWrite.GetBody();
                    using BodyCreationSettings settings = body.GetBodyCreationSettings();

                    if (newShape != null)
                        settings.Shape = newShape;

                    ApplyMassSettings(settings);

                    float resolvedMass = settings.HasMassProperties() ? settings.GetMassProperties().Mass : 0f;
                    if (motionType == MotionType.Dynamic && !(float.IsFinite(resolvedMass) && resolvedMass > 0f))
                    {
                        Debug.LogWarning($"[Jolt] RigidPhysicsBody '{name}': the new shape or mass settings give a mass of {resolvedMass}, " +
                                         "which a dynamic body cannot have. The change was not applied.", this);
                    }
                    else
                    {
                        body.ApplyBodyCreationSettings(settings, Jolt.PhysicsSystem.GetBroadPhaseLayerInterface());
                        if (settings.HasMassProperties())
                            _builtMass = resolvedMass;

                        if (newShape != null)
                        {
                            Vector3 newCom = (Vector3)newShape.GetCenterOfMass();
                            comDelta = newCom - _builtCenterOfMass;
                            _builtCenterOfMass = newCom;
                        }

                        applied = true;
                    }
                }
            }
            finally
            {
                // Wake a non-static body after a change so it reacts to the new shape or mass, as Unity does.
                if (wasAdded)
                    bi.AddBody(id, wasActive || (applied && motionType != MotionType.Static) ? Activation.Activate : Activation.DontActivate);
            }

            if (applied && newShape != null)
            {
                // The root shape, and with it the surface material, may have changed.
                PhysicsMaterialAsset surface = RootSurfaceMaterial;
                bi.SetFriction(id, surface ? surface.Friction : friction);
                bi.SetRestitution(id, surface ? surface.Bounciness : restitution);
            }

            // Cached contacts hold the old mass, inertia and shape. Without this a resting body can stick for a step.
            if (applied && wasAdded)
                bi.InvalidateContactCache(id);

            // Constraints store their attachment points relative to the center of mass. Tell them it moved, or every
            // joint on this body would jump. Jolt's ConstraintVsCOMChangeTest does the same.
            if (applied && comDelta != Vector3.zero)
                NotifyConstraintsOfComChange(id, comDelta);

            if (newShape != null)
                DisposeIfTemporary(newShape);
        }

        /// <summary>
        /// Rebuilds the body's shape from its current shapes and child transforms, for example after moving a child
        /// collider from script. The body, its pose and its velocities are kept.
        /// </summary>
        public void RebuildShape() => ApplyBodySettingsLive(rebuildShape: true);

        private static void NotifyConstraintsOfComChange(BodyID id, float3 comDelta)
        {
            PhysicsSystem system = Jolt.PhysicsSystem;

            int count = (int)system.GetConstraintsCount();
            if (count == 0)
                return;

            Constraint[] constraints = new Constraint[count];
            system.GetConstraints(constraints);
            // Each constraint ignores the call when it does not use this body. The native parameter is the COM delta.
            foreach (Constraint constraint in constraints)
                constraint?.NotifyShapeChanged(id, comDelta);
        }

        #endregion

        #region Shape

        /// <summary>
        /// Collects the shapes a body on <paramref name="root"/> gathers when it has no assigned shape. These are the
        /// enabled shapes on the root and on active child GameObjects that are the outermost of their decorator stack
        /// and that no compound gathers. The search stops at children with their own body, character or ragdoll.
        /// </summary>
        public static void CollectBodyShapes(Transform root, List<PhysicsShape> results)
        {
            results.Clear();
            if (root)
                Visit(root, true, results);
        }

        private static void Visit(Transform t, bool isRoot, List<PhysicsShape> results)
        {
            if (!t.gameObject.activeInHierarchy)
                return;

            if (!isRoot && (t.TryGetComponent(out PhysicsBody _) || t.TryGetComponent(out PhysicsCharacterBase _)
                            || t.TryGetComponent(out PhysicsRagdoll _) || t.TryGetComponent(out PhysicsRagdollPart _)))
                return;

            using (ListPool<PhysicsShape>.Get(out List<PhysicsShape> shapes))
            {
                t.GetComponents(shapes);
                foreach (PhysicsShape shape in shapes)
                {
                    if (!shape.enabled || shape.IsConsumedByDecorator() || shape.FindGatheringCompound())
                        continue;

                    results.Add(shape);
                }
            }

            for (int i = 0; i < t.childCount; i++)
                Visit(t.GetChild(i), false, results);
        }

        /// <summary>
        /// Builds the native shape for the body from the assigned shape, the single gathered shape or an automatic
        /// static compound. The Transform scale and any center of mass override are applied.
        /// </summary>
        private Shape BuildBodyShape()
        {
            _bodyShapes.Clear();
            Shape shape;

            if (physicsShape)
            {
                _usesAssignedShape = true;
                ClaimShape(physicsShape);
                _bodyShapes.Add(physicsShape);

                Shape own = physicsShape.GetOrCreateShape()
                            ?? throw new InvalidOperationException($"PhysicsShape on '{physicsShape.name}' could not create its native shape (is Jolt initialized?).");

                shape = PhysicsShapeBuilder.ApplyScale(own, transform.lossyScale, physicsShape);
            }
            else
            {
                _usesAssignedShape = false;
                ReleaseClaim();
                CollectBodyShapes(transform, _bodyShapes);
                shape = BuildGatheredShape();
            }

            RecordBuiltScales();

            if (_centerOfMassOverride is Vector3 com)
            {
                float3 offset = (float3)com - shape.GetCenterOfMass();
                if (math.lengthsq(offset) > 1e-12f)
                {
                    Shape offsetShape = OffsetCenterOfMassShape.Create(shape, offset);
                    DisposeIfTemporary(shape);
                    shape = offsetShape;
                }
            }

            return shape;
        }

        private Shape BuildGatheredShape()
        {
            if (_bodyShapes.Count == 0)
            {
                if (!_warnedNoShape)
                {
                    _warnedNoShape = true;
                    Debug.LogWarning($"[Jolt] RigidPhysicsBody '{name}' has no enabled PhysicsShape on its GameObject or its children. " +
                                     "It uses an empty shape (1 kg, collides with nothing) until one is enabled.", this);
                }

                return EmptyShape.Create(float3.zero);
            }

            if (_bodyShapes.Count == 1 && _bodyShapes[0].gameObject == gameObject)
            {
                PhysicsShape only = _bodyShapes[0];
                return PhysicsShapeBuilder.ApplyScale(CreateOrThrow(only), transform.lossyScale, only);
            }

            // Placement relative to the body's frame, which in Jolt has a position and rotation but no scale.
            transform.GetPositionAndRotation(out Vector3 bodyPosition, out Quaternion bodyRotation);
            Matrix4x4 worldToBody = Matrix4x4.TRS(bodyPosition, bodyRotation, Vector3.one).inverse;

            List<PhysicsShapeBuilder.ShapePlacement> placements = new(_bodyShapes.Count);
            foreach (PhysicsShape child in _bodyShapes)
            {
                Shape native = CreateOrThrow(child);
                if (child.gameObject == gameObject)
                {
                    placements.Add(new PhysicsShapeBuilder.ShapePlacement(native, Vector3.zero, Quaternion.identity, transform.lossyScale, child));
                    continue;
                }

                Matrix4x4 relative = worldToBody * child.transform.localToWorldMatrix;
                PhysicsShapeBuilder.DecomposeTRS(relative, out Vector3 position, out Quaternion rot, out Vector3 scale);
                placements.Add(new PhysicsShapeBuilder.ShapePlacement(native, position, rot, scale, child));
            }

            if (placements.Count == 1)
            {
                PhysicsShapeBuilder.ShapePlacement p = placements[0];
                return PhysicsShapeBuilder.BakeTransform(p.Shape, p.Position, p.Rotation, p.Scale, p.Context);
            }

            return PhysicsShapeBuilder.CreateStaticCompound(placements, this)
                   ?? throw new InvalidOperationException($"RigidPhysicsBody '{name}': building the compound of its {placements.Count} shapes failed.");
        }

        private static Shape CreateOrThrow(PhysicsShape shape)
            => shape.GetOrCreateShape()
               ?? throw new InvalidOperationException($"PhysicsShape on '{shape.name}' could not create its native shape (is Jolt initialized?).");

        // Scaled, compound and offset wrappers built for the body are released once Jolt holds its own reference.
        // A component's own native shape belongs to the component.
        private void DisposeIfTemporary(Shape shape)
        {
            if (shape == null)
                return;

            foreach (PhysicsShape component in _bodyShapes)
            {
                if (component && component.HasShape && ReferenceEquals(component.GetOrCreateShape(), shape))
                    return;
            }

            if (PhysicsShape.FromShapeHandle(shape.Handle))
                return;

            shape.Dispose();
        }

        private void ClaimShape(PhysicsShape shape)
        {
            if (_claimedShape == shape)
                return;

            ReleaseClaim();
            _claimedShape = shape;
            shape.AddClaim(this);
        }

        private void ReleaseClaim()
        {
            if (_claimedShape)
                _claimedShape.RemoveClaim(this);

            _claimedShape = null;
        }

        /// <summary>Re-gathers this body's shapes at the next physics step and rebuilds its shape when they changed.</summary>
        internal void QueueShapeRebuild()
        {
            if (IsValid && !_usesAssignedShape && !physicsShape)
                PendingShapeRebuild.Add(this);
        }

        #region Scale Watch

        // The scale of the body's own Transform always counts, because the assigned shape and shapes on this GameObject
        // use it. Gathered shapes on children add their own Transform.
        private void RecordBuiltScales()
        {
            _scaleSources.Clear();
            _builtScales.Clear();
            _scaleSources.Add(transform);
            _builtScales.Add(transform.lossyScale);

            if (_usesAssignedShape)
                return;

            foreach (PhysicsShape shape in _bodyShapes)
            {
                if (!shape || shape.transform == transform || _scaleSources.Contains(shape.transform))
                    continue;

                _scaleSources.Add(shape.transform);
                _builtScales.Add(shape.transform.lossyScale);
            }
        }

        private bool ScaleChangedSinceBuild()
        {
            for (int i = 0; i < _scaleSources.Count; i++)
            {
                Transform source = _scaleSources[i];
                if (!source)
                    continue; // A destroyed child queues a regular rebuild through OnTransformChildrenChanged.

                Vector3 built = _builtScales[i];
                Vector3 now = source.lossyScale;
                float tolerance = 1e-5f * Mathf.Max(1f, Mathf.Max(Mathf.Abs(built.x), Mathf.Max(Mathf.Abs(built.y), Mathf.Abs(built.z))));

                if (Mathf.Abs(now.x - built.x) > tolerance || Mathf.Abs(now.y - built.y) > tolerance || Mathf.Abs(now.z - built.z) > tolerance)
                    return true;
            }
            return false;
        }

        private void UpdateScaleWatch()
        {
            if (rebuildOnScaleChange && isActiveAndEnabled)
            {
                if (_scaleWatchIndex >= 0)
                    return;

                _scaleWatchIndex = ScaleWatched.Count;
                ScaleWatched.Add(this);
            }
            else
            {
                UnwatchScale();
            }
        }

        private void UnwatchScale()
        {
            int index = _scaleWatchIndex;
            if (index < 0)
                return;

            int last = ScaleWatched.Count - 1;
            if (index <= last && ScaleWatched[index] == this)
            {
                RigidPhysicsBody moved = ScaleWatched[last];
                ScaleWatched[index] = moved;

                if (moved)
                    moved._scaleWatchIndex = index;

                ScaleWatched.RemoveAt(last);
            }

            _scaleWatchIndex = -1;
        }

        /// <summary>
        /// Rebuilds the shape of every watched body whose Transform scale changed since its shape was built.
        /// <para>The transform sync writes the pose of every moving body each step, which sets
        /// <c>Transform.hasChanged</c>, so that flag cannot tell a scale change apart, and clearing it would take it
        /// from user scripts. The check compares <c>lossyScale</c> instead, with one read per watched Transform per step.
        /// The rebuild keeps the body's pose and velocities and does not touch the Transform, so it does not interact
        /// with the transform sync or interpolation.</para>
        /// </summary>
        private static void RebuildScaledBodies()
        {
            for (int i = ScaleWatched.Count - 1; i >= 0; i--)
            {
                RigidPhysicsBody body = ScaleWatched[i];
                if (!body)
                {
                    // Destroyed without OnDestroy, which should not happen. Drop it.
                    int last = ScaleWatched.Count - 1;
                    ScaleWatched[i] = ScaleWatched[last];

                    if (ScaleWatched[i])
                        ScaleWatched[i]._scaleWatchIndex = i;

                    ScaleWatched.RemoveAt(last);
                    continue;
                }

                if (!body.IsInWorld || !body.ScaleChangedSinceBuild())
                    continue;

                BodyID id = body.BodyID;
                bool hadBounds = TryGetBounds(id, out MinMaxAABB before);
                body.ApplyBodySettingsLive(rebuildShape: true);
                PendingShapeRebuild.Remove(body);

                // Bodies resting on or against it must notice that it shrank or grew, even when it is a static floor.
                if (hadBounds)
                    WakeBodiesIn(before);

                if (TryGetBounds(id, out MinMaxAABB after))
                    WakeBodiesIn(after);
            }
        }

        #endregion

        /// <summary>Applies queued shape rebuilds. Called by <see cref="PhysicsWorld"/> before each step.</summary>
        internal static void FlushPendingShapeRebuilds()
        {
            RebuildScaledBodies();

            if (PendingShapeRebuild.Count == 0)
                return;

            using (ListPool<RigidPhysicsBody>.Get(out List<RigidPhysicsBody> pending))
            using (ListPool<PhysicsShape>.Get(out List<PhysicsShape> current))
            {
                pending.AddRange(PendingShapeRebuild);
                PendingShapeRebuild.Clear();

                foreach (RigidPhysicsBody body in pending)
                {
                    if (!body || !body.IsValid || !body.isActiveAndEnabled || body.physicsShape)
                        continue;

                    CollectBodyShapes(body.transform, current);
                    if (SameShapes(current, body._bodyShapes))
                        continue;

                    body.ApplyBodySettingsLive(rebuildShape: true);
                }
            }
        }

        private static bool SameShapes(List<PhysicsShape> a, List<PhysicsShape> b)
        {
            if (a.Count != b.Count)
                return false;

            for (int i = 0; i < a.Count; i++)
                if (a[i] != b[i])
                    return false;
            return true;
        }

        #endregion

        #region Conversions

        private static JoltRVec3 ToRVec3(Vector3 v) => new JoltRVec3(v.x, v.y, v.z, 0);

        private static JoltRVec3 ToRVec3(float3 v) => new JoltRVec3(v.x, v.y, v.z, 0);

        private static Vector3 ToVector3(in JoltRVec3 v) => new Vector3((float)v.x, (float)v.y, (float)v.z);

        private static float3 ToFloat3(in JoltRVec3 v) => new float3((float)v.x, (float)v.y, (float)v.z);

        #endregion
    }
}
