using System;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Serialization;

#if JOLT_DOUBLE_PRECISION
using JoltRVec3 = Unity.Mathematics.double4;
#else
using JoltRVec3 = Unity.Mathematics.float4;
#endif

namespace Jolt.Physics
{
    /// <summary>
    /// One body of a Jolt ragdoll. It sits on a child GameObject of a <see cref="PhysicsRagdoll"/> root and holds the
    /// per part settings, such as shape, layer, mass, motion type and friction, plus the swing twist joint that links
    /// this part to its parent in the skeleton. The parent ragdoll creates the native body in its <c>NativeCreate</c>
    /// call. This component is a configuration record plus a runtime view onto the body addressed by
    /// <see cref="BodyID"/>.
    ///
    /// <para>
    /// Parent and child links come straight from the Unity hierarchy. The parent of a part in the skeleton is the
    /// closest ancestor GameObject that also has a <see cref="PhysicsRagdollPart"/>. GameObjects in between that are not
    /// parts, such as visuals and locators, are skipped and do not break the chain. Every part in the hierarchy belongs
    /// to the same ragdoll, which has exactly one root, the part on the GameObject of the <see cref="PhysicsRagdoll"/>
    /// itself. A part with no part ancestor in the hierarchy is attached to that root instead of starting a separate
    /// sub tree. Branching needs nothing extra. A hand with five fingers just has each proximal phalanx as a child of
    /// the hand's part.
    /// </para>
    ///
    /// <para>
    /// The joint is always anchored at the pivot of this part, its <c>transform.position</c>. The twist and plane axes
    /// are authored in the local space of this part, so they rotate with the bone and stay correct after the hierarchy
    /// is edited. Pick a <see cref="JointPreset"/> for common joint types such as BallSocket, Hinge, Universal and
    /// Fixed, or set it to <see cref="JointPreset.Custom"/> to author explicit swing and twist limits.
    /// </para>
    ///
    /// <para>
    /// After the ragdoll is created the part exposes the Body API through helper methods that go through
    /// <see cref="PhysicsSystem.BodyInterface"/>. Settings the C wrapper does not expose at part creation time
    /// are applied after creation with a single body lock.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(40)]
    [AddComponentMenu("Jolt/Ragdoll/Ragdoll Part")]
    [JoltDocs("class_ragdoll_settings.html")]
    [JoltSource("Physics/Ragdoll/Ragdoll.h")]
    [JoltWraps("RagdollSettings::Part")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "PhysicsRagdollPart.html")]
    public class PhysicsRagdollPart : MonoBehaviour, IBodyTransformSync
    {
        #region Fields

        [Header("Shape")]
        [SerializeField, Tooltip("Collision shape used by this part. If left empty the component looks for a PhysicsShape on the same GameObject.")]
        private PhysicsShape physicsShape;

        [Header("General")]
        [SerializeField, Tooltip("Object layer used for broad phase and collision filtering. Layer 0 means the configuration's default moving layer.")]
        [ObjectLayer]
        private uint objectLayer;

        [SerializeField, Tooltip("Initial motion type of the part. Typically Dynamic for ragdoll bones. Set Kinematic for pinned roots.")]
        private MotionType motionType = MotionType.Dynamic;

        [SerializeField, Min(0f), Tooltip("Body mass in kilograms. 0 means use the shape's automatically calculated mass.")]
        private float mass;

        [SerializeField, Tooltip("Whether this body can sleep when at rest.")]
        private bool allowSleeping = true;

        [SerializeField, Tooltip("User-defined 64-bit value carried by the body for game-side bookkeeping.")]
        private ulong userData;

        [Header("Material / Contacts")]
        [SerializeField, Tooltip("Coefficient of friction. Applied via BodyInterface after the ragdoll is created.")]
        private float friction = 0.2f;

        [SerializeField, Tooltip("Coefficient of restitution, or bounciness. Applied post-creation.")]
        private float restitution;

        [Header("Motion")]
        [SerializeField, Tooltip("Scales how strongly gravity affects this part. Applied post-creation.")]
        private float gravityFactor = 1.0f;

        [SerializeField, Tooltip("Motion quality. Discrete is standard and LinearCast uses continuous collision detection. Applied post-creation.")]
        private MotionQuality motionQuality = MotionQuality.Discrete;

        [Header("Simulation")]
        [SerializeField, Tooltip("Treat this body as a sensor or trigger that generates contacts but no impulse. Applied post-creation.")]
        private bool isSensor;

        [SerializeField, Tooltip("Enable manifold reduction. Applied post-creation.")]
        private bool useManifoldReduction = true;

        [SerializeField, Tooltip("Enable enhanced internal edge removal. Applied post-creation.")]
        private bool enhancedInternalEdgeRemoval;

        [SerializeField, Tooltip("Enable gyroscopic force for accurate angular response. Applied post-creation.")]
        private bool applyGyroscopicForce;

        [Header("Parent Joint")]
        [SerializeField, Tooltip("Joint type linking this part to its parent. Ignored for root parts. Presets fill in sensible swing and twist limits. Pick Custom to author them explicitly.")]
        private JointPreset jointType = JointPreset.Custom;

        [SerializeField, FormerlySerializedAs("parentConstraint"), Tooltip("Swing twist joint configuration. When Joint Type is a preset, only the twist and plane axes and the friction torque are used, and the swing and twist angles come from the preset. When Joint Type is Custom, every field is used.")]
        private SwingTwistConfig parentJoint = SwingTwistConfig.Default;

        [Header("Motor")]
        [SerializeField, Min(0f), Tooltip("Scales the ragdoll's motor torque for the joint to the parent. Use more than 1 for heavy limbs such as thighs and spine, and less than 1 for light ones.")]
        private float motorStrength = 1f;

        private PhysicsRagdoll _ragdoll;
        private int _partIndex = -1;
        private BodyID _bodyID = BodyID.Invalid();
        private bool _registeredForSync;

        #endregion

        #region Properties

        /// <summary>The parent ragdoll that owns this part. Resolved automatically from the Unity hierarchy.</summary>
        public PhysicsRagdoll Ragdoll => _ragdoll ? _ragdoll : (_ragdoll = GetComponentInParent<PhysicsRagdoll>());

        /// <summary>Index of this part in the parent ragdoll's part array, starting at 0. -1 if the ragdoll hasn't been created yet.</summary>
        public int PartIndex => _partIndex;

        /// <summary>BodyID assigned to this part after the ragdoll is created. <see cref="BodyID.IsInvalid"/> is true if not yet assigned.</summary>
        public BodyID BodyID => _bodyID;

        /// <summary>True once the parent ragdoll has been created and this part has a valid body.</summary>
        public bool HasBody => !BodyID.IsInvalid(_bodyID);

        /// <summary>The collision shape of this part. When none is assigned it picks the outermost PhysicsShape on this GameObject, so a decorator wins over the shape it wraps.</summary>
        public PhysicsShape ShapeComponent
        {
            get
            {
                // The outermost shape, so a RotatedTranslated decorator wins over the capsule it wraps.
                if (!physicsShape)
                    physicsShape = PhysicsShape.GetOutermostShape(gameObject);

                return physicsShape;
            }
        }

        /// <summary>The motion type the part is created with, or the last one set with <see cref="SetMotionType"/>.</summary>
        public MotionType MotionType => motionType;
        /// <summary>The object layer the body is created with, as a Jolt <c>ObjectLayer</c>. Same value as <see cref="EffectiveObjectLayer"/>.</summary>
        public ObjectLayer ObjectLayer => EffectiveObjectLayer;

        /// <summary>The layer the body is created with. This is the chosen one, or the default moving layer when 0 is chosen.</summary>
        public uint EffectiveObjectLayer
        {
            get
            {
                if (objectLayer != 0)
                    return objectLayer;

                Configuration.JoltConfiguration config = Jolt.Configuration;
                return config ? config.DefaultMovingLayer : 1u;
            }
        }
        /// <summary>Mass of the part in kg. 0 means Jolt calculates it from the shape and its density.</summary>
        public float Mass => mass;
        /// <summary>The joint preset that links this part to its parent. Ignored on the root part.</summary>
        public JointPreset JointType => jointType;
        /// <summary>The swing twist joint settings that link this part to its parent, as authored in the Inspector.</summary>
        public ref readonly SwingTwistConfig ParentJoint => ref parentJoint;

        /// <summary>Multiplier on the ragdoll's motor torque for this part's joint. Applies live.</summary>
        public float MotorStrength
        {
            get => motorStrength;
            set
            {
                motorStrength = Mathf.Max(0f, value);
                if (HasBody && _ragdoll)
                    _ragdoll.ApplyMotorSettings(_partIndex);
            }
        }

        // Shorthand for the system's locking body interface.
        private static BodyInterface BI => Jolt.PhysicsSystem.BodyInterface;

        #endregion

        #region Unity Lifecycle

#if UNITY_EDITOR
        private void OnValidate()
        {
            mass = Mathf.Max(0f, mass);
            motorStrength = Mathf.Max(0f, motorStrength);
            friction = Mathf.Max(0f, friction);
            restitution = Mathf.Max(0f, restitution);
            parentJoint.ClampValues();
        }
#endif

        #endregion

        #region Internal API (used by PhysicsRagdoll during creation)

        /// <summary>Writes this part's shape, layer, motion type, mass, position, rotation and parent joint into the ragdoll settings struct.</summary>
        internal void ApplyToSettings(RagdollSettings settings, int index, int parentIndex, in RagdollMotorSettings motors, bool allowMotionTypeChanges)
        {
            if (!ShapeComponent)
                throw new InvalidOperationException($"PhysicsRagdollPart on '{name}' is missing a PhysicsShape.");

            Shape shape = ShapeComponent.GetOrCreateShape()
                ?? throw new InvalidOperationException($"PhysicsRagdollPart on '{name}': shape failed to create (is Jolt initialized?).");

            RagdollPart part = settings.GetPart((uint)index);
            part.Shape = PhysicsShapeBuilder.ApplyScale(shape, transform.lossyScale);
            part.ObjectLayer = new ObjectLayer(EffectiveObjectLayer);
            part.MotionType = motionType;

            if (allowMotionTypeChanges)
                part.AllowDynamicOrKinematic = true;

            if (mass > 0.0f)
            {
                MassProperties massProperties = new MassProperties();
                massProperties.Mass = mass;
                part.MassPropertiesOverride = massProperties;
                // Without this Jolt ignores the override and uses the shape's density.
                part.OverrideMassProperties = OverrideMassProperties.CalculateInertia;
            }

            JoltRVec3 position = JoltMath.ToRVec3(transform.position);
            quaternion rotation = transform.rotation;
            part.Position = position;
            part.Rotation = rotation;

            if (parentIndex < 0)
                return;

            // Build the swing twist joint linking this part to its parent. The anchor is always this part's pivot.
            // The twist and plane axes are authored in this part's local space and converted to world space for Jolt.
            ResolveJointAngles(out float normalHalfDeg, out float planeHalfDeg, out float twistMinDeg, out float twistMaxDeg);

            Vector3 localTwist = parentJoint.twistAxis;
            Vector3 localPlane = parentJoint.planeAxis;

            if (localTwist.sqrMagnitude < Mathf.Epsilon) localTwist = Vector3.up;

            if (localPlane.sqrMagnitude < Mathf.Epsilon) localPlane = Vector3.right;

            float3 twistAxisWorld = transform.TransformDirection(localTwist.normalized);
            float3 planeAxisWorld = transform.TransformDirection(localPlane.normalized);
            JoltRVec3 worldPos = JoltMath.ToRVec3(transform.position);

            SwingTwistConstraintSettings constraintSettings = SwingTwistConstraintSettings.Create();
            constraintSettings.Enabled = true;
            constraintSettings.Space = ConstraintSpace.WorldSpace;
            constraintSettings.Position1 = worldPos;
            constraintSettings.Position2 = worldPos;
            constraintSettings.TwistAxis1 = twistAxisWorld;
            constraintSettings.TwistAxis2 = twistAxisWorld;
            constraintSettings.PlaneAxis1 = planeAxisWorld;
            constraintSettings.PlaneAxis2 = planeAxisWorld;
            constraintSettings.SwingType = parentJoint.swingType;
            constraintSettings.NormalHalfConeAngle = normalHalfDeg * Mathf.Deg2Rad;
            constraintSettings.PlaneHalfConeAngle = planeHalfDeg * Mathf.Deg2Rad;
            constraintSettings.TwistMinAngle = twistMinDeg * Mathf.Deg2Rad;
            constraintSettings.TwistMaxAngle = twistMaxDeg * Mathf.Deg2Rad;
            constraintSettings.MaxFrictionTorque = parentJoint.maxFrictionTorque;

            MotorSettings motorSettings = motors.ToNative(motorStrength);
            constraintSettings.SetSwingMotorSettings(motorSettings);
            constraintSettings.SetTwistMotorSettings(motorSettings);

            // The part keeps its own reference. Release ours so the settings die with the ragdoll settings.
            part.ToParent = constraintSettings;
            constraintSettings.Dispose();

            // A part that is not Fixed but whose effective limits collapse to zero is rigidly welded to the parent.
            // That is almost never intentional, so warn about it.
            bool isWeld = normalHalfDeg <= 0f && planeHalfDeg <= 0f && twistMinDeg >= 0f && twistMaxDeg <= 0f;
            if (isWeld && jointType != JointPreset.Fixed)
            {
                Debug.LogWarning($"[Jolt] PhysicsRagdollPart '{name}' has zero swing and twist limits — the joint will be rigidly welded to its parent. " +
                                 "If that's intentional, set Joint Type to 'Fixed' to silence this warning.", this);
            }
        }

        /// <summary>Returns the effective joint angles in degrees, respecting the <see cref="JointPreset"/> selection.</summary>
        public void ResolveJointAngles(out float normalHalfDeg, out float planeHalfDeg, out float twistMinDeg, out float twistMaxDeg)
        {
            switch (jointType)
            {
                case JointPreset.BallSocket:
                    // Shoulder or hip. Full swing in both directions and full twist.
                    normalHalfDeg = 90f;
                    planeHalfDeg = 90f;
                    twistMinDeg = -180f;
                    twistMaxDeg = 180f;
                    break;

                case JointPreset.Hinge:
                    // Elbow, knee or finger PIP and DIP. A single axis bend along the plane axis and no twist.
                    normalHalfDeg = 0f;
                    planeHalfDeg = 120f;
                    twistMinDeg = 0f;
                    twistMaxDeg = 0f;
                    break;

                case JointPreset.Universal:
                    // Wrist. Two axis swing and no twist.
                    normalHalfDeg = 60f;
                    planeHalfDeg = 60f;
                    twistMinDeg = 0f;
                    twistMaxDeg = 0f;
                    break;

                case JointPreset.Fixed:
                    // Welded rigidly to parent.
                    normalHalfDeg = 0f;
                    planeHalfDeg = 0f;
                    twistMinDeg = 0f;
                    twistMaxDeg = 0f;
                    break;

                default: // Custom uses the explicit fields.
                    normalHalfDeg = parentJoint.normalHalfConeAngle;
                    planeHalfDeg = parentJoint.planeHalfConeAngle;
                    twistMinDeg = parentJoint.twistMinAngle;
                    twistMaxDeg = parentJoint.twistMaxAngle;
                    break;
            }
        }

        /// <summary>
        /// Receives the BodyID after the parent ragdoll has been created, applies the post-creation body settings and
        /// registers the body with the transform sync in <paramref name="syncMode"/>.
        /// </summary>
        internal void AttachBody(PhysicsRagdoll ragdoll, int partIndex, BodyID bodyID, BodySyncMode syncMode, bool interpolate)
        {
            _ragdoll = ragdoll;
            _partIndex = partIndex;
            _bodyID = bodyID;

            ApplyPostCreationSettings();

            Jolt.PhysicsWorld.RegisterBody(this, syncMode, interpolate);
            _registeredForSync = true;
        }

        internal void DetachBody(bool unregisterTransformSync)
        {
            if (_registeredForSync && unregisterTransformSync && Jolt.PhysicsWorld != null)
                Jolt.PhysicsWorld.UnregisterBody(this);

            _registeredForSync = false;

            _ragdoll = null;
            _partIndex = -1;
            _bodyID = BodyID.Invalid();
        }

        /// <summary>Applies any settings that the C wrapper does not expose at part-creation time. Uses the body interface for what it covers, plus a single body lock for the few properties that only exist on Body.</summary>
        private void ApplyPostCreationSettings()
        {
            if (!HasBody)
                return;

            BI.SetFriction(_bodyID, friction);
            BI.SetRestitution(_bodyID, restitution);
            BI.SetGravityFactor(_bodyID, gravityFactor);
            BI.SetMotionQuality(_bodyID, motionQuality);
            BI.SetIsSensor(_bodyID, isSensor);
            BI.SetUseManifoldReduction(_bodyID, useManifoldReduction);
            BI.SetUserData(_bodyID, userData);

            // These three live on Body, not on BodyInterface. One write lock covers them all.
            using BodyLockWrite lockWrite = BodyLockWrite.Create(Jolt.PhysicsSystem.GetBodyLockInterface(), _bodyID);
            if (lockWrite.Succeeded())
            {
                Body body = lockWrite.GetBody();
                body.AllowSleeping = allowSleeping;
                body.ApplyGyroscopicForce = applyGyroscopicForce;
                body.EnhancedInternalEdgeRemoval = enhancedInternalEdgeRemoval;
            }
        }

        #endregion

        #region API

        /// <summary>Linear velocity of the part's body in m/s, like Rigidbody.velocity. Reads zero and ignores writes before the body exists.</summary>
        public Vector3 LinearVelocity
        {
            get
            {
                if (!HasBody) return Vector3.zero;

                return BI.GetLinearVelocity(_bodyID);
            }
            set
            {
                if (!HasBody) return;

                BI.SetLinearVelocity(_bodyID, value);
            }
        }

        /// <summary>Angular velocity of the part's body in rad/s, like Rigidbody.angularVelocity. Reads zero and ignores writes before the body exists.</summary>
        public Vector3 AngularVelocity
        {
            get
            {
                if (!HasBody) return Vector3.zero;

                return BI.GetAngularVelocity(_bodyID);
            }
            set
            {
                if (!HasBody) return;

                BI.SetAngularVelocity(_bodyID, value);
            }
        }

        /// <summary>Adds a force in newtons that acts during the next physics step, like Rigidbody.AddForce. Does nothing before the body exists.</summary>
        public void AddForce(Vector3 force)
        {
            if (!HasBody) return;

            BI.AddForce(_bodyID, force);
        }

        /// <summary>Adds an impulse in N s at the center of mass, like Rigidbody.AddForce with ForceMode.Impulse. Does nothing before the body exists.</summary>
        public void AddImpulse(Vector3 impulse)
        {
            if (!HasBody) return;

            BI.AddImpulse(_bodyID, impulse);
        }

        /// <summary>Adds an impulse in N s at a world-space point, so it can also spin the part, like Rigidbody.AddForceAtPosition with ForceMode.Impulse. Does nothing before the body exists.</summary>
        public void AddImpulseAtPosition(Vector3 impulse, Vector3 worldPosition)
        {
            if (!HasBody) return;

            JoltRVec3 p = JoltMath.ToRVec3(worldPosition);
            BI.AddImpulseAtPoint(_bodyID, impulse, p);
        }

        /// <summary>Adds a torque in N m that acts during the next physics step, like Rigidbody.AddTorque. Does nothing before the body exists.</summary>
        public void AddTorque(Vector3 torque)
        {
            if (!HasBody) return;

            BI.AddTorque(_bodyID, torque);
        }

        /// <summary>Adds an angular impulse in N m s, like Rigidbody.AddTorque with ForceMode.Impulse. Does nothing before the body exists.</summary>
        public void AddAngularImpulse(Vector3 angularImpulse)
        {
            if (!HasBody) return;

            BI.AddAngularImpulse(_bodyID, angularImpulse);
        }

        /// <summary>Switches this part between Static, Kinematic and Dynamic at runtime.</summary>
        public void SetMotionType(MotionType value, Activation activation = Activation.Activate)
        {
            motionType = value;
            if (HasBody)
                BI.SetMotionType(_bodyID, value, activation);
        }

        /// <summary>Activates this part's body, which wakes it up.</summary>
        public void Activate()
        {
            if (HasBody)
                BI.ActivateBody(_bodyID);
        }

        /// <summary>Deactivates this part's body, which puts it to sleep until something wakes it.</summary>
        public void Deactivate()
        {
            if (HasBody)
                BI.DeactivateBody(_bodyID);
        }

        #endregion

        /// <summary>Built-in joint presets. Pick <see cref="Custom"/> to author explicit swing and twist angles.</summary>
        public enum JointPreset
        {
            /// <summary>Use the explicit angle fields on <see cref="SwingTwistConfig"/>.</summary>
            Custom = 0,
            /// <summary>Full 90° swing on both axes, ±180° twist. Use for shoulder and hip.</summary>
            BallSocket = 1,
            /// <summary>Single axis bend of 120° along the plane axis and no twist. Use for elbow, knee and finger PIP and DIP joints.</summary>
            Hinge = 2,
            /// <summary>Two axis swing of 60° each and no twist. Use for wrist.</summary>
            Universal = 3,
            /// <summary>All limits are zero, so this part is rigidly welded to its parent.</summary>
            Fixed = 4,
        }

        /// <summary>The swing twist joint that links a ragdoll part to its parent part. Angles are in degrees and the axes are in the part's local space.</summary>
        [Serializable]
        public struct SwingTwistConfig
        {
            /// <summary>Twist axis in the part's local space, usually the axis that runs along the bone. Defaults to Vector3.up.</summary>
            [Tooltip("Twist axis in the part's local space, which is the bone's local axis pointing along its length. The default Vector3.up matches a bone whose local Y points along its length.")]
            public Vector3 twistAxis;

            /// <summary>Plane axis in the part's local space, perpendicular to the twist axis. It sets the swing plane and is the bend axis of a hinge. Defaults to Vector3.right.</summary>
            [Tooltip("Plane axis in the part's local space. It is perpendicular to the twist axis and defines the swing plane. For a hinge, this is the bend axis.")]
            public Vector3 planeAxis;

            /// <summary>Whether the swing limits form a round cone or an axis aligned pyramid.</summary>
            [Tooltip("Selects whether swing limits form a radial cone or an axis aligned pyramid.")]
            public SwingType swingType;

            /// <summary>Half angle in degrees of the swing limit around the normal axis, from 0 to 180. Only used with <see cref="JointPreset.Custom"/>.</summary>
            [Range(0f, 180f), Tooltip("Half angle in degrees of the swing limit around the normal axis. Only used when Joint Type is Custom.")]
            public float normalHalfConeAngle;

            /// <summary>Half angle in degrees of the swing limit around the plane axis, from 0 to 180. Only used with <see cref="JointPreset.Custom"/>.</summary>
            [Range(0f, 180f), Tooltip("Half angle in degrees of the swing limit around the plane axis. Only used when Joint Type is Custom.")]
            public float planeHalfConeAngle;

            /// <summary>Lower twist limit in degrees, from -180 to 180. Only used with <see cref="JointPreset.Custom"/>.</summary>
            [Range(-180f, 180f), Tooltip("Lower twist limit in degrees. Only used when Joint Type is Custom.")]
            public float twistMinAngle;

            /// <summary>Upper twist limit in degrees, from -180 to 180. Only used with <see cref="JointPreset.Custom"/>.</summary>
            [Range(-180f, 180f), Tooltip("Upper twist limit in degrees. Only used when Joint Type is Custom.")]
            public float twistMaxAngle;

            /// <summary>Friction torque in N m the joint applies when no motor drives it. 0 means the joint swings freely.</summary>
            [Min(0f), Tooltip("Maximum friction torque in N m applied by the joint when no motor is active.")]
            public float maxFrictionTorque;

            /// <summary>Sensible defaults. The twist axis is local up, the plane axis is local right, and the swing and twist limits are modest.</summary>
            public static SwingTwistConfig Default => new SwingTwistConfig
            {
                twistAxis = Vector3.up,
                planeAxis = Vector3.right,
                swingType = SwingType.Cone,
                normalHalfConeAngle = 45f,
                planeHalfConeAngle = 45f,
                twistMinAngle = -45f,
                twistMaxAngle = 45f,
                maxFrictionTorque = 0f,
            };

            internal void ClampValues()
            {
                normalHalfConeAngle = Mathf.Clamp(normalHalfConeAngle, 0f, 180f);
                planeHalfConeAngle = Mathf.Clamp(planeHalfConeAngle, 0f, 180f);
                twistMinAngle = Mathf.Clamp(twistMinAngle, -180f, 180f);
                twistMaxAngle = Mathf.Clamp(twistMaxAngle, -180f, 180f);

                if (twistMinAngle > twistMaxAngle)
                {
                    // Swap rather than truncate, so both authored values are kept.
                    (twistMinAngle, twistMaxAngle) = (twistMaxAngle, twistMinAngle);
                }

                maxFrictionTorque = Mathf.Max(0f, maxFrictionTorque);
            }
        }
    }
}
