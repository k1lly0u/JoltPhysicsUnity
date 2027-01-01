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
    /// Jolt's virtual character. A player-style controller that moves by collision checks instead of being simulated,
    /// with stair walking, slope limits, moving platforms and character-vs-character collision. Use it like Unity's
    /// <c>CharacterController</c>.
    /// <code>
    /// JoltCollisionFlags flags = character.Move(velocity * Time.deltaTime);
    /// if (character.isGrounded) ...
    /// </code>
    ///
    /// <para>There are two ways to drive it. In Unity style you call <see cref="Move"/> or <see cref="SimpleMove"/>,
    /// usually from Update. The character moves right away and its Transform is updated. The first call turns the
    /// automatic update off. In velocity style you leave <c>Auto Update</c> on, set <see cref="DesiredVelocity"/> and
    /// call <see cref="Jump"/>. Every fixed step the character is moved with gravity, ground velocity and jumping
    /// handled the way Jolt's samples do.</para>
    ///
    /// <para>The Transform drives the pose between updates. Moving or rotating the Transform from script moves the
    /// character there before its next update, so parenting the character to a moving object works.</para>
    ///
    /// <para>The automatic update runs at the physics rate. With <see cref="PhysicsCharacterBase.interpolation"/> on,
    /// which is the default, it and any update made from FixedUpdate are blended into the Transform every frame, so the
    /// Transform trails the character by up to one step. Move and SimpleMove from Update and every teleport move the
    /// Transform at once.</para>
    ///
    /// <para>Hit objects get <c>OnJoltCollisionEnter/Stay/Exit</c>, and trigger messages when the character has no
    /// inner body. The character's own GameObject gets the same messages plus <c>OnJoltControllerColliderHit</c>.
    /// The C# events are <see cref="ContactAdded"/>, <see cref="ContactPersisted"/>, <see cref="ContactRemoved"/> and
    /// <see cref="ControllerColliderHit"/>. The hooks <see cref="ContactValidate"/>, <see cref="ContactSettings"/> and
    /// <see cref="AdjustBodyVelocity"/> run inside the Jolt update. The raw Jolt listener is
    /// <see cref="ContactListener"/>.</para>
    ///
    /// https://jrouwe.github.io/JoltPhysics/class_character_virtual.html
    /// </summary>
    [AddComponentMenu("Jolt/Characters/Character Virtual")]
    [JoltDocs("class_character_virtual.html")]
    [JoltSource("Physics/Character/CharacterVirtual.h")]
    [JoltWraps("CharacterVirtual", "CharacterVirtualSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "PhysicsCharacterVirtual.html")]
    public partial class PhysicsCharacterVirtual : PhysicsCharacterBase
    {
        /// <summary>Size of an automatically created inner body relative to the character's shape.</summary>
        public const float InnerBodyFraction = 0.9f;

        #region Inspector Fields

        [SerializeField, Tooltip("Center. Offset of the collision shape from the Transform position, in the character's local space and metres. Same as CharacterController.center.")]
        private Vector3 shapeOffset;

        [SerializeField, Min(0f), Tooltip("Step Offset. The highest step in metres the character walks up, like CharacterController.stepOffset. 0 turns stair walking off. Needs Extended Update.")]
        private float stairStepHeight = 0.3f;

        [SerializeField, Min(0f), Tooltip("Skin Width. The gap in metres the character keeps from geometry, like CharacterController.skinWidth. This is Jolt's character padding. Applied when the character is created.")]
        private float characterPadding = 0.02f;

        [SerializeField, Min(0f), Tooltip("Min Move Distance. Move() calls shorter than this many metres do not move the character, like CharacterController.minMoveDistance.")]
        private float minMoveLength;

        [Group("Movement")]
        [SerializeField, Tooltip("Every fixed step, move the character with Desired Velocity, gravity, jumping and moving platforms handled. Turns itself off the first time Move or SimpleMove is called.")]
        private bool autoUpdate = true;

        [Group("Movement")]
        [SerializeField, Tooltip("Use Jolt's ExtendedUpdate, which adds stair walking and sticking to the floor, instead of the basic Update.")]
        private bool extendedUpdate = true;

        [Group("Movement")]
        [SerializeField, Tooltip("Gravity multiplier for the automatic update and SimpleMove.")]
        private float gravityFactor = 1f;

        [Group("Movement")]
        [SerializeField, Tooltip("Ride moving platforms. While on the ground, the ground's velocity is added to the character's movement.")]
        private bool inheritGroundVelocity = true;

        [Group("Movement")]
        [SerializeField, Min(0f), ShowIf(nameof(extendedUpdate)), Tooltip("How far in metres the character is pulled down to stay on the floor when walking down slopes and stairs. 0 turns it off.")]
        private float stickToFloorDistance = 0.5f;

        [Group("Collision")]
        [SerializeField, Tooltip("Choose the object layers yourself. When off, the character and its inner body use the configuration's Default Moving Layer.")]
        private bool overrideObjectLayer;

        [Group("Collision")]
        [SerializeField, ShowIf(nameof(overrideObjectLayer)), ObjectLayer, Tooltip("Object layer the character collides as.")]
        private uint objectLayer = 1;

        [Group("Collision")]
        [SerializeField, Tooltip("Block and be blocked by other virtual characters. Uses Jolt's CharacterVsCharacterCollision, shared by all virtual characters in the world.")]
        private bool collideWithCharacters = true;

        [Group("Collision")]
        [SerializeField, Tooltip("Give the character a kinematic inner body so raycasts, triggers and rigid bodies see it.")]
        private bool createInnerBody = true;

        [Group("Collision")]
        [SerializeField, ShowIf(nameof(createInnerBody)), Tooltip("Shape of the inner body, used unscaled. When empty, a slightly smaller copy of the character's own shape is used.")]
        private PhysicsShape innerBodyShape;

        [Group("Collision")]
        [SerializeField, ShowIf(nameof(overrideObjectLayer)), ObjectLayer, Tooltip("Object layer of the inner body.")]
        private uint innerBodyLayer = 1;

        [Group("Collision")]
        [SerializeField, Min(0.001f), Tooltip("Mass of the character in kg. Used to push down on what it stands on.")]
        private float mass = 70.0f;

        [Group("Collision")]
        [SerializeField, Min(0f), Tooltip("Maximum force in N the character pushes dynamic bodies with.")]
        private float maxStrength = 100.0f;

        [Group("Collision")]
        [SerializeField, Tooltip("Default for every contact. Moving bodies and other characters can push this character. Sets Jolt's CharacterContactSettings.mCanPushCharacter.")]
        private bool canBePushed = true;

        [Group("Collision")]
        [SerializeField, Tooltip("Default for every contact. This character pushes dynamic bodies. Sets Jolt's CharacterContactSettings.mCanReceiveImpulses.")]
        private bool canPushBodies = true;

        [Group("Jolt Collision Detection")]
        [SerializeField, Tooltip("How back-facing triangles are treated during the collision sweep.")]
        private BackFaceMode backFaceMode = BackFaceMode.CollideWithBackFaces;

        [Group("Jolt Collision Detection")]
        [SerializeField, Min(0f), Tooltip("How far in metres outside the shape contacts are collected ahead of time. Too small and the character gets stuck, too large and it hits ghost contacts.")]
        private float predictiveContactDistance = 0.1f;

        [Group("Jolt Collision Detection")]
        [SerializeField, Tooltip("Maximum number of collision iterations per update.")]
        private uint maxCollisionIterations = 5;

        [Group("Jolt Collision Detection")]
        [SerializeField, Tooltip("Maximum number of constraint solver iterations per update.")]
        private uint maxConstraintIterations = 15;

        [Group("Jolt Collision Detection")]
        [SerializeField, Min(1.0e-6f), Tooltip("When this many seconds are left to simulate the update stops.")]
        private float minTimeRemaining = 1.0e-4f;

        [Group("Jolt Collision Detection")]
        [SerializeField, Min(0f), Tooltip("How far in metres the character may penetrate geometry.")]
        private float collisionTolerance = 1.0e-3f;

        [Group("Jolt Collision Detection")]
        [SerializeField, Tooltip("Maximum number of contacts kept after hit reduction.")]
        private uint maxNumHits = 256;

        [Group("Jolt Collision Detection")]
        [SerializeField, Range(-1f, 90f), Tooltip("Contacts whose normals differ by less than this angle in degrees are merged. -1 turns merging off.")]
        private float hitReductionMaxAngle = 2.5f;

        [Group("Jolt Collision Detection")]
        [SerializeField, Range(0f, 1f), Tooltip("How fast penetration is resolved. 0 is never and 1 is in one update.")]
        private float penetrationRecoverySpeed = 1.0f;

        [Group("Jolt Stair Walking")]
        [SerializeField, Min(0f), ShowIf(nameof(extendedUpdate)), Tooltip("Minimum distance in metres stepped forward onto a stair.")]
        private float stairStepForward = 0.02f;

        [Group("Jolt Stair Walking")]
        [SerializeField, Min(0f), ShowIf(nameof(extendedUpdate)), Tooltip("Extra forward distance in metres used to test the stair's slope when the forward step is small.")]
        private float stairStepForwardTest = 0.15f;

        [Group("Jolt Stair Walking")]
        [SerializeField, Range(0f, 90f), ShowIf(nameof(extendedUpdate)), Tooltip("Largest angle in degrees between the movement and a stair's contact normal at which the step test turns toward the stair.")]
        private float stairAngleForwardContact = 75f;

        [Group("Jolt Stair Walking")]
        [SerializeField, Min(0f), ShowIf(nameof(extendedUpdate)), Tooltip("Extra distance in metres stepped down after a stair step, so the character can step further down than up.")]
        private float stairStepDownExtra;

        #endregion

        #region Runtime State

        private CharacterID _id = new CharacterID(CharacterRegistry.InvalidID);
        private Shape _currentShape;
        private Shape _testCapsule;
        private float _testCapsuleHeight = -1f, _testCapsuleRadius = -1f;
        private float _appliedHeight, _appliedRadius;

        private BroadPhaseLayerFilter _broadPhaseFilter;
        private ObjectLayerFilter _objectLayerFilter;
        private uint _filterLayer = CharacterRegistry.InvalidID;

        private BodyFilter _bodyFilterOverride;
        private ShapeFilter _shapeFilterOverride;
        private BodyFilterEvents _bodyFilterEvents;
        private BodyFilter _bodyFilterFromEvents;
        private readonly HashSet<uint> _ignoredBodies = new();

        private Vector3 _desiredVelocity;
        private float _pendingJumpSpeed;
        private float _simpleMoveVerticalSpeed;
        private Vector3? _gravityOverride;
        private bool _controllerDriven;
        private bool _innerBodyRemoved;

        private Vector3 _velocity;
        private JoltCollisionFlags _collisionFlags;
        private Vector3 _lastMotion;

        private bool _hasWrittenTransform;
        private Vector3 _lastWrittenPosition;
        private Quaternion _lastWrittenRotation;

        // Pose at the start and the end of the latest physics step, blended into the Transform every frame while
        // _interpolating is set. _currentStepTime is the Time.fixedTimeAsDouble of that step.
        private bool _interpolating;
        private Vector3 _previousPosition, _currentPosition;
        private Quaternion _previousRotation = Quaternion.identity, _currentRotation = Quaternion.identity;
        private double _currentStepTime = double.NaN;

        private static readonly CharacterCollisionHit[] HitBuffer = new CharacterCollisionHit[64];

        // Characters whose Transform is blended every frame.
        private static readonly List<PhysicsCharacterVirtual> Interpolating = new();

        #endregion

        #region Unity-style API like CharacterController

        /// <summary>
        /// Moves the character by <paramref name="motion"/> in metres right away, sliding along what it hits, walking
        /// up steps up to <see cref="stepOffset"/> and sticking to the floor. Like CharacterController.Move, no gravity
        /// is added. While on a moving platform its motion is added, see <c>Inherit Ground Velocity</c>. Returns what
        /// the character touched. The first call turns the automatic fixed-step update off.
        /// </summary>
        public JoltCollisionFlags Move(Vector3 motion)
        {
            if (!IsValid)
                return JoltCollisionFlags.None;

            _controllerDriven = true;
            return MoveInternal(motion, FrameDeltaTime());
        }

        /// <summary>
        /// Moves the character with <paramref name="speed"/> in m/s along the ground for this frame, with gravity
        /// added, like CharacterController.SimpleMove. The vertical part of <paramref name="speed"/> is ignored.
        /// <see cref="Jump"/> works here too. Call once per frame. Returns <see cref="PhysicsCharacterBase.isGrounded"/>.
        /// </summary>
        public bool SimpleMove(Vector3 speed)
        {
            if (!IsValid)
                return false;

            _controllerDriven = true;
            float dt = FrameDeltaTime();
            Vector3 upDir = Up;
            Vector3 horizontal = speed - Vector3.Dot(speed, upDir) * upDir;

            if (isGrounded && _simpleMoveVerticalSpeed <= 0f)
                _simpleMoveVerticalSpeed = 0f;

            if (_pendingJumpSpeed > 0f && isGrounded)
                _simpleMoveVerticalSpeed = _pendingJumpSpeed;

            _pendingJumpSpeed = 0f;

            _simpleMoveVerticalSpeed += Vector3.Dot(Gravity, upDir) * gravityFactor * dt;

            MoveInternal((horizontal + upDir * _simpleMoveVerticalSpeed) * dt, dt);

            // Hitting a ceiling stops the upward speed and landing stops the fall.
            if ((_collisionFlags & JoltCollisionFlags.Above) != 0 && _simpleMoveVerticalSpeed > 0f)
                _simpleMoveVerticalSpeed = 0f;

            if (isGrounded && _simpleMoveVerticalSpeed < 0f)
                _simpleMoveVerticalSpeed = 0f;

            return isGrounded;
        }

        /// <summary>The character's actual velocity during its last update, distance moved over time, like CharacterController.velocity.</summary>
        // ReSharper disable once InconsistentNaming
        public Vector3 velocity => _velocity;

        /// <summary>What the character touched during its last update, like CharacterController.collisionFlags.</summary>
        // ReSharper disable once InconsistentNaming
        public JoltCollisionFlags collisionFlags => _collisionFlags;

        /// <summary>Highest step in metres the character walks up, like CharacterController.stepOffset. 0 turns stair walking off.</summary>
        // ReSharper disable once InconsistentNaming
        public float stepOffset
        {
            get => stairStepHeight;
            set => stairStepHeight = Mathf.Max(0f, value);
        }

        /// <summary>
        /// Gap the character keeps from geometry, like CharacterController.skinWidth. This is Jolt's character padding.
        /// Jolt fixes it when the character is created, so a change applies the next time it is created.
        /// </summary>
        // ReSharper disable once InconsistentNaming
        public float skinWidth
        {
            get => IsValid ? VirtualCharacter.GetCharacterPadding() : characterPadding;
            set => characterPadding = Mathf.Max(0f, value);
        }

        /// <summary>Move() calls shorter than this do not move the character, like CharacterController.minMoveDistance.</summary>
        // ReSharper disable once InconsistentNaming
        public float minMoveDistance
        {
            get => minMoveLength;
            set => minMoveLength = Mathf.Max(0f, value);
        }

        /// <summary>Offset of the shape from the Transform position in local space, like CharacterController.center.
        /// Changing it at runtime moves the shape right away, so it can end up inside geometry.</summary>
        // ReSharper disable once InconsistentNaming
        public Vector3 center
        {
            get => shapeOffset;
            set
            {
                shapeOffset = value;
                if (IsValid)
                    VirtualCharacter.ShapeOffset = value;
            }
        }

        #endregion

        #region Properties

        /// <summary>The underlying Jolt CharacterVirtual.</summary>
        public CharacterVirtual VirtualCharacter => (CharacterVirtual)CharacterOrThrow;

        /// <summary>Jolt's ID for this virtual character. Contacts and hits name the other character with this ID.</summary>
        public CharacterID ID => _id;

        /// <summary>BodyID of the kinematic inner body, which raycasts, triggers and rigid bodies see. Invalid without one.</summary>
        public BodyID InnerBodyID => BodyID;

        /// <summary>True when the character has an inner body.</summary>
        public bool HasInnerBody => BodyID.Id != CharacterRegistry.InvalidID;

        /// <summary>Position of the character. This is the bottom of the shape when <see cref="center"/> is half the
        /// height. Setting it teleports without refreshing contacts, see <see cref="Teleport"/>.</summary>
        public Vector3 Position
        {
            get
            {
                if (!IsValid)
                    return transform.position;

                JoltRVec3 p = VirtualCharacter.Position;
                return new Vector3((float)p.x, (float)p.y, (float)p.z);
            }
            set
            {
                if (!IsValid)
                {
                    transform.position = value;
                    return;
                }

                VirtualCharacter.Position = JoltMath.ToRVec3(value);
                WriteTransform();
            }
        }

        /// <summary>
        /// Rotation of the character. Setting it turns the character and its Transform right away. While the Transform
        /// is interpolated, setting it during a fixed step turns the Transform smoothly over the next update instead.
        /// Before the character exists it reads and writes the Transform.
        /// </summary>
        public Quaternion Rotation
        {
            get => IsValid ? (Quaternion)VirtualCharacter.Rotation : transform.rotation;
            set
            {
                if (!IsValid)
                {
                    transform.rotation = value;
                    return;
                }

                VirtualCharacter.Rotation = value;
                if (!_interpolating)
                {
                    WriteTransform();
                    return;
                }

                // The next update blends to the new rotation.
                if (Time.inFixedTimeStep)
                    return;

                // Turned between steps. The Transform turns now and keeps its blended position.
                _previousRotation = _currentRotation = value;
                transform.rotation = value;
                RememberTransform();
            }
        }

        /// <summary>Jolt's velocity of the character in m/s, which the next update moves it with.</summary>
        public Vector3 LinearVelocity
        {
            get => IsValid ? (Vector3)VirtualCharacter.LinearVelocity : Vector3.zero;
            set
            {
                if (IsValid)
                    VirtualCharacter.LinearVelocity = value;
            }
        }

        /// <summary>
        /// Movement velocity in m/s for the automatic update, usually horizontal. Each fixed step the character moves
        /// with this plus gravity and, on the ground, the ground's velocity. Writing zero stops it.
        /// </summary>
        public Vector3 DesiredVelocity
        {
            get => _desiredVelocity;
            set => _desiredVelocity = value;
        }

        /// <summary>Automatic fixed-step update for velocity style. Turned off by the first Move or SimpleMove call. Set true to turn it back on.</summary>
        public bool AutoUpdate
        {
            get => autoUpdate && !_controllerDriven;
            set
            {
                autoUpdate = value;
                if (value)
                    _controllerDriven = false;
            }
        }

        /// <summary>Use ExtendedUpdate, which adds stairs and sticking to the floor, instead of Update.</summary>
        public bool UseExtendedUpdate
        {
            get => extendedUpdate;
            set => extendedUpdate = value;
        }

        /// <summary>Multiplier on <see cref="Gravity"/> for the automatic update and SimpleMove. Defaults to 1, and 0 turns gravity off.</summary>
        public float GravityFactor
        {
            get => gravityFactor;
            set => gravityFactor = value;
        }

        /// <summary>
        /// The gravity this character feels in m/s². The automatic update and SimpleMove add it, times
        /// <see cref="GravityFactor"/>, to the velocity. Every update hands it to Jolt, which uses it to push down on
        /// the body the character stands on. By default it is the world gravity turned to point along
        /// -<see cref="PhysicsCharacterBase.Up"/>. That is exactly <c>PhysicsSystem.Gravity</c> while Up is the world
        /// up, and toward the planet center when Up is set away from it every step. Setting it overrides that, and
        /// <see cref="ResetGravity"/> goes back to the default.
        /// </summary>
        public Vector3 Gravity
        {
            get => _gravityOverride ?? DefaultGravity();
            set => _gravityOverride = value;
        }

        /// <summary>Drops a <see cref="Gravity"/> set from code, so the character follows world gravity and its Up again.</summary>
        public void ResetGravity() => _gravityOverride = null;

        /// <summary>Add the ground's velocity while on the ground, for moving platforms.</summary>
        public bool InheritGroundVelocity
        {
            get => inheritGroundVelocity;
            set => inheritGroundVelocity = value;
        }

        /// <summary>How far the character is pulled down to stay on the floor. 0 turns it off.</summary>
        public float StickToFloorDistance
        {
            get => stickToFloorDistance;
            set => stickToFloorDistance = Mathf.Max(0f, value);
        }

        /// <summary>Object layer the character collides as. This is the configuration's Default Moving Layer unless
        /// overridden. Setting it turns the override on.</summary>
        public uint ObjectLayer
        {
            get => EffectiveObjectLayer;
            set
            {
                overrideObjectLayer = true;
                objectLayer = value;
            }
        }

        internal uint EffectiveObjectLayer => overrideObjectLayer ? objectLayer : DefaultMovingLayer();

        private uint EffectiveInnerBodyLayer => overrideObjectLayer ? innerBodyLayer : DefaultMovingLayer();

        private static uint DefaultMovingLayer()
        {
            JoltConfiguration config = Jolt.IsInitialized ? Jolt.PhysicsWorld.Configuration : null;
            return config ? config.DefaultMovingLayer : 1u;
        }

        /// <summary>Block and be blocked by other virtual characters.</summary>
        public bool CollideWithCharacters
        {
            get => collideWithCharacters;
            set
            {
                collideWithCharacters = value;
                if (!IsValid || !isActiveAndEnabled)
                    return;

                if (value)
                    CharacterRegistry.JoinCharacterVsCharacter(this, VirtualCharacter);
                else
                    CharacterRegistry.LeaveCharacterVsCharacter(this, VirtualCharacter);
            }
        }

        /// <summary>Create a kinematic inner body so raycasts, triggers and rigid bodies see the character. Applied when the character is created.</summary>
        public bool CreateInnerBody
        {
            get => createInnerBody;
            set => createInnerBody = value;
        }

        /// <summary>Default for every contact. Other bodies and characters can push this character.</summary>
        public bool CanBePushed
        {
            get => canBePushed;
            set => canBePushed = value;
        }

        /// <summary>Default for every contact. This character pushes dynamic bodies.</summary>
        public bool CanPushBodies
        {
            get => canPushBodies;
            set => canPushBodies = value;
        }

        /// <summary>Mass of the character in kg, used to push down on what it stands on. Defaults to 70 and is kept at 0.001 or more.</summary>
        public float Mass
        {
            get => mass;
            set
            {
                mass = Mathf.Max(0.001f, value);
                if (IsValid)
                    VirtualCharacter.Mass = mass;
            }
        }

        /// <summary>Maximum force in newtons the character pushes dynamic bodies with. Defaults to 100.</summary>
        public float MaxStrength
        {
            get => maxStrength;
            set
            {
                maxStrength = Mathf.Max(0f, value);
                if (IsValid)
                    VirtualCharacter.MaxStrength = maxStrength;
            }
        }

        /// <summary>True if the last update hit the contact cap and dropped contacts because the geometry here is too complex.</summary>
        public bool MaxHitsExceeded => IsValid && VirtualCharacter.GetMaxHitsExceeded();

        /// <summary>
        /// Native body filter used for all character queries instead of the built-in one. Null uses the default. The
        /// ignore list of <see cref="IgnoreBody(BodyID)"/> and <see cref="BodyFilterEvents"/> only apply while this is null.
        /// </summary>
        public BodyFilter BodyFilterOverride
        {
            get => _bodyFilterOverride;
            set => _bodyFilterOverride = value;
        }

        /// <summary>Native shape filter used for all character queries. Null accepts every sub shape.</summary>
        public ShapeFilter ShapeFilterOverride
        {
            get => _shapeFilterOverride;
            set => _shapeFilterOverride = value;
        }

        /// <summary>
        /// Managed body filter of this character, created on first use. Add <c>ShouldCollide</c> handlers to skip
        /// bodies. They are called for every candidate body during the update, on the main thread.
        /// </summary>
        public BodyFilterEvents BodyFilterEvents
        {
            get
            {
                if (_bodyFilterEvents == null)
                {
                    _bodyFilterEvents = new BodyFilterEvents();
                    _bodyFilterEvents.ShouldCollide += IgnoreListShouldCollide;
                    _bodyFilterFromEvents = new BodyFilter(_bodyFilterEvents.Handle, ownsHandle: false);
                }

                return _bodyFilterEvents;
            }
        }

        #endregion

        #region Native Factory

        protected override CharacterBase NativeCreate()
        {
            using CharacterVirtualSettings settings = CharacterVirtualSettings.Create();
            settings.Up = up.normalized;
            settings.MaxSlopeAngle = maxSlopeAngle * Mathf.Deg2Rad;
            settings.EnhancedInternalEdgeRemoval = enhancedInternalEdgeRemoval;
            settings.SupportingVolume = new Unity.Mathematics.Geometry.Plane((float3)supportingVolumeNormal.normalized, supportingVolumeOffset);

            _currentShape = ResolveShape();
            settings.Shape = _currentShape;
            settings.Mass = mass;
            settings.MaxStrength = maxStrength;
            settings.ShapeOffset = shapeOffset;
            settings.BackFaceMode = backFaceMode;
            settings.PredictiveContactDistance = predictiveContactDistance;
            settings.MaxCollisionIterations = maxCollisionIterations;
            settings.MaxConstraintIterations = maxConstraintIterations;
            settings.MinTimeRemaining = minTimeRemaining;
            settings.CollisionTolerance = collisionTolerance;
            settings.CharacterPadding = characterPadding;
            settings.MaxNumHits = maxNumHits;
            settings.HitReductionCosMaxAngle = HitReductionCos();
            settings.PenetrationRecoverySpeed = penetrationRecoverySpeed;

            if (createInnerBody)
            {
                settings.InnerBodyShape = CreateInnerShape(_currentShape);
                settings.InnerBodyLayer = EffectiveInnerBodyLayer;
            }

            JoltRVec3 position = JoltMath.ToRVec3(transform.position);
            quaternion rotation = transform.rotation;

            CharacterVirtual character = CharacterVirtual.Create(settings, position, rotation, userData, Jolt.PhysicsSystem);

            BodyID = character.GetInnerBodyID();
            _id = character.GetID();
            _appliedHeight = capsuleHeight;
            _appliedRadius = capsuleRadius;

            CreateListener(character);
            return character;
        }

        protected override void OnPostCreate()
        {
            CharacterRegistry.RegisterVirtual(_id, this);
            CharacterRegistry.RegisterBody(BodyID, this);

            // The inner body reports only sensor contacts, which are triggers, as this character.
            if (HasInnerBody)
                JoltContactEvents.SetBodyOwner(BodyID, gameObject, ShapeComponent, sensorContactsOnly: true);

            RememberTransform();
        }

        protected override void NativeEnable() { }

        protected override void NativeDisable() { }

        protected override void NativeDestroy()
        {
            StopInterpolating();

            CharacterVirtual character = VirtualCharacter;

            CharacterRegistry.LeaveCharacterVsCharacter(this, character);
            CharacterRegistry.UnregisterVirtual(_id, this);
            CharacterRegistry.UnregisterBody(BodyID, this);

            if (HasInnerBody)
                JoltContactEvents.ClearBodyOwner(BodyID);

            // Jolt removes the inner body in the character's destructor, so it has to be in the world.
            if (_innerBodyRemoved && HasInnerBody)
                Jolt.PhysicsSystem.BodyInterface.AddBody(BodyID, Activation.DontActivate);

            _innerBodyRemoved = false;

            DestroyListener(character);
            character.Dispose();

            _broadPhaseFilter?.Dispose();
            _objectLayerFilter?.Dispose();
            _broadPhaseFilter = null;
            _objectLayerFilter = null;
            _filterLayer = CharacterRegistry.InvalidID;

            _bodyFilterFromEvents?.Dispose();
            _bodyFilterEvents?.Dispose();
            _bodyFilterFromEvents = null;
            _bodyFilterEvents = null;

            _testCapsule = null;
            _currentShape = null;
            ReleaseOwnedShapes();

            BodyID = new BodyID(CharacterRegistry.InvalidID);
            _id = new CharacterID(CharacterRegistry.InvalidID);
        }

        private Shape CreateInnerShape(Shape characterShape)
        {
            if (innerBodyShape)
                return innerBodyShape.GetOrCreateShape();

            if (UsesBuiltInCapsule)
                return CreateCapsule(capsuleHeight, capsuleRadius, InnerBodyFraction);

            return Own(PhysicsShapeBuilder.ApplyScale(characterShape, Vector3.one * InnerBodyFraction, this), characterShape);
        }

        #endregion

        #region Lifecycle

        protected override void OnEnable()
        {
            base.OnEnable();

            if (!IsValid || !Jolt.IsInitialized)
                return;

            if (_innerBodyRemoved && HasInnerBody)
            {
                Jolt.PhysicsSystem.BodyInterface.AddBody(BodyID, Activation.Activate);
                _innerBodyRemoved = false;
            }

            if (collideWithCharacters)
                CharacterRegistry.JoinCharacterVsCharacter(this, VirtualCharacter);

            PhysicsWorld.OnPrePhysicsTick -= OnPrePhysicsTick;
            PhysicsWorld.OnPrePhysicsTick += OnPrePhysicsTick;

            // The Transform may have moved while the character was disabled.
            SyncFromTransform();
        }

        protected override void OnDisable()
        {
            PhysicsWorld.OnPrePhysicsTick -= OnPrePhysicsTick;

            // A disabled character shows where it really is, not a blend that trails it.
            if (_interpolating)
                WriteTransform();

            if (IsValid && Jolt.IsInitialized)
            {
                EndAllTouches();
                CharacterRegistry.LeaveCharacterVsCharacter(this, VirtualCharacter);

                // Like a disabled CharacterController, nothing collides with a disabled character.
                BodyInterface bodyInterface = Jolt.PhysicsSystem.BodyInterface;
                if (HasInnerBody && bodyInterface.IsAdded(BodyID))
                {
                    bodyInterface.RemoveBody(BodyID);
                    _innerBodyRemoved = true;
                }
            }

            base.OnDisable();
        }

        #endregion

        #region Update Loop

        private void OnPrePhysicsTick(float deltaTime)
        {
            if (!IsValid || !autoUpdate || _controllerDriven)
                return;

            SyncFromTransform();
            ApplyAutoVelocity(deltaTime);
            _lastMotion = LinearVelocity * deltaTime;
            RunUpdate(deltaTime, true);
        }

        /// <summary>
        /// Runs Jolt's character update once with the current <see cref="LinearVelocity"/>, without adding gravity to
        /// it. This is the building block of <see cref="Move"/> for custom movement code. Uses ExtendedUpdate when
        /// enabled. Jolt gets the character's <see cref="Gravity"/>, which follows <see cref="PhysicsCharacterBase.Up"/>
        /// by default. Called from FixedUpdate with interpolation on, the Transform is blended every frame. Called
        /// from Update, the Transform moves at once.
        /// </summary>
        public void UpdateCharacter(float deltaTime)
        {
            if (!IsValid || deltaTime <= 0f)
                return;

            SyncFromTransform();
            _lastMotion = LinearVelocity * deltaTime;
            RunUpdate(deltaTime, Time.inFixedTimeStep);
        }

        /// <summary>Asks for a jump with <paramref name="speed"/> in m/s at the next automatic update or SimpleMove, if the character is on the ground then.</summary>
        public void Jump(float speed)
        {
            _pendingJumpSpeed = Mathf.Max(0f, speed);
        }

        private JoltCollisionFlags MoveInternal(Vector3 motion, float dt)
        {
            SyncFromTransform();

            if (minMoveLength > 0f && motion.sqrMagnitude < minMoveLength * minMoveLength)
                motion = Vector3.zero;

            Vector3 v = motion / dt;
            if (inheritGroundVelocity && GroundState == GroundState.OnGround)
            {
                CharacterVirtual character = VirtualCharacter;
                character.UpdateGroundVelocity();
                v += (Vector3)character.GetGroundVelocity();
            }

            _lastMotion = motion;
            VirtualCharacter.LinearVelocity = v;
            RunUpdate(dt, Time.inFixedTimeStep);
            return _collisionFlags;
        }

        // Velocity for the automatic update, following Jolt's CharacterVirtualTest.
        private void ApplyAutoVelocity(float dt)
        {
            CharacterVirtual character = VirtualCharacter;
            Vector3 upDir = Up;

            if (inheritGroundVelocity)
                character.UpdateGroundVelocity();

            Vector3 current = character.LinearVelocity;
            Vector3 currentVertical = Vector3.Dot(current, upDir) * upDir;
            Vector3 ground = inheritGroundVelocity ? (Vector3)character.GetGroundVelocity() : Vector3.zero;
            bool movingTowardsGround = Vector3.Dot(currentVertical - ground, upDir) < 0.1f;

            Vector3 v;
            if (character.GetGroundState() == GroundState.OnGround && movingTowardsGround)
            {
                v = ground;
                if (_pendingJumpSpeed > 0f)
                    v += upDir * _pendingJumpSpeed;
            }
            else
            {
                v = currentVertical;
            }

            _pendingJumpSpeed = 0f;
            v += Gravity * (gravityFactor * dt);
            v += _desiredVelocity;
            character.LinearVelocity = v;
        }

        // An update inside a fixed step is blended into the Transform every frame when interpolation is on. Any other
        // update writes the Transform at once.
        private void RunUpdate(float dt, bool fixedStep)
        {
            CharacterVirtual character = VirtualCharacter;
            Vector3 before = Position;

            bool interpolate = fixedStep && interpolationMode == BodyInterpolation.Interpolate;
            if (interpolate)
                BeginInterpolatedUpdate(before);

            BeginContactCollection();
            GetFilters(out BroadPhaseLayerFilter bpf, out ObjectLayerFilter olf, out BodyFilter bf, out ShapeFilter sf);

            // The character's own gravity, not the world's, because on a planet the push on the ground must point at its center.
            float3 gravity = Gravity;
            if (extendedUpdate)
            {
                Vector3 upDir = Up;
                ExtendedUpdateSettings settings = new ExtendedUpdateSettings
                {
                    StickToFloorStepDown = -upDir * stickToFloorDistance,
                    WalkStairsStepUp = upDir * stairStepHeight,
                    WalkStairsMinStepForward = stairStepForward,
                    WalkStairsStepForwardTest = stairStepForwardTest,
                    WalkStairsCosAngleForwardContact = Mathf.Cos(stairAngleForwardContact * Mathf.Deg2Rad),
                    WalkStairsStepDownExtra = -upDir * stairStepDownExtra,
                };

                character.ExtendedUpdate(dt, gravity, settings, bpf, olf, bf, sf, Jolt.TempAllocator);
            }
            else
            {
                character.Update(dt, gravity, bpf, olf, bf, sf, Jolt.TempAllocator);
            }

            Vector3 after = Position;
            _velocity = (after - before) / dt;
            _collisionFlags = EndContactCollection();

            if (isGrounded)
                _collisionFlags |= JoltCollisionFlags.Below;

            if (interpolate)
                EndInterpolatedUpdate(after);
            else
                WriteTransform();

            DispatchContactEvents();
        }

        #endregion

        #region Transform

        // Moving or rotating the Transform from script moves the character there.
        private void SyncFromTransform()
        {
            if (!IsValid)
                return;

            if (!_hasWrittenTransform)
            {
                RememberTransform();
                return;
            }

            transform.GetPositionAndRotation(out Vector3 p, out Quaternion r);

            // A script move is a teleport, so the blend restarts there instead of sliding over from the old pose.
            if (p != _lastWrittenPosition)
            {
                VirtualCharacter.Position = JoltMath.ToRVec3(p);
                _previousPosition = _currentPosition = p;
            }

            if (r != _lastWrittenRotation)
            {
                VirtualCharacter.Rotation = r;
                _previousRotation = _currentRotation = r;
            }

            _lastWrittenPosition = p;
            _lastWrittenRotation = r;
        }

        // Moves the Transform to the character's pose now, which also ends any blending.
        private void WriteTransform()
        {
            if (!IsValid)
                return;

            StopInterpolating();

            CharacterVirtual character = VirtualCharacter;
            JoltRVec3 p = character.Position;
            transform.SetPositionAndRotation(new Vector3((float)p.x, (float)p.y, (float)p.z), character.Rotation);
            RememberTransform();
        }

        private void RememberTransform()
        {
            transform.GetPositionAndRotation(out _lastWrittenPosition, out _lastWrittenRotation);
            _hasWrittenTransform = true;
        }

        #endregion

        #region Interpolation

        private void BeginInterpolatedUpdate(Vector3 position)
        {
            double step = Time.fixedTimeAsDouble;

            // Not blending yet, so the Transform shows the character's pose and the blend starts there.
            if (!_interpolating)
            {
                _currentPosition = position;
                _currentRotation = VirtualCharacter.Rotation;
            }

            // A second update in the same step keeps the pose from the start of the step.
            if (!_interpolating || step != _currentStepTime)
            {
                _previousPosition = _currentPosition;
                _previousRotation = _currentRotation;
            }
        }

        private void EndInterpolatedUpdate(Vector3 position)
        {
            _currentPosition = position;
            _currentRotation = VirtualCharacter.Rotation;
            _currentStepTime = Time.fixedTimeAsDouble;

            if (_interpolating)
                return;

            _interpolating = true;
            Interpolating.Add(this);
        }

        private void StopInterpolating()
        {
            if (!_interpolating)
                return;

            _interpolating = false;
            Interpolating.Remove(this);
        }

        protected override void OnInterpolationChanged()
        {
            if (interpolationMode != BodyInterpolation.Interpolate && _interpolating)
                WriteTransform();
        }

        private void GetInterpolatedPose(float alpha, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.Lerp(_previousPosition, _currentPosition, alpha);
            rotation = Quaternion.Slerp(_previousRotation, _currentRotation, alpha);
        }

        // Called once per frame before Update.
        private void ApplyInterpolation(float alpha)
        {
            if (!IsValid)
            {
                StopInterpolating();
                return;
            }

            // The latest step had no update, so there is nothing to blend toward. Show the character where it is.
            if (Time.fixedTimeAsDouble != _currentStepTime)
            {
                WriteTransform();
                return;
            }

            // Takes Transform moves and turns from script, without blending.
            SyncFromTransform();

            GetInterpolatedPose(alpha, out Vector3 position, out Quaternion rotation);
            transform.SetPositionAndRotation(position, rotation);
            RememberTransform();
        }

        /// <summary>Blends the Transform of every interpolated virtual character. The physics world calls it once per frame before Update.</summary>
        internal static void ApplyInterpolationToAll()
        {
            if (Interpolating.Count == 0)
                return;

            float alpha = PhysicsTransformSync.InterpolationAlpha;

            // Backwards, because a character that stops blending removes itself.
            for (int i = Interpolating.Count - 1; i >= 0; i--)
            {
                if (i >= Interpolating.Count)
                    continue;

                PhysicsCharacterVirtual character = Interpolating[i];
                if (!character)
                {
                    Interpolating.RemoveAt(i);
                    continue;
                }

                character.ApplyInterpolation(alpha);
            }
        }

        /// <summary>Number of interpolated virtual characters with an inner body.</summary>
        internal static int InterpolatedInnerBodyCount
        {
            get
            {
                int count = 0;
                foreach (PhysicsCharacterVirtual character in Interpolating)
                {
                    if (character && character.HasInnerBody)
                        count++;
                }

                return count;
            }
        }

        /// <summary>True when <paramref name="id"/> is the inner body of a virtual character whose Transform is blended every frame.</summary>
        internal static bool IsInnerBodyInterpolated(BodyID id)
            => Interpolating.Count > 0 && CharacterRegistry.TryGetByBody(id, out PhysicsCharacterBase c)
                                       && c is PhysicsCharacterVirtual v && v && v._interpolating && v.IsValid;

        /// <summary>
        /// Gets where the inner body <paramref name="id"/> sits when its character is at its blended pose for
        /// <paramref name="alpha"/>. The debug renderer draws inner bodies there. False for any other body.
        /// </summary>
        internal static bool TryGetInterpolatedInnerBodyPose(BodyID id, float alpha, out float3 position, out quaternion rotation)
        {
            position = default;
            rotation = quaternion.identity;

            if (!IsInnerBodyInterpolated(id) || !CharacterRegistry.TryGetByBody(id, out PhysicsCharacterBase c))
                return false;

            PhysicsCharacterVirtual v = (PhysicsCharacterVirtual)c;
            v.GetInterpolatedPose(alpha, out Vector3 p, out Quaternion r);

            // Same placement as Jolt's CharacterVirtual::GetInnerBodyPosition.
            CharacterVirtual character = v.VirtualCharacter;
            position = p + r * (Vector3)character.ShapeOffset + character.GetCharacterPadding() * (Vector3)character.Up;
            rotation = r;
            return true;
        }

        #endregion

        #region Public API

        /// <summary>Teleports the character and refreshes its contacts, which Jolt needs after a jump in position.</summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            if (!IsValid)
            {
                transform.SetPositionAndRotation(position, rotation);
                return;
            }

            VirtualCharacter.Position = JoltMath.ToRVec3(position);
            VirtualCharacter.Rotation = rotation;
            _velocity = Vector3.zero;
            _simpleMoveVerticalSpeed = 0f;
            WriteTransform();
            RefreshContacts();
        }

        /// <summary>Teleports the character to <paramref name="position"/>, keeping its rotation.</summary>
        public void Teleport(Vector3 position) => Teleport(position, Rotation);

        /// <summary>Recomputes the contacts at the current position, after teleporting or when the world changed around the character.</summary>
        public void RefreshContacts()
        {
            if (!IsValid)
                return;

            BeginContactCollection();
            GetFilters(out BroadPhaseLayerFilter bpf, out ObjectLayerFilter olf, out BodyFilter bf, out ShapeFilter sf);
            VirtualCharacter.RefreshContacts(bpf, olf, bf, sf, Jolt.TempAllocator);
            EndContactCollection();
            DispatchContactEvents();
        }

        /// <summary>Re-reads the velocity of the body the character stands on. This is cheap and does no collision check.</summary>
        public void UpdateGroundVelocity()
        {
            if (IsValid)
                VirtualCharacter.UpdateGroundVelocity();
        }

        /// <summary>
        /// Switches the collision shape, for example to a crouching shape. With a finite
        /// <paramref name="maxPenetrationDepth"/> Jolt first checks the new shape fits and returns false if it does
        /// not. <see cref="float.MaxValue"/> switches without checking. The shape is used as is, without the Transform scale.
        /// </summary>
        public bool SetShape(Shape shape, float maxPenetrationDepth = 0.5f)
        {
            if (!IsValid || shape == null)
                return false;

            BeginContactCollection();
            GetFilters(out BroadPhaseLayerFilter bpf, out ObjectLayerFilter olf, out BodyFilter bf, out ShapeFilter sf);
            bool switched = VirtualCharacter.SetShape(shape, maxPenetrationDepth, bpf, olf, bf, sf, Jolt.TempAllocator);
            EndContactCollection();

            if (switched)
                _currentShape = shape;

            DispatchContactEvents();
            return switched;
        }

        /// <summary>Replaces the inner body's shape. Call it after <see cref="SetShape"/> to keep the two matching.</summary>
        public void SetInnerBodyShape(Shape shape)
        {
            if (IsValid && HasInnerBody && shape != null)
                VirtualCharacter.SetInnerBodyShape(shape);
        }

        /// <summary>The shape the character currently collides with.</summary>
        public Shape CurrentShape => IsValid ? _currentShape : null;

        /// <summary>True if the character has moved into a slope that is too steep and could try to walk up a stair.</summary>
        public bool CanWalkStairs(Vector3 linearVelocity) => IsValid && VirtualCharacter.CanWalkStairs(linearVelocity);

        /// <summary>Removes velocity that would push the character up slopes steeper than the slope limit.</summary>
        public Vector3 CancelVelocityTowardsSteepSlopes(Vector3 desiredVelocity)
            => IsValid ? (Vector3)VirtualCharacter.CancelVelocityTowardsSteepSlopes(desiredVelocity) : desiredVelocity;

        /// <summary>Number of contacts Jolt keeps for the character, including predictive ones that were not hit.</summary>
        public int NumActiveContacts => IsValid ? (int)VirtualCharacter.GetNumActiveContacts() : 0;

        /// <summary>
        /// Copies Jolt's active contacts into <paramref name="contacts"/> and returns how many exist, which may be more
        /// than the buffer holds. Only contacts with <c>HadCollision</c> set were actually touched.
        /// </summary>
        public int GetActiveContacts(Span<CharacterContact> contacts)
            => IsValid ? (int)VirtualCharacter.GetActiveContacts(contacts) : 0;

        /// <summary>Replaces the contents of <paramref name="results"/> with the active contacts and returns the count.</summary>
        public int GetActiveContacts(List<CharacterContactInfo> results)
        {
            results?.Clear();

            int total = NumActiveContacts;
            if (results == null || total == 0)
                return total;

            CharacterContact[] buffer = new CharacterContact[total];
            int written = Math.Min(GetActiveContacts(buffer), total);
            for (int i = 0; i < written; i++)
                results.Add(new CharacterContactInfo(buffer[i]));
            return written;
        }

        /// <summary>True if the character touched <paramref name="body"/> in its last update.</summary>
        public bool HasCollidedWith(BodyID body) => IsValid && VirtualCharacter.HasCollidedWithBody(body);

        /// <summary>True if the character touched <paramref name="body"/> in its last update. False for a null body.</summary>
        public bool HasCollidedWith(PhysicsBody body) => body && HasCollidedWith(body.BodyID);

        /// <summary>True if the character touched <paramref name="other"/> in its last update.</summary>
        public bool HasCollidedWith(PhysicsCharacterVirtual other) => other && IsValid && VirtualCharacter.HasCollidedWithCharacter(other.ID);

        /// <summary>Makes the character pass through <paramref name="body"/>, for example an item it carries.</summary>
        public void IgnoreBody(BodyID body)
        {
            _ = BodyFilterEvents;
            _ignoredBodies.Add(body.Id);
        }

        /// <summary>Makes the character pass through the body of <paramref name="body"/>. Does nothing for a null body.</summary>
        public void IgnoreBody(PhysicsBody body)
        {
            if (body)
                IgnoreBody(body.BodyID);
        }

        /// <summary>Makes the character collide with <paramref name="body"/> again after <see cref="IgnoreBody(BodyID)"/>.</summary>
        public void StopIgnoringBody(BodyID body) => _ignoredBodies.Remove(body.Id);

        /// <summary>Makes the character collide with the body of <paramref name="body"/> again. Does nothing for a null body.</summary>
        public void StopIgnoringBody(PhysicsBody body)
        {
            if (body)
                StopIgnoringBody(body.BodyID);
        }

        /// <summary>Removes every body from the ignore list, so the character collides with all of them again.</summary>
        public void ClearIgnoredBodies() => _ignoredBodies.Clear();

        /// <summary>True when <paramref name="id"/> is the inner body of a virtual character. Safe from any thread.</summary>
        public static bool IsInnerBody(BodyID id) => CharacterRegistry.TryGetByBody(id, out PhysicsCharacterBase c) && c is PhysicsCharacterVirtual;

        #endregion

        #region Collision checks for crouching

        /// <summary>
        /// Collects everything <paramref name="shape"/> would touch with the character at
        /// <paramref name="position"/> and <paramref name="rotation"/>, using Jolt's CharacterVirtual::CheckCollision.
        /// The character's center and skin width apply, its own inner body is ignored and other characters are
        /// included. Fills <paramref name="hits"/> and returns the total number of hits, which can be larger than the buffer.
        /// </summary>
        public int CheckCollision(Vector3 position, Quaternion rotation, Vector3 movementDirection, float maxSeparationDistance, Shape shape, Span<CharacterCollisionHit> hits)
        {
            if (!IsValid || shape == null)
                return 0;

            GetFilters(out BroadPhaseLayerFilter bpf, out ObjectLayerFilter olf, out BodyFilter bf, out ShapeFilter sf);
            JoltRVec3 p = JoltMath.ToRVec3(position);
            return (int)VirtualCharacter.CheckCollision(p, rotation, movementDirection, maxSeparationDistance, shape, p,
                bpf, olf, bf, sf, hits);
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
        /// True when <paramref name="shape"/> fits at the character's current pose, offset by
        /// <paramref name="centerOffset"/> in local space, so nothing solid overlaps it by more than
        /// <paramref name="maxPenetration"/> metres. Sensors and the ground the character stands on inside its skin
        /// width do not count.
        /// </summary>
        public bool IsShapeClear(Shape shape, Vector3 centerOffset = default, float maxPenetration = 0f)
        {
            if (!IsValid || shape == null)
                return false;

            Quaternion rotation = Rotation;
            Vector3 position = Position + rotation * centerOffset;
            int total = CheckCollision(position, rotation, Vector3.zero, 0f, shape, HitBuffer);
            int n = Math.Min(total, HitBuffer.Length);
            for (int i = 0; i < n; i++)
            {
                ref CharacterCollisionHit hit = ref HitBuffer[i];
                if (!hit.IsSensorB && hit.PenetrationDepth > maxPenetration)
                    return false;
            }
            return true;
        }

        /// <summary>
        /// True when a capsule of <paramref name="newHeight"/> and <paramref name="newRadius"/> with
        /// <paramref name="newCenter"/> fits where the character is. Use it to check for room to stand up after crouching.
        /// </summary>
        public bool CanResizeCapsule(float newHeight, float newRadius, Vector3 newCenter)
        {
            if (!IsValid)
                return false;

            return IsShapeClear(GetTestCapsule(newHeight, newRadius), newCenter - shapeOffset);
        }

        /// <summary>True when a capsule of <paramref name="newHeight"/> fits with the bottom of the capsule kept in place.</summary>
        public bool CanResizeCapsule(float newHeight) => CanResizeCapsule(newHeight, radius, CenterKeepingFeet(newHeight));

        /// <summary>
        /// Switches the built-in capsule to the new size if it fits, see <see cref="CanResizeCapsule(float, float, Vector3)"/>,
        /// and returns true. Otherwise leaves it and returns false. Use it to crouch and stand up.
        /// </summary>
        public bool TryResizeCapsule(float newHeight, float newRadius, Vector3 newCenter)
        {
            if (!UsesBuiltInCapsule)
                throw new InvalidOperationException($"'{name}' uses a PhysicsShape; resize it with SetShape instead.");

            if (IsValid && !CanResizeCapsule(newHeight, newRadius, newCenter))
                return false;

            center = newCenter;
            height = newHeight;
            radius = newRadius;
            return true;
        }

        /// <summary>Resizes the built-in capsule to <paramref name="newHeight"/> keeping its bottom in place, if it fits.</summary>
        public bool TryResizeCapsule(float newHeight) => TryResizeCapsule(newHeight, radius, CenterKeepingFeet(newHeight));

        private Vector3 CenterKeepingFeet(float newHeight)
        {
            GetScaledCapsule(height, radius, out float oldScaled, out _);
            GetScaledCapsule(newHeight, radius, out float newScaled, out _);
            Vector3 localUp = Quaternion.Inverse(Rotation) * Up;
            return shapeOffset + localUp * (0.5f * (newScaled - oldScaled));
        }

        private Shape GetTestCapsule(float testHeight, float testRadius)
        {
            if (_testCapsule == null || !Mathf.Approximately(testHeight, _testCapsuleHeight) || !Mathf.Approximately(testRadius, _testCapsuleRadius))
            {
                _testCapsule = CreateCapsule(testHeight, testRadius, 1f);
                _testCapsuleHeight = testHeight;
                _testCapsuleRadius = testRadius;
            }

            return _testCapsule;
        }

        protected override void OnCapsuleChanged()
        {
            Shape shape = CreateCapsule(capsuleHeight, capsuleRadius, 1f);
            _appliedHeight = capsuleHeight;
            _appliedRadius = capsuleRadius;

            // As in Unity, changing the size never fails. CanResizeCapsule checks for room first.
            SetShape(shape, float.MaxValue);

            if (createInnerBody && !innerBodyShape && HasInnerBody)
                VirtualCharacter.SetInnerBodyShape(CreateCapsule(capsuleHeight, capsuleRadius, InnerBodyFraction));
        }

        #endregion

        #region Helpers

        private static float FrameDeltaTime()
        {
            float dt = Time.deltaTime;
            return dt > 1.0e-5f ? dt : Time.fixedDeltaTime;
        }

        private static Vector3 WorldGravity() => Jolt.IsInitialized ? (Vector3)Jolt.PhysicsSystem.Gravity : new Vector3(0f, -9.81f, 0f);

        // World gravity while Up matches it, otherwise its strength along -Up, as in Jolt's CharacterPlanetTest.
        private Vector3 DefaultGravity()
        {
            Vector3 world = WorldGravity();

            float strength = world.magnitude;
            if (strength < 1e-6f)
                return world;

            Vector3 upDir = Up;
            return Vector3.Dot(world, upDir) <= -0.9999f * strength ? world : -upDir * strength;
        }

        private float HitReductionCos() => hitReductionMaxAngle < 0f ? -1f : Mathf.Cos(hitReductionMaxAngle * Mathf.Deg2Rad);

        private void GetFilters(out BroadPhaseLayerFilter bpf, out ObjectLayerFilter olf, out BodyFilter bf, out ShapeFilter sf)
        {
            uint layer = EffectiveObjectLayer;
            if (_broadPhaseFilter == null || _filterLayer != layer)
            {
                _broadPhaseFilter?.Dispose();
                _objectLayerFilter?.Dispose();
                PhysicsSystem system = Jolt.PhysicsSystem;
                _broadPhaseFilter = system.GetDefaultBroadPhaseLayerFilter(layer);
                _objectLayerFilter = system.GetDefaultLayerFilter(layer);
                _filterLayer = layer;
            }

            bpf = _broadPhaseFilter;
            olf = _objectLayerFilter;
            bf = _bodyFilterOverride ?? _bodyFilterFromEvents;
            sf = _shapeFilterOverride;
        }

        private bool IgnoreListShouldCollide(BodyID body) => _ignoredBodies.Count == 0 || !_ignoredBodies.Contains(body.Id);

        #endregion

#if UNITY_EDITOR
        protected override void OnValidate()
        {
            base.OnValidate();
            mass = Mathf.Max(0.001f, mass);
            maxStrength = Mathf.Max(0f, maxStrength);
            stairStepHeight = Mathf.Max(0f, stairStepHeight);
            characterPadding = Mathf.Max(0f, characterPadding);
            minMoveLength = Mathf.Max(0f, minMoveLength);
            stickToFloorDistance = Mathf.Max(0f, stickToFloorDistance);
            predictiveContactDistance = Mathf.Max(0f, predictiveContactDistance);
            minTimeRemaining = Mathf.Max(1.0e-6f, minTimeRemaining);
            collisionTolerance = Mathf.Max(0f, collisionTolerance);
            penetrationRecoverySpeed = Mathf.Clamp01(penetrationRecoverySpeed);
            hitReductionMaxAngle = Mathf.Clamp(hitReductionMaxAngle, -1f, 90f);
            stairStepForward = Mathf.Max(0f, stairStepForward);
            stairStepForwardTest = Mathf.Max(0f, stairStepForwardTest);
            stairStepDownExtra = Mathf.Max(0f, stairStepDownExtra);
            stairAngleForwardContact = Mathf.Clamp(stairAngleForwardContact, 0f, 90f);

            // Live tuning in play mode.
            if (!Application.isPlaying || !IsValid)
                return;

            CharacterVirtual character = VirtualCharacter;
            character.Mass = mass;
            character.MaxStrength = maxStrength;
            character.PenetrationRecoverySpeed = penetrationRecoverySpeed;
            character.MaxNumHits = maxNumHits;
            character.HitReductionCosMaxAngle = HitReductionCos();
            character.EnhancedInternalEdgeRemoval = enhancedInternalEdgeRemoval;
            character.ShapeOffset = shapeOffset;

            if (isActiveAndEnabled)
                CollideWithCharacters = collideWithCharacters;

            if (UsesBuiltInCapsule && (!Mathf.Approximately(_appliedHeight, capsuleHeight) || !Mathf.Approximately(_appliedRadius, capsuleRadius)))
                UnityEditor.EditorApplication.delayCall += () => { if (this && IsValid) OnCapsuleChanged(); };
        }
#endif
    }
}
