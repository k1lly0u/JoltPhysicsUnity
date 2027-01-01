using System;
using UnityEngine;

#if JOLT_DOUBLE_PRECISION
using JoltRVec3 = Unity.Mathematics.double4;
#else
using JoltRVec3 = Unity.Mathematics.float4;
#endif

namespace Jolt.Physics
{
    /// <summary>
    /// Base class for constraints that connect two bodies, set up like Unity's Joint.
    ///
    /// <para><see cref="Body"/> is body 1, the body this constraint belongs to. It defaults to the PhysicsBody on this
    /// GameObject. <see cref="ConnectedBody"/> is body 2 and is optional. Without it the constraint attaches to the
    /// static world.</para>
    ///
    /// <para><see cref="Anchor"/> and <see cref="Axis"/> are in the local space of body 1, so they follow its Transform,
    /// and the anchor includes its scale. <see cref="ConnectedAnchor"/> is in the connected body's local space, or in
    /// world space without one. With <see cref="AutoConfigureConnectedAnchor"/> on, it is computed at creation to match
    /// the anchor's world position.</para>
    ///
    /// <para>The rest pose, where angle and position are zero, is the relative pose of the bodies when the constraint
    /// is first created.</para>
    ///
    /// <para><see cref="BreakForce"/> and <see cref="BreakTorque"/> are checked after every physics step. A broken
    /// constraint raises <see cref="OnBreak"/>, sends <c>OnJointBreak(float)</c> to this GameObject and is then
    /// destroyed. With <see cref="DestroyOnBreak"/> off it is only disabled, and enabling the component again repairs
    /// it.</para>
    ///
    /// <para>If a body is destroyed the native constraint is removed. If a body is re-created, for example because its
    /// shape was rebuilt, the constraint is re-created with it and keeps its rest pose.</para>
    /// </summary>
    [JoltDocs("class_two_body_constraint.html")]
    [JoltSource("Physics/Constraints/TwoBodyConstraint.h")]
    [JoltWraps("TwoBodyConstraint")]
    public abstract class TwoBodyPhysicsConstraint : PhysicsConstraint
    {
        #region Fields

        /// <summary>
        /// Serialized body 1, the body this constraint belongs to. When empty, <see cref="Body"/> uses the
        /// PhysicsBody on this GameObject.
        /// </summary>
        [Header("Bodies")]
        [SerializeField, Tooltip("Body this constraint belongs to, which is body 1. If left empty, the PhysicsBody on this GameObject is used.")]
        protected PhysicsBody body1;

        /// <summary>Serialized body 2, the connected body. Null connects body 1 to the static world.</summary>
        [SerializeField, Tooltip("Body this constraint connects to, which is body 2. If left empty, the constraint connects body 1 to the static world.")]
        protected PhysicsBody body2;

        /// <summary>Serialized value of <see cref="EnableCollision"/>. Off by default.</summary>
        [SerializeField, Tooltip("Let the two connected bodies collide with each other, like Joint.enableCollision. When off, which is the default, they pass through each other while the constraint is active. Has no effect on a body with a collision group of its own.")]
        protected bool enableCollision;

        /// <summary>Serialized value of <see cref="Anchor"/>, in body 1's local space with scale included.</summary>
        [Header("Anchor")]
        [SerializeField, Tooltip("Anchor point in body 1's local space with scale included, like Joint.anchor.")]
        protected Vector3 anchor;

        /// <summary>
        /// Serialized value of <see cref="Axis"/>, the hinge, slide or twist axis in body 1's local space. Defaults to
        /// the X axis.
        /// </summary>
        [SerializeField, Tooltip("Primary axis in body 1's local space. This is the hinge, slide or twist axis and the X axis of the frame.")]
        protected Vector3 axis = Vector3.right;

        /// <summary>
        /// Serialized value of <see cref="SecondaryAxis"/>, the reference for angles in body 1's local space. Defaults
        /// to the Y axis.
        /// </summary>
        [SerializeField, Tooltip("Secondary axis in body 1's local space. This is the Y axis of the frame and the reference for angles. It is made perpendicular to the primary axis.")]
        protected Vector3 secondaryAxis = Vector3.up;

        /// <summary>Serialized value of <see cref="AutoConfigureConnectedAnchor"/>. On by default.</summary>
        [SerializeField, Tooltip("Compute the connected anchor when the constraint is created so it matches the anchor's world position.")]
        protected bool autoConfigureConnectedAnchor = true;

        /// <summary>
        /// Serialized value of <see cref="ConnectedAnchor"/>, in the connected body's local space with scale included,
        /// or in world space without a connected body.
        /// </summary>
        [SerializeField, DisableIf(nameof(autoConfigureConnectedAnchor)), Tooltip("Anchor point in the connected body's local space with scale included, or in world space when there is no connected body.")]
        protected Vector3 connectedAnchor;

        /// <summary>Serialized value of <see cref="BreakForce"/> in newtons. Infinity by default.</summary>
        [Header("Break")]
        [SerializeField, Min(0f), Tooltip("Force (N) that breaks the constraint. Infinity makes it unbreakable.")]
        protected float breakForce = float.PositiveInfinity;

        /// <summary>Serialized value of <see cref="BreakTorque"/> in newton metres. Infinity by default.</summary>
        [SerializeField, Min(0f), Tooltip("Torque (N m) that breaks the constraint. Infinity makes it unbreakable.")]
        protected float breakTorque = float.PositiveInfinity;

        /// <summary>Serialized value of <see cref="DestroyOnBreak"/>. On by default.</summary>
        [SerializeField, Tooltip("Destroy this component when the constraint breaks, like Unity joints do. When off, the component is only disabled. Enable it again to repair the constraint.")]
        protected bool destroyOnBreak = true;

        #endregion

        #region State

        private BodyID _createdBody1 = BodyID.Invalid();
        private BodyID _createdBody2 = BodyID.Invalid();
        private bool _createdWithBody2;

        // Rotation of body 1 relative to body 2 at first creation. It keeps the rest pose when the constraint is re-created.
        private Quaternion _restRelativeRotation = Quaternion.identity;
        private bool _hasRestPose;
        private bool _connectedAnchorStale;

        private bool _isBroken;

        // Pair kept from colliding through JointCollisionFilter while enableCollision is off.
        private BodyID _ignoredBody1 = BodyID.Invalid();
        private BodyID _ignoredBody2 = BodyID.Invalid();
        private int _ignoredEpoch;
        private bool _pairIgnored;
        private bool _warnedCollisionGroup;

        private PhysicsBody _subscribedBody1;
        private PhysicsBody _subscribedBody2;

        #endregion

        #region Events

        /// <summary>
        /// Raised on the main thread when <see cref="BreakForce"/> or <see cref="BreakTorque"/> is exceeded, with the
        /// force (N) or torque (N m) that broke it. The constraint is already disabled.
        /// </summary>
        public event Action<TwoBodyPhysicsConstraint, float> OnBreak;

        #endregion

        #region Properties

        /// <summary>Body this constraint belongs to, which is body 1. Changing it at runtime re-creates the constraint.</summary>
        public PhysicsBody Body
        {
            get => body1 ? body1 : body1 = GetComponent<PhysicsBody>();
            set
            {
                body1 = value;
                ResetRestPoseAndRecreate();
            }
        }

        /// <summary>Body this constraint connects to, which is body 2, or null for the static world. Changing it at runtime re-creates the constraint.</summary>
        public PhysicsBody ConnectedBody
        {
            get => body2;
            set
            {
                body2 = value;
                ResetRestPoseAndRecreate();
            }
        }

        /// <summary>Anchor in body 1's local space. Changing it at runtime re-creates the constraint.</summary>
        public Vector3 Anchor
        {
            get => anchor;
            set
            {
                anchor = value;
                _connectedAnchorStale = true;
                RecreateIfCreated();
            }
        }

        /// <summary>Primary axis in body 1's local space. Changing it at runtime re-creates the constraint.</summary>
        public Vector3 Axis
        {
            get => axis;
            set
            {
                axis = value;
                RecreateIfCreated();
            }
        }

        /// <summary>Secondary axis in body 1's local space. Changing it at runtime re-creates the constraint.</summary>
        public Vector3 SecondaryAxis
        {
            get => secondaryAxis;
            set
            {
                secondaryAxis = value;
                RecreateIfCreated();
            }
        }

        /// <summary>
        /// Whether the two bodies collide with each other, like <c>Joint.enableCollision</c>. When off, which is the
        /// default, they do not collide while the constraint is active. Takes effect at once.
        /// </summary>
        public bool EnableCollision
        {
            get => enableCollision;
            set
            {
                enableCollision = value;
                RefreshNativeEnabled();
            }
        }

        /// <summary>
        /// Whether the connected anchor is computed at creation to match the anchor's world position, like
        /// Joint.autoConfigureConnectedAnchor. Always false for types whose anchors are apart by design, such as
        /// distance and pulley constraints. Changing it takes effect the next time the constraint is created.
        /// </summary>
        public bool AutoConfigureConnectedAnchor
        {
            get => autoConfigureConnectedAnchor && SupportsAutoConfigure;
            set => autoConfigureConnectedAnchor = value;
        }

        /// <summary>
        /// Anchor in the connected body's local space, or in world space without a connected body. Setting it turns
        /// <see cref="AutoConfigureConnectedAnchor"/> off and re-creates a running constraint.
        /// </summary>
        public Vector3 ConnectedAnchor
        {
            get => connectedAnchor;
            set
            {
                connectedAnchor = value;
                autoConfigureConnectedAnchor = false;
                RecreateIfCreated();
            }
        }

        /// <summary>
        /// Force in newtons that breaks the constraint, checked after every physics step. Infinity makes it
        /// unbreakable. Negative values become 0. Like Joint.breakForce.
        /// </summary>
        public float BreakForce
        {
            get => breakForce;
            set => breakForce = Mathf.Max(0f, value);
        }

        /// <summary>
        /// Torque in newton metres that breaks the constraint, checked after every physics step. Infinity makes it
        /// unbreakable. Negative values become 0. Like Joint.breakTorque.
        /// </summary>
        public float BreakTorque
        {
            get => breakTorque;
            set => breakTorque = Mathf.Max(0f, value);
        }

        /// <summary>
        /// Whether the component is destroyed when the constraint breaks, as Unity joints are. When off it is only
        /// disabled, and enabling it again repairs the constraint.
        /// </summary>
        public bool DestroyOnBreak
        {
            get => destroyOnBreak;
            set => destroyOnBreak = value;
        }

        /// <summary>True after the constraint broke, until the component is enabled again.</summary>
        public bool IsBroken => _isBroken;

        /// <summary>Force (N) the constraint applied in the last physics step, as used for <see cref="BreakForce"/>.</summary>
        public float CurrentForce
        {
            get
            {
                if (!IsValid) return 0f;

                GetLastStepImpulses(out float linear, out _);
                return linear / SubStepDeltaTime;
            }
        }

        /// <summary>Torque (N m) the constraint applied in the last physics step, as used for <see cref="BreakTorque"/>.</summary>
        public float CurrentTorque
        {
            get
            {
                if (!IsValid) return 0f;

                GetLastStepImpulses(out _, out float angular);
                return angular / SubStepDeltaTime;
            }
        }

        /// <summary>World position of <see cref="Anchor"/>, taken from body 1's Transform.</summary>
        public Vector3 WorldAnchor
        {
            get
            {
                PhysicsBody b1 = Body;
                return b1 ? b1.transform.TransformPoint(anchor) : transform.TransformPoint(anchor);
            }
        }

        /// <summary>
        /// World position of <see cref="ConnectedAnchor"/>. Before creation with auto-configure on, this is
        /// <see cref="WorldAnchor"/>, which is what creation will compute.
        /// </summary>
        public Vector3 WorldConnectedAnchor
        {
            get
            {
                if (AutoConfigureConnectedAnchor && (!_hasRestPose || _connectedAnchorStale))
                    return WorldAnchor;

                return body2 ? body2.transform.TransformPoint(connectedAnchor) : connectedAnchor;
            }
        }

        /// <summary>Unit length world direction of <see cref="Axis"/>.</summary>
        public Vector3 WorldAxis => BodyRotation() * PrimaryAxisLocal;

        /// <summary>Unit length world direction of <see cref="SecondaryAxis"/>, made perpendicular to <see cref="WorldAxis"/>.</summary>
        public Vector3 WorldSecondaryAxis => BodyRotation() * SecondaryAxisLocal;

        /// <summary>
        /// World positions of the attachment points on <see cref="Body"/> and <see cref="ConnectedBody"/> as the running
        /// constraint sees them, taken from the native frames and body poses. Before creation these are
        /// <see cref="WorldAnchor"/> and <see cref="WorldConnectedAnchor"/>.
        /// </summary>
        public void GetWorldAttachmentPoints(out Vector3 point1, out Vector3 point2)
        {
            if (NativeAs<TwoBodyConstraint>() is not { } c)
            {
                point1 = WorldAnchor;
                point2 = WorldConnectedAnchor;
                return;
            }

            Vector3 jolt1 = CenterOfMassToWorld(JoltBody1, c.GetConstraintToBody1Matrix().c3.xyz);
            Vector3 jolt2 = CenterOfMassToWorld(JoltBody2, c.GetConstraintToBody2Matrix().c3.xyz);
            point1 = OwnBodyIsJoltBody2 ? jolt2 : jolt1;
            point2 = OwnBodyIsJoltBody2 ? jolt1 : jolt2;
        }

        private static Vector3 CenterOfMassToWorld(PhysicsBody body, Vector3 local)
        {
            if (!body || !body.IsValid)
                return local;

            BodyInterface bodies = Jolt.PhysicsSystem.BodyInterface;
            JoltRVec3 com = bodies.GetCenterOfMassPosition(body.BodyID);
            Quaternion rotation = bodies.GetRotation(body.BodyID);
            return new Vector3((float)com.x, (float)com.y, (float)com.z) + rotation * local;
        }

        /// <summary>Primary axis in body 1's local space, normalized. Falls back to X when zero.</summary>
        protected Vector3 PrimaryAxisLocal => axis.sqrMagnitude > 1e-12f ? axis.normalized : Vector3.right;

        /// <summary>Secondary axis in body 1's local space, perpendicular to the primary axis.</summary>
        protected Vector3 SecondaryAxisLocal => Perpendicular(PrimaryAxisLocal, secondaryAxis);

        /// <summary>
        /// Whether this type uses <see cref="AutoConfigureConnectedAnchor"/>, which makes the anchors coincide at
        /// creation. Types whose anchors are apart by design, such as distance and pulley, return false.
        /// </summary>
        protected virtual bool SupportsAutoConfigure => true;

        /// <summary>Length of one collision sub-step, which is what the solver's impulses are accumulated over.</summary>
        protected static float SubStepDeltaTime
        {
            get
            {
                int steps = Mathf.Max(1, Jolt.Configuration ? Jolt.Configuration.CollisionSteps : 1);
                return Mathf.Max(1e-6f, Time.fixedDeltaTime / steps);
            }
        }

        #endregion

        #region Unity Lifecycle

        /// <summary>
        /// Called by Unity when the component is added or reset. Fills in body 1 with the PhysicsBody on this
        /// GameObject. Overrides should call base.Reset to keep that.
        /// </summary>
        protected virtual void Reset()
        {
            body1 = GetComponent<PhysicsBody>();
        }

        protected override void OnValidate()
        {
            breakForce = Mathf.Max(0f, breakForce);
            breakTorque = Mathf.Max(0f, breakTorque);

            // Show the value creation will compute.
            if (!Application.isPlaying && AutoConfigureConnectedAnchor)
                connectedAnchor = ConnectedAnchorFor(WorldAnchor);

            base.OnValidate();

            // Enable Collision toggled in the Inspector in play mode.
            if (Application.isPlaying && IsValid && Jolt.IsInitialized)
                RefreshNativeEnabled();
        }

        #endregion

        #region Creation

        protected override CreateReadiness GetCreateReadiness(out string error)
        {
            error = null;

            PhysicsBody b1 = Body;
            if (!b1)
            {
                error = "no PhysicsBody is assigned to Body and none was found on this GameObject.";
                return CreateReadiness.Invalid;
            }

            if (!b1.IsValid)
                return CreateReadiness.Waiting;

            // Assigned but destroyed. Never fall back to the static world. Like a Unity joint whose connected
            // body is gone, the constraint just stays down without an error.
            if (!ReferenceEquals(body2, null) && !body2)
                return CreateReadiness.Invalid;

            if (body2 && !body2.IsValid)
                return CreateReadiness.Waiting;

            if (body2 == b1)
            {
                error = "Body and Connected Body are the same body.";
                return CreateReadiness.Invalid;
            }

            return CreateReadiness.Ready;
        }

        protected override bool CanCreateNow() => !_isBroken;

        /// <summary>Delegate used by <see cref="CreateTwoBodyConstraint"/>.</summary>
        protected delegate Constraint TwoBodyConstraintFactory(Body body1, Body body2);

        /// <summary>
        /// Opens write locks on the bodies, using the static world when there is no connected body, and hands transient
        /// <see cref="global::Jolt.Physics.Body"/> views to <paramref name="factory"/> in Jolt's order of body 1 then body 2.
        /// See <see cref="OwnBodyIsJoltBody2"/>. The views are only valid during the call.
        /// </summary>
        protected Constraint CreateTwoBodyConstraint(TwoBodyConstraintFactory factory)
        {
            BodyID ownID = Body.BodyID;
            BodyLockInterface lockInterface = Jolt.PhysicsSystem.GetBodyLockInterface();

            using BodyLockWrite ownLock = BodyLockWrite.Create(lockInterface, ownID);
            if (!ownLock.Succeeded())
                throw new InvalidOperationException("the body could not be locked (it was removed or destroyed).");

            Constraint constraint;
            if (!body2)
            {
                constraint = OwnBodyIsJoltBody2
                    ? factory(global::Jolt.Physics.Body.sFixedToWorld(), ownLock.GetBody())
                    : factory(ownLock.GetBody(), global::Jolt.Physics.Body.sFixedToWorld());

                RememberBodies(ownID, BodyID.Invalid(), false);
                return constraint;
            }

            BodyID connectedID = body2.BodyID;

            using BodyLockWrite connectedLock = BodyLockWrite.Create(lockInterface, connectedID);
            if (!connectedLock.Succeeded())
                throw new InvalidOperationException("the connected body could not be locked (it was removed or destroyed).");

            constraint = OwnBodyIsJoltBody2
                ? factory(connectedLock.GetBody(), ownLock.GetBody())
                : factory(ownLock.GetBody(), connectedLock.GetBody());

            RememberBodies(ownID, connectedID, true);
            return constraint;
        }

        private void RememberBodies(BodyID id1, BodyID id2, bool withBody2)
        {
            _createdBody1 = id1;
            _createdBody2 = id2;
            _createdWithBody2 = withBody2;

            UnsubscribeBodies();
            _subscribedBody1 = Body;
            _subscribedBody2 = withBody2 ? body2 : null;

            if (_subscribedBody1)
            {
                _subscribedBody1.AddedToWorld += OnBodyWorldChanged;
                _subscribedBody1.RemovedFromWorld += OnBodyWorldChanged;
            }

            if (_subscribedBody2)
            {
                _subscribedBody2.AddedToWorld += OnBodyWorldChanged;
                _subscribedBody2.RemovedFromWorld += OnBodyWorldChanged;
            }
        }

        private void UnsubscribeBodies()
        {
            if (!ReferenceEquals(_subscribedBody1, null))
            {
                _subscribedBody1.AddedToWorld -= OnBodyWorldChanged;
                _subscribedBody1.RemovedFromWorld -= OnBodyWorldChanged;
            }

            if (!ReferenceEquals(_subscribedBody2, null))
            {
                _subscribedBody2.AddedToWorld -= OnBodyWorldChanged;
                _subscribedBody2.RemovedFromWorld -= OnBodyWorldChanged;
            }

            _subscribedBody1 = null;
            _subscribedBody2 = null;
        }

        // A body left or rejoined the world because it was disabled, enabled or destroyed. Never solve against a body
        // that is not in it.
        private void OnBodyWorldChanged(PhysicsBody body) => RefreshNativeEnabled();

        /// <summary>True while both bodies are in the world. Body 2 may be the static world.</summary>
        public bool BodiesInWorld
        {
            get
            {
                PhysicsBody b1 = Body;
                return b1 && b1.IsInWorld && (!body2 || body2.IsInWorld);
            }
        }

        /// <summary>
        /// Sets the native enabled state. It is on only while the component is enabled, the constraint is not broken
        /// and both bodies are in the world.
        /// </summary>
        protected void RefreshNativeEnabled()
        {
            if (!IsValid || !Jolt.IsInitialized)
                return;

            bool componentOn = this && enabled && gameObject.activeInHierarchy;
            bool on = componentOn && !_isBroken && BodiesInWorld;
            NativeObject.Enabled = on;
            UpdateIgnoredPair(on && !enableCollision && _createdWithBody2);
        }

        // Keeps the two bodies from colliding through JointCollisionFilter while `ignore` is true.
        private void UpdateIgnoredPair(bool ignore)
        {
            if (ignore && _pairIgnored && _ignoredEpoch == JointCollisionFilter.Epoch
                && _ignoredBody1.Id == _createdBody1.Id && _ignoredBody2.Id == _createdBody2.Id)
                return;

            if (_pairIgnored)
            {
                JointCollisionFilter.Release(_ignoredBody1, _ignoredBody2, _ignoredEpoch);
                _pairIgnored = false;
            }

            if (!ignore || !Jolt.IsInitialized)
                return;

            if (JointCollisionFilter.Ignore(_createdBody1, _createdBody2))
            {
                _pairIgnored = true;
                _ignoredBody1 = _createdBody1;
                _ignoredBody2 = _createdBody2;
                _ignoredEpoch = JointCollisionFilter.Epoch;
            }
            else if (!_warnedCollisionGroup)
            {
                _warnedCollisionGroup = true;
                Debug.LogWarning($"[Jolt] {GetType().Name} on '{name}': a connected body has a collision group of its own, " +
                                 "so the two bodies still collide although Enable Collision is off.", this);
            }
        }

        /// <summary>
        /// World space frames for creation, with positions in metres and unit axes. The fields ending in 1 and 2 are
        /// Jolt's body 1 and body 2, see <see cref="OwnBodyIsJoltBody2"/>. They are ready to copy into Point1, Point2
        /// and the axes of the settings.
        /// </summary>
        protected struct WorldFrame
        {
            /// <summary>Attachment point on Jolt's body 1, in world space.</summary>
            public Vector3 Point1;

            /// <summary>Primary axis of Jolt's body 1, in world space.</summary>
            public Vector3 AxisX1;

            /// <summary>Secondary axis of Jolt's body 1, in world space and perpendicular to <see cref="AxisX1"/>.</summary>
            public Vector3 AxisY1;

            /// <summary>Attachment point on Jolt's body 2, in world space.</summary>
            public Vector3 Point2;

            /// <summary>Primary axis of Jolt's body 2, in world space.</summary>
            public Vector3 AxisX2;

            /// <summary>Secondary axis of Jolt's body 2, in world space and perpendicular to <see cref="AxisX2"/>.</summary>
            public Vector3 AxisY2;
        }

        /// <summary>
        /// Computes the world space frames for creation from the native body poses. Body 1's frame comes from
        /// <see cref="Anchor"/>, <see cref="Axis"/> and <see cref="SecondaryAxis"/>. Body 2's frame comes from
        /// <see cref="ConnectedAnchor"/> and the rest pose. Auto-configures the connected anchor on first creation.
        /// </summary>
        protected WorldFrame ComputeWorldFrame()
        {
            PhysicsBody b1 = Body;
            GetBodyPose(b1, out Vector3 position1, out Quaternion rotation1);
            GetBodyPose(body2, out Vector3 position2, out Quaternion rotation2);

            Vector3 point1 = position1 + rotation1 * Vector3.Scale(b1.transform.lossyScale, anchor);

            if (AutoConfigureConnectedAnchor && (!_hasRestPose || _connectedAnchorStale))
                connectedAnchor = ConnectedAnchorFor(point1, position2, rotation2);

            _connectedAnchorStale = false;

            if (!_hasRestPose)
            {
                _restRelativeRotation = Quaternion.Inverse(rotation2) * rotation1;
                _hasRestPose = true;
            }

            Vector3 point2 = body2
                ? position2 + rotation2 * Vector3.Scale(body2.transform.lossyScale, connectedAnchor)
                : connectedAnchor;

            // The connected body's frame follows the own body's frame as it was in the rest pose.
            Quaternion frame2 = rotation2 * _restRelativeRotation;
            Vector3 x = PrimaryAxisLocal;
            Vector3 y = SecondaryAxisLocal;

            WorldFrame own = new WorldFrame { Point1 = point1, AxisX1 = rotation1 * x, AxisY1 = rotation1 * y };
            WorldFrame connected = new WorldFrame { Point1 = point2, AxisX1 = frame2 * x, AxisY1 = frame2 * y };
            WorldFrame first = OwnBodyIsJoltBody2 ? connected : own;
            WorldFrame second = OwnBodyIsJoltBody2 ? own : connected;

            return new WorldFrame
            {
                Point1 = first.Point1,
                AxisX1 = first.AxisX1,
                AxisY1 = first.AxisY1,
                Point2 = second.Point1,
                AxisX2 = second.AxisX1,
                AxisY2 = second.AxisY1,
            };
        }

        /// <summary>
        /// True by default. The native constraint then gets the connected body, or the world, as Jolt's body 1 and
        /// <see cref="Body"/> as Jolt's body 2. Jolt measures body 2 relative to body 1, so angles, positions, limits
        /// and motor targets then follow Unity's joints. They measure the own body relative to the connected body,
        /// positive as in <c>Quaternion.AngleAxis(+angle, axis)</c>. Types whose two sides are not interchangeable
        /// keep the own body as Jolt's body 1.
        /// </summary>
        protected virtual bool OwnBodyIsJoltBody2 => true;

        /// <summary>The component's bodies that are Jolt's body 1 and body 2 of the native constraint. Null stands for the world.</summary>
        protected PhysicsBody JoltBody1 => OwnBodyIsJoltBody2 ? body2 : Body;

        /// <summary>The component's body that is Jolt's body 2 of the native constraint. Null stands for the world.</summary>
        protected PhysicsBody JoltBody2 => OwnBodyIsJoltBody2 ? Body : body2;

        /// <summary>Native body position and rotation, or identity for a null body, which stands for the static world.</summary>
        protected static void GetBodyPose(PhysicsBody body, out Vector3 position, out Quaternion rotation)
        {
            if (!body || !body.IsValid || !Jolt.IsInitialized)
            {
                position = body ? body.transform.position : Vector3.zero;
                rotation = body ? body.transform.rotation : Quaternion.identity;
                return;
            }

            BodyInterface bodies = Jolt.PhysicsSystem.BodyInterface;
            JoltRVec3 p = bodies.GetPosition(body.BodyID);
            position = new Vector3((float)p.x, (float)p.y, (float)p.z);
            rotation = bodies.GetRotation(body.BodyID);
        }

        private Vector3 ConnectedAnchorFor(Vector3 worldPoint)
        {
            GetBodyPose(body2, out Vector3 position2, out Quaternion rotation2);
            return ConnectedAnchorFor(worldPoint, position2, rotation2);
        }

        private Vector3 ConnectedAnchorFor(Vector3 worldPoint, Vector3 position2, Quaternion rotation2)
        {
            if (!body2)
                return worldPoint;

            Vector3 local = Quaternion.Inverse(rotation2) * (worldPoint - position2);
            Vector3 scale = body2.transform.lossyScale;
            return new Vector3(SafeDivide(local.x, scale.x), SafeDivide(local.y, scale.y), SafeDivide(local.z, scale.z));
        }

        private static float SafeDivide(float value, float divisor) => Mathf.Abs(divisor) > 1e-12f ? value / divisor : 0f;

        private Quaternion BodyRotation()
        {
            PhysicsBody b1 = Body;
            return b1 ? b1.transform.rotation : transform.rotation;
        }

        /// <summary>Returns <paramref name="candidate"/> made perpendicular to <paramref name="primary"/>. Both are unit length.</summary>
        protected static Vector3 Perpendicular(Vector3 primary, Vector3 candidate)
        {
            Vector3 y = candidate - Vector3.Dot(candidate, primary) * primary;
            if (y.sqrMagnitude < 1e-8f)
            {
                Vector3 fallback = Mathf.Abs(primary.y) < 0.9f ? Vector3.up : Vector3.forward;
                y = fallback - Vector3.Dot(fallback, primary) * primary;
            }

            return y.normalized;
        }

        /// <summary>Converts a Unity vector to Jolt's RVec3, which is double in double precision builds.</summary>
        protected static JoltRVec3 ToRVec3(Vector3 v) => new JoltRVec3(v.x, v.y, v.z, 0);

        private void RecreateIfCreated()
        {
            if (IsValid)
                RecreateConstraint();
        }

        private void ResetRestPoseAndRecreate()
        {
            _hasRestPose = false;
            RecreateIfCreated();
        }

        /// <summary>
        /// Destroys and re-creates the native constraint from the current settings, keeping the rest pose.
        /// Also repairs a broken constraint.
        /// </summary>
        public override void RecreateConstraint()
        {
            _isBroken = false;
            base.RecreateConstraint();
        }

        /// <summary>
        /// Same as <see cref="RecreateConstraint()"/>. With <paramref name="resetRestPose"/> the current relative pose
        /// of the bodies becomes the rest pose, and an auto-configured connected anchor is computed again.
        /// </summary>
        public void RecreateConstraint(bool resetRestPose)
        {
            if (resetRestPose)
                _hasRestPose = false;

            RecreateConstraint();
        }

        #endregion

        #region Physics Step

        protected override bool NeedsPhysicsStepCallbacks => true;

        protected override void OnPrePhysicsStep()
        {
            // A destroyed or re-created body leaves Jolt with a dangling body pointer, so drop the constraint
            // before the step. The tick re-creates it once the bodies are valid again.
            PhysicsBody b1 = Body;
            bool body1Ok = b1 && b1.BodyID.Id == _createdBody1.Id;
            bool body2Ok = _createdWithBody2 ? body2 && body2.BodyID.Id == _createdBody2.Id : !body2;

            if (!body1Ok || !body2Ok)
                DestroyNative();
        }

        protected override void OnPostPhysicsStep(float deltaTime)
        {
            if (float.IsPositiveInfinity(breakForce) && float.IsPositiveInfinity(breakTorque))
                return;

            if (!isActiveAndEnabled || _isBroken || !NativeObject.IsActive())
                return;

            GetLastStepImpulses(out float linear, out float angular);
            float dt = SubStepDeltaTime;
            float force = linear / dt;
            float torque = angular / dt;

            if (force > breakForce)
                Break(force);
            else if (torque > breakTorque)
                Break(torque);
        }

        /// <summary>
        /// Magnitudes of the linear (N s) and angular (N m s) impulses the constraint applied in the last collision
        /// sub-step, from Jolt's total lambdas. Motor and friction impulses are not included.
        /// </summary>
        protected abstract void GetLastStepImpulses(out float linear, out float angular);

        /// <summary>Breaks the constraint now, as if <see cref="BreakForce"/> had been exceeded by <paramref name="appliedForce"/>.</summary>
        public void Break(float appliedForce = 0f)
        {
            if (_isBroken)
                return;

            _isBroken = true;
            if (IsValid)
                NativeObject.Enabled = false;

            UpdateIgnoredPair(false);

            try { OnBreak?.Invoke(this, appliedForce); }
            catch (Exception ex) { Debug.LogException(ex, this); }

            // Same message and signature as Unity's joints, so ported scripts keep working.
            SendMessage("OnJointBreak", appliedForce, SendMessageOptions.DontRequireReceiver);

            if (destroyOnBreak)
                Destroy(this);
            else
                enabled = false;
        }

        protected override void NativeEnable()
        {
            _isBroken = false;
            RefreshNativeEnabled();
        }

        protected override void OnConstraintCreated()
        {
            base.OnConstraintCreated();
            RefreshNativeEnabled();
        }

        protected override void NativeDisable()
        {
            base.NativeDisable();
            UpdateIgnoredPair(false);
        }

        protected override void NativeDestroy()
        {
            UpdateIgnoredPair(false);
            UnsubscribeBodies();
            base.NativeDestroy();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            UnsubscribeBodies();
        }

        #endregion

        #region Helpers for subclasses

        /// <summary>Length of the vector (a, b, c). Used to combine impulse components into one magnitude.</summary>
        protected static float Length(float a, float b, float c) => Mathf.Sqrt(a * a + b * b + c * c);

        #endregion
    }
}
