using System;
using System.Collections.Generic;
using Jolt.Physics.Configuration;
using Unity.Mathematics;
using Unity.Mathematics.Geometry;
using UnityEngine;
using Object = UnityEngine.Object;

#if JOLT_DOUBLE_PRECISION
using JoltRVec3 = Unity.Mathematics.double4;
using JoltRMat44 = Unity.Mathematics.double4x4;
#else
using JoltRVec3 = Unity.Mathematics.float4;
using JoltRMat44 = Unity.Mathematics.float4x4;
#endif

namespace Jolt.Physics
{
    /// <summary>
    /// A soft or rigid body that can be simulated using the physics system.
    /// <para>
    /// The body is identified by its <see cref="BodyID"/>, the durable handle that can be validated. The raw
    /// <see cref="Body"/> view is a stack-only ref struct that can only be obtained inside a body lock scope, so
    /// this MonoBehaviour does not store one. The convenience methods below go through
    /// <see cref="PhysicsSystem.BodyInterface"/>, which is keyed by BodyID and locks internally. Operations
    /// that are not on BodyInterface open a short-lived <see cref="BodyLockRead"/> or <see cref="BodyLockWrite"/>.
    /// </para>
    /// <para>
    /// Like a Rigidbody, the body is in the world only while the component is enabled and its GameObject is
    /// active. Disabling either removes it from the simulation and from queries, and enabling adds it back.
    /// </para>
    /// https://jrouwe.github.io/JoltPhysics/class_body.html
    /// </summary>
    public abstract class PhysicsBody : MonoBehaviour, IBodyTransformSync
    {
        #region Fields

        /// <summary>Whether the body starts awake when it is added to the world, or waits asleep until something touches it.</summary>
        [Header("Activation")]
        [SerializeField, Tooltip("Whether the body should be activated immediately after it is added to the world.")]
        protected Activation activationMode = Activation.Activate;

        /// <summary>
        /// True when <see cref="objectLayer"/> is used. When false the body takes the configuration's default layer for
        /// its motion type.
        /// </summary>
        [Header("General")]
        [SerializeField, Tooltip("Choose the object layer yourself. When off, the body uses the configuration's default layer for its motion type, which is Default Static Layer for static bodies and Default Moving Layer otherwise.")]
        protected bool overrideObjectLayer;

        /// <summary>
        /// The chosen object layer index, used for broad phase and collision filtering while
        /// <see cref="overrideObjectLayer"/> is on. Read <see cref="EffectiveObjectLayer"/> for the layer actually used.
        /// </summary>
        [SerializeField, ShowIf(nameof(overrideObjectLayer)), Tooltip("Object layer used for broad phase and collision filtering.")]
        [ObjectLayer]
        protected uint objectLayer;

        // False for data saved before overrideObjectLayer existed. A non-zero layer saved then was a choice.
        [SerializeField, HideInInspector]
        private bool objectLayerMigrated;

        /// <summary>Whether the body may go to sleep when it comes to rest. Defaults to true.</summary>
        [SerializeField, Tooltip("If this body can go to sleep or not.")]
        protected bool allowSleeping = true;

        /// <summary>A 64-bit value of your own that Jolt stores on the body and never reads.</summary>
        [SerializeField, Tooltip("User-defined 64-bit value carried by the body for game-side bookkeeping.")]
        protected ulong userData;

        /// <summary>How quickly linear velocity decays each step. Defaults to 0.05.</summary>
        [Header("Motion")]
        [SerializeField, Tooltip("Linear damping factor applied every simulation step.")]
        protected float linearDamping = 0.05f;

        /// <summary>Multiplier on world gravity for this body. 0 turns gravity off and 1, the default, is normal gravity.</summary>
        [SerializeField, Tooltip("Scales how strongly gravity affects this body.")]
        protected float gravityFactor = 1.0f;

        /// <summary>The highest speed the body can reach, in metres per second. Defaults to 500.</summary>
        [SerializeField, Tooltip("Maximum allowed linear velocity magnitude.")]
        protected float maxLinearVelocity = 500.0f;

        /// <summary>The friction coefficient used when the body touches others. Defaults to 0.2.</summary>
        [Header("Material / Contacts")]
        [SerializeField, Tooltip("Coefficient of friction used in contact resolution.")]
        protected float friction = 0.2f;

        /// <summary>The bounciness used when the body touches others. 0, the default, does not bounce and 1 bounces back fully.</summary>
        [SerializeField, Tooltip("Coefficient of restitution, or bounciness, used in contact resolution.")]
        protected float restitution;

        #endregion

        #region Private Fields

        // Starts as the invalid id so IsValid returns false until CreateSettingsAndBody assigns a real id in Awake.
        private BodyID _bodyID = JoltBodyIDs.Invalid;

        // PhysicsWorld.Generation of the world the body was created in.
        private int _worldGeneration;

        private bool _inWorld;

        // Every live PhysicsBody keyed by raw BodyID, so raycasts and other queries that receive a BodyID can hand
        // back the Unity component. Cleared on Jolt shutdown so a new session does not see stale entries.
        private static readonly Dictionary<uint, PhysicsBody> ById = new();

        // Objects already warned about a layer that collides with nothing.
        private static readonly HashSet<int> LayerWarned = new();

        static PhysicsBody()
        {
            Jolt.OnShutdown += () =>
            {
                ById.Clear();
                LayerWarned.Clear();
            };
        }

        #endregion

        #region Events

        /// <summary>Raised after the body was added to the world, when the component is enabled or the GameObject activated.</summary>
        public event Action<PhysicsBody> AddedToWorld;

        /// <summary>
        /// Raised after the body was removed from the world, when the component is disabled, the GameObject
        /// deactivated or the body destroyed.
        /// </summary>
        public event Action<PhysicsBody> RemovedFromWorld;

        #endregion

        #region Lookup

        /// <summary>
        /// Resolves a <see cref="BodyID"/> returned by raycasts, contact callbacks and similar back to the Unity
        /// <see cref="PhysicsBody"/> component that owns it. Returns null when the id is invalid, the body was
        /// destroyed, or the body was created outside this registry, such as a raw native body added by gameplay
        /// code that bypasses the components. Shapes without a body have implicit static bodies, which resolve
        /// through <see cref="PhysicsShape.FromStaticBodyID"/> instead.
        /// </summary>
        public static PhysicsBody FromBodyID(BodyID id)
        {
            if (id.Id == JoltBodyIDs.InvalidValue) return null;

            return ById.TryGetValue(id.Id, out PhysicsBody body) && body ? body : null;
        }

        #endregion

        #region Properties

        /// <summary>The body's id, or an invalid id when it has no body in the running world.</summary>
        public BodyID BodyID => IsValid ? _bodyID : JoltBodyIDs.Invalid;

        /// <summary>True when this component currently owns a live native body in the running world.</summary>
        public bool IsValid => _bodyID.Id != JoltBodyIDs.InvalidValue && PhysicsWorld.IsCurrentGeneration(_worldGeneration);

        /// <summary>True while the body is in the world, which means it is created, the component is enabled and the GameObject is active.</summary>
        public bool IsInWorld => _inWorld && IsValid;

        /// <summary>Whether the body starts awake when it is added to the world.</summary>
        protected Activation ActivationMode => activationMode;

        /// <summary>
        /// True when the simulation should write the body's pose back to its Transform. False on the base class.
        /// Subclasses that move with the simulation override it.
        /// </summary>
        public virtual bool ShouldSyncTransform => false;

        /// <summary>How <see cref="PhysicsTransformSync"/> treats this body while <see cref="ShouldSyncTransform"/> is true.</summary>
        protected virtual BodySyncMode SyncMode => BodySyncMode.WriteOnly;

        /// <summary>True to write this body's Transform with interpolation.</summary>
        protected virtual bool InterpolatesTransform => false;

        /// <summary>The motion type the default object layer is picked for.</summary>
        protected virtual MotionType LayerMotionType => MotionType.Dynamic;

        /// <summary>True when the object layer was chosen on the body instead of being picked from the motion type.</summary>
        public bool UsesExplicitObjectLayer => overrideObjectLayer || (!objectLayerMigrated && objectLayer != 0);

        /// <summary>
        /// The object layer the body is created with. This is the chosen layer, or else the configuration's default for
        /// its motion type, <see cref="JoltConfiguration.DefaultStaticLayer"/> or <see cref="JoltConfiguration.DefaultMovingLayer"/>.
        /// A layer that does not exist in the configuration falls back to the default.
        /// </summary>
        public uint EffectiveObjectLayer
        {
            get
            {
                JoltConfiguration config = Jolt.Configuration;
                MotionType motion = LayerMotionType;
                uint fallback = config ? config.GetDefaultObjectLayer(motion) : (motion == MotionType.Static ? 0u : 1u);

                if (!UsesExplicitObjectLayer)
                    return fallback;

                if (config && config.PhysicsLayers != null && !config.PhysicsLayers.IsValidLayer(objectLayer))
                    return fallback;

                return objectLayer;
            }
        }

        /// <summary>
        /// The object layer index. Setting it chooses the layer explicitly, which turns on "Override Object Layer",
        /// and moves a live body to it.
        /// </summary>
        public uint ObjectLayerIndex
        {
            get => EffectiveObjectLayer;
            set
            {
                objectLayer = value;
                overrideObjectLayer = true;
                objectLayerMigrated = true;

                if (IsValid)
                {
                    uint layer = EffectiveObjectLayer;
                    WarnIfLayerCollidesWithNothing(layer, this);
                    BI.SetObjectLayer(_bodyID, layer);

                    // Like Unity, wake the body so it re-evaluates contacts against the new layer.
                    if (BI.IsAdded(_bodyID))
                        BI.ActivateBody(_bodyID);
                }
            }
        }

        /// <summary>Goes back to the default object layer for the motion type.</summary>
        public void UseDefaultObjectLayer()
        {
            overrideObjectLayer = false;
            objectLayerMigrated = true;

            if (IsValid)
                BI.SetObjectLayer(_bodyID, EffectiveObjectLayer);
        }

        #endregion

        #region Unity Lifecycle

        private void Reset()
        {
            objectLayerMigrated = true;
        }

        /// <summary>
        /// Creates the native body when Jolt is running. A disabled component gets its body here too, but it stays out
        /// of the world until <see cref="OnEnable"/>. Overrides must call base.
        /// </summary>
        protected virtual void Awake()
        {
            MigrateObjectLayer();

            if (!Jolt.IsInitialized)
                return;

            CreateBody();

            // Awake runs for a disabled component too. It only joins the world in OnEnable.
            if (IsValid && !enabled && BI.IsAdded(_bodyID))
                BI.RemoveBody(_bodyID);
        }

        /// <summary>
        /// Adds the body to the world. It creates the body first when Jolt was not running at Awake or the body
        /// belonged to a world that has since shut down. Overrides must call base.
        /// </summary>
        protected virtual void OnEnable()
        {
            if (!Jolt.IsInitialized)
                return;

            // Created lazily when Jolt was not running at Awake, or when the body belonged to a world that is gone.
            if (!IsValid)
            {
                ForgetStaleBody();
                CreateBody();
            }

            if (IsValid)
                AddToWorld();
        }

        /// <summary>
        /// Removes the body from the world and wakes the bodies around it. The native body is kept so enabling the
        /// component again is cheap. Overrides must call base.
        /// </summary>
        protected virtual void OnDisable()
        {
            if (!IsValid || !Jolt.IsInitialized)
                return;

            RemoveFromWorld();
        }

        /// <summary>
        /// Removes and destroys the native body, then lets the shapes under this GameObject become static colliders
        /// of their own. Overrides must call base.
        /// </summary>
        protected virtual void OnDestroy()
        {
            if (_bodyID.Id == JoltBodyIDs.InvalidValue)
                return;

            if (!IsValid || !Jolt.IsInitialized)
            {
                // Its world is gone, so there is nothing to release natively.
                ForgetStaleBody();
                return;
            }

            if (_inWorld)
                RemoveFromWorld();

            DestroyNativeBody();
            OnNativeBodyDestroyed();

            // The shapes under this body may now be free-standing static colliders.
            PhysicsShape.QueueCollidersUnder(this);
        }

        #endregion

        #region Native Factory

        /// <summary>
        /// Builds the body creation settings from this component and creates the native body without adding it to the
        /// world. Return the new id, or an invalid id when the body cannot be built yet.
        /// </summary>
        protected abstract BodyID CreateSettingsAndBody();

        private void CreateBody()
        {
            if (IsValid)
                return;

            int generation = PhysicsWorld.CurrentGeneration;

            BodyID id = CreateSettingsAndBody();
            if (id.Id == JoltBodyIDs.InvalidValue)
                return;

            _bodyID = id;
            _worldGeneration = generation;
            ById[id.Id] = this;

            WarnIfLayerCollidesWithNothing(EffectiveObjectLayer, this);
            OnNativeBodyCreated();
        }

        private void DestroyNativeBody()
        {
            BodyID id = _bodyID;
            Jolt.PhysicsWorld.UnregisterBody(this);

            if (ById.TryGetValue(id.Id, out PhysicsBody owner) && owner == this)
                ById.Remove(id.Id);

            BodyInterface bi = BI;
            if (bi.IsAdded(id))
                bi.RemoveBody(id);

            bi.DestroyBody(id);

            _bodyID = JoltBodyIDs.Invalid;
            _worldGeneration = 0;
            _inWorld = false;
        }

        // Drops a body id from a world that is gone, without touching the running world.
        private void ForgetStaleBody()
        {
            if (_bodyID.Id == JoltBodyIDs.InvalidValue)
                return;

            if (ById.TryGetValue(_bodyID.Id, out PhysicsBody owner) && owner == this)
                ById.Remove(_bodyID.Id);

            _bodyID = JoltBodyIDs.Invalid;
            _worldGeneration = 0;
            _inWorld = false;
            OnNativeBodyDestroyed();
        }

        private void AddToWorld()
        {
            BodyInterface bi = BI;
            if (!bi.IsAdded(_bodyID))
            {
                OnBeforeAddToWorld();
                bi.AddBody(_bodyID, activationMode);
            }

            _inWorld = true;
            RefreshTransformSync();
            AddedToWorld?.Invoke(this);
        }

        private void RemoveFromWorld()
        {
            _inWorld = false;
            Jolt.PhysicsWorld.UnregisterBody(this);

            BodyInterface bi = BI;
            if (bi.IsAdded(_bodyID))
                RemoveAndWakeNeighbours(_bodyID);

            RemovedFromWorld?.Invoke(this);
        }

        /// <summary>
        /// Removes a body from the broad phase and wakes the bodies around it, so a stack resting on it falls
        /// instead of sleeping in mid-air.
        /// </summary>
        internal static void RemoveAndWakeNeighbours(BodyID id)
        {
            bool hasBounds = TryGetBounds(id, out MinMaxAABB bounds);
            BI.RemoveBody(id);

            // Its contacts end now, and begin again with Enter if it comes back.
            Jolt.PhysicsSystem.ContactDispatcher?.OnBodyRemoved(id);

            if (hasBounds)
                WakeBodiesIn(bounds);
        }

        internal static bool TryGetBounds(BodyID id, out MinMaxAABB bounds)
        {
            using BodyLockRead lockRead = LockRead(id);
            bounds = lockRead.Succeeded() ? lockRead.GetBody().GetWorldSpaceBounds() : default;
            return lockRead.Succeeded();
        }

        internal static void WakeBodiesIn(MinMaxAABB bounds)
        {
            const float margin = 0.05f;
            bounds.Min -= margin;
            bounds.Max += margin;
            BI.ActivateBodiesInAABox(bounds, null, null);
        }

        /// <summary>
        /// Registers or unregisters this body with the transform sync from <see cref="ShouldSyncTransform"/>,
        /// <see cref="SyncMode"/> and <see cref="InterpolatesTransform"/>. Call after any of them changes.
        /// </summary>
        protected void RefreshTransformSync()
        {
            if (!IsValid)
                return;

            if (_inWorld && ShouldSyncTransform)
                Jolt.PhysicsWorld.RegisterBody(this, SyncMode, InterpolatesTransform);
            else
                Jolt.PhysicsWorld.UnregisterBody(this);
        }

        /// <summary>
        /// Tears down any existing native body and creates it again through <see cref="CreateSettingsAndBody"/>.
        /// Use it when the body's authored configuration changes in a way that cannot be applied to a live body, such
        /// as a new source mesh for a soft body or a new shape layout for a rigid body. Registration with
        /// <see cref="PhysicsTransformSync"/> and the in-world state are kept across the rebuild.
        /// </summary>
        protected void RebuildNativeBody()
        {
            if (!Jolt.IsInitialized)
                return;

            bool wasInWorld = isActiveAndEnabled;

            if (IsValid)
            {
                if (_inWorld)
                    RemoveFromWorld();

                DestroyNativeBody();
                OnNativeBodyDestroyed();
            }
            else
            {
                ForgetStaleBody();
            }

            CreateBody();

            if (!IsValid)
                return;

            if (wasInWorld)
                AddToWorld();
            else if (BI.IsAdded(_bodyID))
                BI.RemoveBody(_bodyID);
        }

        /// <summary>Subclass hook called after a new native body was created. The body is not necessarily in the world yet.</summary>
        protected virtual void OnNativeBodyCreated() { }

        /// <summary>Subclass hook called right before the body is added to the broad phase.</summary>
        protected virtual void OnBeforeAddToWorld() { }

        /// <summary>
        /// Subclass hook called after the native body has been destroyed but before a new one is created. Override it
        /// to clear cached sub-object wrappers such as <see cref="MotionProperties"/> so they refresh against the new body.
        /// </summary>
        protected virtual void OnNativeBodyDestroyed() { }

        #endregion

        #region Layers

        private void MigrateObjectLayer()
        {
            if (objectLayerMigrated)
                return;

            if (objectLayer != 0)
                overrideObjectLayer = true;

            objectLayerMigrated = true;
        }

        /// <summary>Editor hook that migrates data saved before <c>overrideObjectLayer</c> existed. Call it from OnValidate.</summary>
        protected void ValidateObjectLayer() => MigrateObjectLayer();

        /// <summary>Logs one warning per <paramref name="context"/> when <paramref name="layer"/> collides with no layer at all.</summary>
        internal static void WarnIfLayerCollidesWithNothing(uint layer, Object context)
        {
            JoltConfiguration config = Jolt.Configuration;

            PhysicsLayerMatrix matrix = config ? config.PhysicsLayers : null;
            if (matrix == null || matrix.CollidesWithAnything(layer))
                return;

            if (!LayerWarned.Add(context ? context.GetInstanceID() : 0))
                return;

            string layerName = matrix.IsValidLayer(layer) ? $"{layer} '{matrix.objectLayers[layer].Name}'" : $"{layer} (not defined)";
            Debug.LogWarning($"[Jolt] '{(context ? context.name : "?")}' uses object layer {layerName}, which collides with no layer in " +
                             $"the collision matrix of '{config.name}'. It will pass through everything.", context);
        }

        #endregion

        #region Lock-Scope Helpers

        // Operations that are not on BodyInterface open a short-lived lock scope. If the body was removed or
        // destroyed, lock.Succeeded() returns false and the call does nothing or returns a default, the same as
        // BodyInterface does.

        private static BodyLockRead LockRead(BodyID id)
            => BodyLockRead.Create(Jolt.PhysicsSystem.GetBodyLockInterface(), id);

        private static BodyLockWrite LockWrite(BodyID id)
            => BodyLockWrite.Create(Jolt.PhysicsSystem.GetBodyLockInterface(), id);

        #endregion

        #region Shared Body API

        /// <summary>
        /// The running physics system's body interface. It is keyed by BodyID and locks internally, so routine body
        /// operations go through it.
        /// </summary>
        protected static BodyInterface BI => Jolt.PhysicsSystem.BodyInterface;

        // The id to pass to Jolt. It is invalid, so every call does nothing, when the body belongs to a world that is gone.
        private BodyID LiveID => IsValid ? _bodyID : JoltBodyIDs.Invalid;

        /// <summary>Applies an instantaneous angular impulse at the center of mass.</summary>
        public void AddAngularImpulse(in float3 angularImpulse) => BI.AddAngularImpulse(LiveID, angularImpulse);

        /// <summary>Applies a force at the center of mass for the current simulation step.</summary>
        public void AddForce(in float3 force) => BI.AddForce(LiveID, ToNativeForce(force));

        /// <summary>Applies a force at a world-space position, producing both force and torque.</summary>
        public void AddForce(in float3 force, in JoltRVec3 position) => BI.AddForceAtPoint(LiveID, ToNativeForce(force), position);

        /// <summary>Converts a world-space force to the frame Jolt expects for this body type. The default is world space.</summary>
        protected virtual float3 ToNativeForce(in float3 force) => force;

        /// <summary>Applies an instantaneous linear impulse at the center of mass.</summary>
        public void AddImpulse(in float3 impulse) => BI.AddImpulse(LiveID, impulse);

        /// <summary>Applies an instantaneous impulse at a world-space position.</summary>
        public void AddImpulse(in float3 impulse, in JoltRVec3 position) => BI.AddImpulseAtPoint(LiveID, impulse, position);

        /// <summary>Applies a torque for the current simulation step.</summary>
        public void AddTorque(in float3 torque) => BI.AddTorque(LiveID, torque);

        /// <summary>Applies buoyancy, drag, and fluid velocity effects and returns true when a buoyancy impulse was applied.</summary>
        public bool ApplyBuoyancyImpulse(in JoltRVec3 surfacePosition, in float3 surfaceNormal, float buoyancy, float linearDrag, float angularDrag, in float3 fluidVelocity, in float3 gravity, float deltaTime)
            => BI.ApplyBuoyancyImpulse(LiveID, surfacePosition, surfaceNormal, buoyancy, linearDrag, angularDrag, fluidVelocity, gravity, deltaTime);

        /// <summary>Returns true when this body has motion properties that allow switching between kinematic and dynamic.</summary>
        public bool CanBeKinematicOrDynamic()
        {
            using BodyLockRead lockRead = LockRead(LiveID);
            return lockRead.Succeeded() && lockRead.GetBody().CanBeKinematicOrDynamic();
        }

        /// <summary>Gets the total accumulated force currently stored on the body.</summary>
        public float3 GetAccumulatedForce()
        {
            using BodyLockRead lockRead = LockRead(LiveID);
            return lockRead.Succeeded() ? lockRead.GetBody().GetAccumulatedForce() : float3.zero;
        }

        /// <summary>Gets the total accumulated torque currently stored on the body.</summary>
        public float3 GetAccumulatedTorque()
        {
            using BodyLockRead lockRead = LockRead(LiveID);
            return lockRead.Succeeded() ? lockRead.GetBody().GetAccumulatedTorque() : float3.zero;
        }

        /// <summary>Gets the current angular velocity in world space.</summary>
        public float3 GetAngularVelocity() => BI.GetAngularVelocity(LiveID);

        /// <summary>Gets the body type reported by Jolt, rigid or soft.</summary>
        public BodyType GetBodyType() => BI.GetBodyType(LiveID);

        /// <summary>Gets the broad phase layer used by this body.</summary>
        public BroadPhaseLayer GetBroadPhaseLayer()
        {
            using BodyLockRead lockRead = LockRead(LiveID);
            return lockRead.Succeeded() ? lockRead.GetBody().GetBroadPhaseLayer() : default;
        }

        /// <summary>Gets the world-space center of mass position.</summary>
        public JoltRVec3 GetCenterOfMassPosition() => BI.GetCenterOfMassPosition(LiveID);

        /// <summary>Gets the world transform of the center of mass.</summary>
        public JoltRMat44 GetCenterOfMassTransform() => BI.GetCenterOfMassTransform(LiveID);

        /// <summary>Gets the current collision group data for this body.</summary>
        public CollisionGroup GetCollisionGroup() => BI.GetCollisionGroup(LiveID);

        /// <summary>Gets this body's unique ID inside the physics system.</summary>
        public BodyID GetID() => BodyID;

        /// <summary>Gets the inverse center of mass transform.</summary>
        public JoltRMat44 GetInverseCenterOfMassTransform()
        {
            using BodyLockRead lockRead = LockRead(LiveID);
            return lockRead.Succeeded() ? lockRead.GetBody().GetInverseCenterOfMassTransform() : default;
        }

        /// <summary>Gets the inverse inertia tensor in world space.</summary>
        public float4x4 GetInverseInertia() => BI.GetInverseInertia(LiveID);

        /// <summary>Gets the current linear velocity in world space.</summary>
        public float3 GetLinearVelocity() => BI.GetLinearVelocity(LiveID);

        /// <summary>Gets the motion properties wrapper. The underlying object belongs to the body, so do not keep it.</summary>
        public MotionProperties GetMotionProperties()
        {
            using BodyLockRead lockRead = LockRead(LiveID);
            return lockRead.Succeeded() ? lockRead.GetBody().GetMotionProperties() : null;
        }

        /// <summary>Gets motion properties without validation checks.</summary>
        public MotionProperties GetMotionPropertiesUnchecked()
        {
            using BodyLockRead lockRead = LockRead(LiveID);
            return lockRead.Succeeded() ? lockRead.GetBody().GetMotionPropertiesUnchecked() : null;
        }

        /// <summary>Gets the object layer used for collision filtering.</summary>
        public ObjectLayer GetObjectLayer() => BI.GetObjectLayer(LiveID);

        /// <summary>Computes linear velocity at an arbitrary world-space point on the body.</summary>
        public float3 GetPointVelocity(in JoltRVec3 point) => BI.GetPointVelocity(LiveID, point);

        /// <summary>Computes linear velocity at a point defined relative to the center of mass.</summary>
        public float3 GetPointVelocityCOM(in float3 pointRelativeToCOM)
        {
            using BodyLockRead lockRead = LockRead(LiveID);
            return lockRead.Succeeded() ? lockRead.GetBody().GetPointVelocityCOM(pointRelativeToCOM) : float3.zero;
        }

        /// <summary>Gets the world-space position of the body.</summary>
        public JoltRVec3 GetPosition() => BI.GetPosition(LiveID);

        /// <summary>Gets the current body orientation.</summary>
        public quaternion GetRotation() => BI.GetRotation(LiveID);

        /// <summary>Gets the collision shape assigned to this body.</summary>
        public Shape GetShape() => BI.GetShape(LiveID);

        /// <summary>Gets the world-space axis-aligned bounding box for this body.</summary>
        public MinMaxAABB GetWorldSpaceBounds()
        {
            using BodyLockRead lockRead = LockRead(LiveID);
            return lockRead.Succeeded() ? lockRead.GetBody().GetWorldSpaceBounds() : default;
        }

        /// <summary>Computes the world-space surface normal at the given sub-shape and position.</summary>
        public float3 GetWorldSpaceSurfaceNormal(SubShapeID subShapeID, in JoltRVec3 position)
        {
            using BodyLockRead lockRead = LockRead(LiveID);
            return lockRead.Succeeded() ? lockRead.GetBody().GetWorldSpaceSurfaceNormal(subShapeID, position) : float3.zero;
        }

        /// <summary>Gets the complete world transform of the body.</summary>
        public JoltRMat44 GetWorldTransform() => BI.GetWorldTransform(LiveID);

        /// <summary>Returns true if this body is currently active in the simulation.</summary>
        public bool IsActive() => BI.IsActive(LiveID);

        /// <summary>Returns true if this body's collision cache is marked invalid.</summary>
        public bool IsCollisionCacheInvalid()
        {
            using BodyLockRead lockRead = LockRead(LiveID);
            return lockRead.Succeeded() && lockRead.GetBody().IsCollisionCacheInvalid();
        }

        /// <summary>Returns true when this body is dynamic.</summary>
        public bool IsDynamic() => IsValid && BI.GetMotionType(_bodyID) == MotionType.Dynamic;

        /// <summary>Returns true when this body is currently inserted in the broad phase.</summary>
        public bool IsInBroadPhase() => IsValid && BI.IsAdded(_bodyID);

        /// <summary>Returns true when this body is kinematic.</summary>
        public bool IsKinematic() => IsValid && BI.GetMotionType(_bodyID) == MotionType.Kinematic;

        /// <summary>Returns true when this object is a rigid body.</summary>
        public bool IsRigidBody() => IsValid && BI.GetBodyType(_bodyID) == BodyType.RigidBody;

        /// <summary>Returns true when this body is configured as a sensor.</summary>
        public bool IsSensor()
        {
            using BodyLockRead lockRead = LockRead(LiveID);
            return lockRead.Succeeded() && lockRead.GetBody().IsSensor();
        }

        /// <summary>Returns true when this object is a soft body.</summary>
        public bool IsSoftBody() => IsValid && BI.GetBodyType(_bodyID) == BodyType.SoftBody;

        /// <summary>Returns true when this body is static.</summary>
        public bool IsStatic() => IsValid && BI.GetMotionType(_bodyID) == MotionType.Static;

        /// <summary>Moves a kinematic body to the target position and rotation over deltaTime.</summary>
        public void MoveKinematic(in JoltRVec3 targetPosition, in quaternion targetRotation, float deltaTime)
            => BI.MoveKinematic(LiveID, targetPosition, targetRotation, deltaTime);

        /// <summary>Clears accumulated force on this body.</summary>
        public void ResetForce()
        {
            using BodyLockWrite lockWrite = LockWrite(LiveID);
            if (lockWrite.Succeeded()) lockWrite.GetBody().ResetForce();
        }

        /// <summary>Clears both linear and angular motion state as defined by Jolt.</summary>
        public void ResetMotion()
        {
            using BodyLockWrite lockWrite = LockWrite(LiveID);
            if (lockWrite.Succeeded()) lockWrite.GetBody().ResetMotion();
        }

        /// <summary>Resets the internal sleep timer so the body stays awake longer.</summary>
        public void ResetSleepTimer() => BI.ResetSleepTimer(LiveID);

        /// <summary>Clears accumulated torque on this body.</summary>
        public void ResetTorque()
        {
            using BodyLockWrite lockWrite = LockWrite(LiveID);
            if (lockWrite.Succeeded()) lockWrite.GetBody().ResetTorque();
        }

        /// <summary>Sets angular velocity in world space.</summary>
        public void SetAngularVelocity(in float3 velocity) => BI.SetAngularVelocity(LiveID, velocity);

        /// <summary>Sets angular velocity while respecting configured velocity limits.</summary>
        public void SetAngularVelocityClamped(in float3 velocity)
        {
            using BodyLockWrite lockWrite = LockWrite(LiveID);
            if (lockWrite.Succeeded()) lockWrite.GetBody().SetAngularVelocityClamped(velocity);
        }

        /// <summary>Sets the collision group using native collision group data.</summary>
        public void SetCollisionGroup(CollisionGroup value) => BI.SetCollisionGroup(LiveID, value);

        /// <summary>Enables or disables sensor behavior for this body.</summary>
        public void SetIsSensor(bool value) => BI.SetIsSensor(LiveID, value);

        /// <summary>Sets linear velocity in world space.</summary>
        public void SetLinearVelocity(in float3 velocity) => BI.SetLinearVelocity(LiveID, velocity);

        /// <summary>Sets linear velocity while respecting configured velocity limits.</summary>
        public void SetLinearVelocityClamped(in float3 velocity)
        {
            using BodyLockWrite lockWrite = LockWrite(LiveID);
            if (lockWrite.Succeeded()) lockWrite.GetBody().SetLinearVelocityClamped(velocity);
        }

        #endregion
    }
}
