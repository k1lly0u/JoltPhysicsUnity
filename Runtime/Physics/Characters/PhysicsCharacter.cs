using System;
using System.Collections.Generic;
using Jolt.Physics.Configuration;
using Unity.Mathematics;
using UnityEngine;

#if JOLT_DOUBLE_PRECISION
using JoltRVec3 = Unity.Mathematics.double4;
#else
using JoltRVec3 = Unity.Mathematics.float4;
#endif

namespace Jolt.Physics.Characters
{
    /// <summary>
    /// Rigid body character. It is a real dynamic Jolt body with ground detection, and its rotation is locked by
    /// default. Physics moves it, so it pushes and is pushed like any body. Drive it by velocity with
    /// <see cref="SimpleMove"/>, <see cref="velocity"/> and <see cref="Jump"/>. Use it for AI and NPCs. For a precise
    /// player controller with stair walking see <see cref="PhysicsCharacterVirtual"/>.
    ///
    /// <para>With <see cref="PhysicsCharacterBase.interpolation"/> on, which is the default, the Transform moves smoothly
    /// every frame and trails the body by up to one physics step. Like a Rigidbody, a Transform moved by script
    /// teleports the character at the next step.</para>
    ///
    /// <para>Its body has no PhysicsBody component. <see cref="PhysicsCharacterBase.TryGetFromBodyID"/> maps it back.</para>
    /// https://jrouwe.github.io/JoltPhysics/class_character.html
    /// </summary>
    [AddComponentMenu("Jolt/Characters/Character")]
    [JoltDocs("class_character.html")]
    [JoltSource("Physics/Character/Character.h")]
    [JoltWraps("Character", "CharacterSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "PhysicsCharacter.html")]
    public class PhysicsCharacter : PhysicsCharacterBase
    {
        #region Inspector Fields

        [SerializeField, Tooltip("Center of the built-in capsule relative to the Transform, in local space and metres, like CharacterController.center. Not used with a PhysicsShape.")]
        private Vector3 capsuleCenter;

        [Group("Movement")]
        [SerializeField, Tooltip("Ride moving platforms. SimpleMove adds the ground's horizontal velocity while on the ground.")]
        private bool inheritGroundVelocity = true;

        [Group("Collision")]
        [SerializeField, Tooltip("Choose the object layer yourself. When off, the character uses the configuration's Default Moving Layer.")]
        private bool overrideObjectLayer;

        [Group("Collision")]
        [SerializeField, ShowIf(nameof(overrideObjectLayer)), ObjectLayer, Tooltip("Object layer used for broad-phase and collision filtering.")]
        private uint objectLayer = 1;

        [Group("Collision")]
        [SerializeField, Min(0.001f), Tooltip("Total mass of the character in kilograms.")]
        private float mass = 80.0f;

        [Group("Collision")]
        [SerializeField, Min(0f), Tooltip("Friction coefficient applied to the character body.")]
        private float friction = 0.2f;

        [Group("Collision")]
        [SerializeField, Min(0f), Tooltip("Scales how strongly gravity affects this character.")]
        private float gravityFactor = 1.0f;

        [Group("Collision")]
        [SerializeField, Tooltip("Allowed degrees of freedom. Jolt's default allows translation only, which keeps the character upright.")]
        private AllowedDOFs allowedDoFs = AllowedDOFs.TranslationX | AllowedDOFs.TranslationY | AllowedDOFs.TranslationZ;

        [Group("Post Simulation")]
        [SerializeField, Tooltip("Run PostSimulation after every physics step to update the ground state.")]
        private bool autoPostSimulation = true;

        [Group("Post Simulation")]
        [SerializeField, Min(0f), Tooltip("Maximum separation in metres at which the ground still supports the character.")]
        private float postSimulationMaxSeparationDistance = 0.05f;

        [Group("Post Simulation")]
        [SerializeField, Tooltip("Use the locking body interface in PostSimulation. Turn off only if you already hold the body locks.")]
        private bool postSimulationLockBodies = true;

        #endregion

        /// <summary>Overlap in metres allowed by <see cref="IsShapeClear"/> and <see cref="CanResizeCapsule(float, float, Vector3)"/>.</summary>
        public const float DefaultMaxPenetration = 0.05f;

        private bool _inWorld;
        private float _appliedHeight, _appliedRadius;
        private Vector3 _appliedCenter;
        private Shape _testShape;
        private float _testHeight = -1f, _testRadius = -1f;
        private Vector3 _testCenter;
        private float _pendingJumpSpeed;

        private static readonly CharacterCollisionHit[] HitBuffer = new CharacterCollisionHit[64];

        #region Unity-style API

        /// <summary>Velocity of the character's body in m/s, like Rigidbody.velocity and CharacterController.velocity.</summary>
        // ReSharper disable once InconsistentNaming
        public Vector3 velocity
        {
            get => LinearVelocity;
            set => LinearVelocity = value;
        }

        /// <summary>Center of the built-in capsule in local space. Changing it rebuilds the shape right away.</summary>
        // ReSharper disable once InconsistentNaming
        public Vector3 center
        {
            get => capsuleCenter;
            set
            {
                capsuleCenter = value;
                if (IsValid && UsesBuiltInCapsule)
                    OnCapsuleChanged();
            }
        }

        /// <summary>
        /// Sets the horizontal velocity to <paramref name="speed"/> in m/s and keeps the vertical velocity, so gravity
        /// and jumps keep working, like CharacterController.SimpleMove. Movement into slopes steeper than the slope
        /// limit is removed. On a moving platform its velocity is added. Returns <see cref="PhysicsCharacterBase.isGrounded"/>.
        /// </summary>
        public bool SimpleMove(Vector3 speed)
        {
            if (!IsValid)
                return false;

            Vector3 upDir = Up;
            Vector3 horizontal = speed - Vector3.Dot(speed, upDir) * upDir;
            GroundState state = GroundState;

            // Cancel movement towards slopes the character cannot walk up, as Jolt's CharacterTest does.
            if (state == GroundState.OnSteepGround || state == GroundState.NotSupported)
            {
                Vector3 normal = GroundNormal;
                normal -= Vector3.Dot(normal, upDir) * upDir;
                float dot = Vector3.Dot(normal, horizontal);

                if (dot < 0f && normal.sqrMagnitude > 1.0e-6f)
                    horizontal -= dot * normal / normal.sqrMagnitude;
            }

            Vector3 current = LinearVelocity;
            Vector3 vertical = Vector3.Dot(current, upDir) * upDir;

            if (state == GroundState.OnGround)
            {
                if (inheritGroundVelocity)
                {
                    Vector3 ground = GroundVelocity;
                    horizontal += ground - Vector3.Dot(ground, upDir) * upDir;
                }

                if (_pendingJumpSpeed > 0f)
                    vertical = upDir * (_pendingJumpSpeed + Vector3.Dot(GroundVelocity, upDir));
            }

            _pendingJumpSpeed = 0f;

            LinearVelocity = horizontal + vertical;
            return state == GroundState.OnGround;
        }

        /// <summary>Jumps with <paramref name="speed"/> in m/s on the next <see cref="SimpleMove"/>, or right away when
        /// <paramref name="immediate"/> is true, if the character is on the ground.</summary>
        public void Jump(float speed, bool immediate = false)
        {
            if (!immediate)
            {
                _pendingJumpSpeed = Mathf.Max(0f, speed);
                return;
            }

            if (!isGrounded)
                return;

            Vector3 upDir = Up;
            Vector3 v = LinearVelocity;
            LinearVelocity = v - Vector3.Dot(v, upDir) * upDir + upDir * speed;
        }

        #endregion

        #region Properties

        /// <summary>The underlying Jolt rigid-body Character.</summary>
        public Character RigidCharacter => (Character)CharacterOrThrow;

        /// <summary>Linear velocity of the character's body in m/s. Reads 0 before the character exists, and setting it does nothing then.</summary>
        public Vector3 LinearVelocity
        {
            get
            {
                if (!IsValid)
                    return Vector3.zero;

                float3 v = default;
                RigidCharacter.GetLinearVelocity(ref v, true);
                return v;
            }
            set
            {
                if (IsValid)
                    RigidCharacter.SetLinearVelocity(value, true);
            }
        }

        /// <summary>Angular velocity of the underlying body in rad/s.</summary>
        public Vector3 AngularVelocity
        {
            get => IsValid ? (Vector3)Jolt.PhysicsSystem.BodyInterface.GetAngularVelocity(BodyID) : Vector3.zero;
            set
            {
                if (IsValid)
                    Jolt.PhysicsSystem.BodyInterface.SetAngularVelocity(BodyID, value);
            }
        }

        /// <summary>
        /// World-space position of the character's body after the last physics step. An interpolated Transform trails
        /// it by up to one step. Falls back to the Transform position before the character exists.
        /// </summary>
        public Vector3 Position
        {
            get
            {
                if (!IsValid)
                    return transform.position;

                JoltRVec3 p = default;
                RigidCharacter.GetPosition(ref p, true);
                return new Vector3((float)p.x, (float)p.y, (float)p.z);
            }
        }

        /// <summary>World-space rotation of the character's body. Falls back to the Transform rotation before the character exists.</summary>
        public Quaternion Rotation
        {
            get
            {
                if (!IsValid)
                    return transform.rotation;

                quaternion r = quaternion.identity;
                RigidCharacter.GetRotation(ref r, true);
                return r;
            }
        }

        /// <summary>Object layer the character's body is on.</summary>
        public uint EffectiveObjectLayer => overrideObjectLayer ? objectLayer : DefaultMovingLayer();

        /// <summary>When true, <see cref="SimpleMove"/> adds the horizontal velocity of the ground the character stands on, so it rides moving platforms. On by default.</summary>
        public bool InheritGroundVelocity
        {
            get => inheritGroundVelocity;
            set => inheritGroundVelocity = value;
        }

        #endregion

        #region Native Factory

        protected override CharacterBase NativeCreate()
        {
            using CharacterSettings settings = CharacterSettings.Create();
            settings.Up = up.normalized;
            settings.MaxSlopeAngle = maxSlopeAngle * Mathf.Deg2Rad;
            settings.EnhancedInternalEdgeRemoval = enhancedInternalEdgeRemoval;
            settings.SupportingVolume = new Unity.Mathematics.Geometry.Plane((float3)supportingVolumeNormal.normalized, supportingVolumeOffset);
            settings.Shape = BuildShape(capsuleHeight, capsuleRadius, capsuleCenter);
            settings.Layer = new ObjectLayer(EffectiveObjectLayer);
            settings.Mass = mass;
            settings.Friction = friction;
            settings.GravityFactor = gravityFactor;
            settings.AllowedDOFs = allowedDoFs;

            JoltRVec3 position = JoltMath.ToRVec3(transform.position);
            quaternion rotation = transform.rotation;

            Character character = Character.Create(settings, position, rotation, userData, Jolt.PhysicsSystem);
            BodyID = character.GetBodyID();
            _inWorld = false;
            _appliedHeight = capsuleHeight;
            _appliedRadius = capsuleRadius;
            _appliedCenter = capsuleCenter;
            return character;
        }

        protected override void OnPostCreate()
        {
            CharacterRegistry.RegisterBody(BodyID, this);
            JoltContactEvents.SetBodyOwner(BodyID, gameObject, ShapeComponent);
        }

        protected override void NativeEnable()
        {
            if (!_inWorld)
            {
                RigidCharacter.AddToPhysicsSystem(activationMode, true);
                _inWorld = true;
            }

            RigidCharacter.Activate(true);
        }

        protected override void NativeDisable()
        {
            // Like a disabled Rigidbody, it leaves the simulation and queries.
            if (_inWorld)
            {
                RigidCharacter.RemoveFromPhysicsSystem(true);
                _inWorld = false;
            }
        }

        protected override void NativeDestroy()
        {
            CharacterRegistry.UnregisterBody(BodyID, this);
            JoltContactEvents.ClearBodyOwner(BodyID);

            if (_inWorld)
                RigidCharacter.RemoveFromPhysicsSystem(true);

            _inWorld = false;

            RigidCharacter.Dispose();
            _testShape = null;
            ReleaseOwnedShapes();
            BodyID = new BodyID(CharacterRegistry.InvalidID);
        }

        // The built-in capsule carries its center. A shape component is used with the Transform's scale.
        private Shape BuildShape(float capsuleH, float capsuleR, Vector3 capsuleC)
        {
            if (!UsesBuiltInCapsule)
                return ResolveShape();

            Shape capsule = CreateCapsule(capsuleH, capsuleR, 1f);
            return Own(PhysicsShapeBuilder.BakeTransform(capsule, capsuleC, Quaternion.identity, Vector3.one, this), capsule);
        }

        private static uint DefaultMovingLayer()
        {
            JoltConfiguration config = Jolt.IsInitialized ? Jolt.PhysicsWorld.Configuration : null;
            return config ? config.DefaultMovingLayer : 1u;
        }

        #endregion

        #region Lifecycle

        protected override void OnEnable()
        {
            base.OnEnable();

            if (!IsValid || !Jolt.IsInitialized)
                return;

            // The Transform may have moved while the character was disabled.
            transform.GetPositionAndRotation(out Vector3 p, out Quaternion r);
            if (p != Position || r != Rotation)
                RigidCharacter.SetPositionAndRotation(JoltMath.ToRVec3(p), r, Activation.Activate, true);

            // Rigid characters have a real BodyID, so the batched transform sync writes and interpolates the Transform.
            // Like a dynamic body, a Transform moved by script teleports the character.
            Jolt.PhysicsWorld.RegisterBody(this, BodySyncMode.Dynamic, Interpolates);

            PhysicsWorld.OnPostPhysicsTick -= OnPostPhysicsTick;
            if (autoPostSimulation)
                PhysicsWorld.OnPostPhysicsTick += OnPostPhysicsTick;
        }

        protected override void OnDisable()
        {
            PhysicsWorld.OnPostPhysicsTick -= OnPostPhysicsTick;

            if (IsValid && Jolt.IsInitialized)
                Jolt.PhysicsWorld.UnregisterBody(this);

            base.OnDisable();
        }

        private bool Interpolates => interpolationMode == BodyInterpolation.Interpolate;

        protected override void OnInterpolationChanged()
        {
            if (isActiveAndEnabled && Jolt.IsInitialized)
                Jolt.PhysicsWorld.SetInterpolation(BodyID, Interpolates);
        }

        private void OnPostPhysicsTick(float deltaTime)
        {
            if (!IsValid || !_inWorld)
                return;

            RigidCharacter.PostSimulation(postSimulationMaxSeparationDistance, postSimulationLockBodies);
        }

        /// <summary>Updates the ground state now. This normally runs after every physics step.</summary>
        public void PostSimulation()
        {
            if (IsValid && _inWorld)
                RigidCharacter.PostSimulation(postSimulationMaxSeparationDistance, postSimulationLockBodies);
        }

        #endregion

        #region Public API

        /// <summary>Adds an instantaneous linear impulse to the character, in mass times change of velocity.</summary>
        public void AddImpulse(Vector3 impulse, bool lockBodies = true)
        {
            RigidCharacter.AddImpulse(impulse, lockBodies);
        }

        /// <summary>Adds linear velocity directly without going through the impulse calculation.</summary>
        public void AddLinearVelocity(Vector3 velocityChange, bool lockBodies = true)
        {
            RigidCharacter.AddLinearVelocity(velocityChange, lockBodies);
        }

        /// <summary>
        /// Teleports the character to a new world-space position. The Transform jumps there at once, without
        /// interpolating from the old position. Setting transform.position does the same at the next physics step.
        /// </summary>
        public void SetPosition(Vector3 position, Activation activation = Activation.Activate, bool lockBodies = true)
        {
            JoltRVec3 p = JoltMath.ToRVec3(position);
            RigidCharacter.SetPosition(p, activation, lockBodies);
            TeleportTransform(p, Rotation);
        }

        /// <summary>
        /// Turns the character to a new world-space rotation. The Transform turns at once and keeps its interpolated
        /// position, so it can be called every frame to face the walking direction.
        /// </summary>
        public void SetRotation(Quaternion rotation, Activation activation = Activation.Activate, bool lockBodies = true)
        {
            quaternion r = math.normalize((quaternion)rotation);
            RigidCharacter.SetRotation(r, activation, lockBodies);

            // The sync sees a Transform turned by script and restarts the rotation blend at the next step.
            transform.rotation = r;
        }

        /// <summary>
        /// Teleports the character to a new world-space pose in one call. The Transform jumps there at once, without
        /// interpolating from the old pose.
        /// </summary>
        public void SetPositionAndRotation(Vector3 position, Quaternion rotation, Activation activation = Activation.Activate, bool lockBodies = true)
        {
            JoltRVec3 p = JoltMath.ToRVec3(position);
            quaternion r = math.normalize((quaternion)rotation);
            RigidCharacter.SetPositionAndRotation(p, r, activation, lockBodies);
            TeleportTransform(p, r);
        }

        // Moves the Transform to a teleported pose and restarts interpolation there, so the character does not slide
        // over from its old pose.
        private void TeleportTransform(in JoltRVec3 position, quaternion rotation)
        {
            transform.SetPositionAndRotation(new Vector3((float)position.x, (float)position.y, (float)position.z), rotation);

            if (Jolt.IsInitialized)
                Jolt.PhysicsWorld.NotifyTeleported(BodyID, position, rotation, true);
        }

        /// <summary>
        /// Replaces the collision shape. With a finite <paramref name="maxPenetrationDepth"/> Jolt first checks the
        /// new shape fits and returns false if not. <see cref="float.MaxValue"/> switches without checking.
        /// </summary>
        public bool SetShape(Shape shape, float maxPenetrationDepth = 0.5f, bool lockBodies = true)
        {
            return IsValid && shape != null && RigidCharacter.SetShape(shape, maxPenetrationDepth, lockBodies);
        }

        /// <summary>Updates the object layer at runtime.</summary>
        public void SetLayer(ObjectLayer layer, bool lockBodies = true)
        {
            RigidCharacter.SetLayer(layer, lockBodies);
        }

        #endregion

        #region Collision checks for crouching

        /// <summary>
        /// Collects everything <paramref name="shape"/> would touch at <paramref name="position"/> and
        /// <paramref name="rotation"/>. Uses Jolt's Character::CheckCollision with the character's layer, ignoring its
        /// own body and sensors. Fills <paramref name="hits"/> and returns the total number of hits.
        /// </summary>
        public int CheckCollision(Vector3 position, Quaternion rotation, Vector3 movementDirection, float maxSeparationDistance, Shape shape, Span<CharacterCollisionHit> hits)
        {
            if (!IsValid || shape == null)
                return 0;

            JoltRVec3 p = JoltMath.ToRVec3(position);
            return (int)RigidCharacter.CheckCollision(p, rotation, movementDirection, maxSeparationDistance, shape, p, hits, true);
        }

        /// <summary>Same as the span overload, but clears <paramref name="results"/> and adds the hits to it. Returns the count.</summary>
        public int CheckCollision(Vector3 position, Quaternion rotation, Vector3 movementDirection, float maxSeparationDistance, Shape shape, List<CharacterCollisionHitInfo> results)
        {
            results?.Clear();
            int total = CheckCollision(position, rotation, movementDirection, maxSeparationDistance, shape, HitBuffer);

            if (results == null)
                return total;

            int n = Math.Min(total, HitBuffer.Length);
            for (int i = 0; i < n; i++)
                results.Add(new CharacterCollisionHitInfo(HitBuffer[i]));
            return total;
        }

        /// <summary>
        /// True when <paramref name="shape"/> fits at the character's pose, so nothing overlaps it by more than
        /// <paramref name="maxPenetration"/>. The default allows the small overlap a resting body has with the ground.
        /// Jolt's samples use 1.5 times the penetration slop.
        /// </summary>
        public bool IsShapeClear(Shape shape, float maxPenetration = DefaultMaxPenetration)
        {
            if (!IsValid || shape == null)
                return false;

            int total = CheckCollision(Position, Rotation, Vector3.zero, 0f, shape, HitBuffer);
            int n = Math.Min(total, HitBuffer.Length);
            for (int i = 0; i < n; i++)
                if (HitBuffer[i].PenetrationDepth > maxPenetration)
                    return false;
            return true;
        }

        /// <summary>True when a built-in capsule of the given size fits where the character is. Use it to check for room to stand up.</summary>
        public bool CanResizeCapsule(float newHeight, float newRadius, Vector3 newCenter)
        {
            if (!IsValid)
                return false;

            if (_testShape == null || !Mathf.Approximately(_testHeight, newHeight) || !Mathf.Approximately(_testRadius, newRadius) || _testCenter != newCenter)
            {
                Shape capsule = CreateCapsule(newHeight, newRadius, 1f);
                _testShape = Own(PhysicsShapeBuilder.BakeTransform(capsule, newCenter, Quaternion.identity, Vector3.one, this), capsule);
                _testHeight = newHeight;
                _testRadius = newRadius;
                _testCenter = newCenter;
            }

            return IsShapeClear(_testShape);
        }

        /// <summary>True when a capsule of <paramref name="newHeight"/> fits with the bottom kept in place.</summary>
        public bool CanResizeCapsule(float newHeight) => CanResizeCapsule(newHeight, radius, CenterKeepingFeet(newHeight));

        /// <summary>Resizes the built-in capsule if the new size fits. Otherwise returns false and keeps the old size.</summary>
        public bool TryResizeCapsule(float newHeight, float newRadius, Vector3 newCenter)
        {
            if (!UsesBuiltInCapsule)
                throw new InvalidOperationException($"'{name}' uses a PhysicsShape; resize it with SetShape instead.");

            if (IsValid && !CanResizeCapsule(newHeight, newRadius, newCenter))
                return false;

            capsuleCenter = newCenter;
            capsuleHeight = Mathf.Max(0f, newHeight);
            capsuleRadius = Mathf.Max(0.001f, newRadius);

            if (IsValid)
                OnCapsuleChanged();

            return true;
        }

        /// <summary>Resizes the built-in capsule to <paramref name="newHeight"/> keeping its bottom in place, if it fits.</summary>
        public bool TryResizeCapsule(float newHeight) => TryResizeCapsule(newHeight, radius, CenterKeepingFeet(newHeight));

        private Vector3 CenterKeepingFeet(float newHeight)
        {
            GetScaledCapsule(height, radius, out float oldScaled, out _);
            GetScaledCapsule(newHeight, radius, out float newScaled, out _);
            Vector3 localUp = Quaternion.Inverse(Rotation) * Up;
            return capsuleCenter + localUp * (0.5f * (newScaled - oldScaled));
        }

        protected override void OnCapsuleChanged()
        {
            _appliedHeight = capsuleHeight;
            _appliedRadius = capsuleRadius;
            _appliedCenter = capsuleCenter;
            RigidCharacter.SetShape(BuildShape(capsuleHeight, capsuleRadius, capsuleCenter), float.MaxValue, true);
        }

        #endregion

#if UNITY_EDITOR
        protected override void OnValidate()
        {
            base.OnValidate();
            mass = Mathf.Max(0.001f, mass);
            friction = Mathf.Max(0f, friction);
            postSimulationMaxSeparationDistance = Mathf.Max(0f, postSimulationMaxSeparationDistance);

            if (Application.isPlaying && IsValid && UsesBuiltInCapsule
                && (!Mathf.Approximately(_appliedHeight, capsuleHeight) || !Mathf.Approximately(_appliedRadius, capsuleRadius) || _appliedCenter != capsuleCenter))
                UnityEditor.EditorApplication.delayCall += () => { if (this && IsValid) OnCapsuleChanged(); };
        }
#endif
    }
}
