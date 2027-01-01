using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

#if JOLT_DOUBLE_PRECISION
using JoltRVec3 = Unity.Mathematics.double4;
#else
using JoltRVec3 = Unity.Mathematics.float4;
#endif

namespace Jolt.Physics
{
    /// <summary>
    /// Builds a Jolt Ragdoll from the <see cref="PhysicsRagdollPart"/> components in this GameObject's child hierarchy.
    /// Each part becomes its own Jolt body. At runtime you address them through the <see cref="PhysicsRagdollPart"/>
    /// components themselves, for example to apply forces, set velocity or query position.
    ///
    /// <para>
    /// There is exactly one root, the <see cref="PhysicsRagdollPart"/> on this GameObject, which
    /// <see cref="RequireComponent(System.Type)"/> guarantees. A part's parent in the skeleton is the closest ancestor
    /// GameObject that also has a <see cref="PhysicsRagdollPart"/>. GameObjects in between are skipped. A part with no
    /// part ancestor is attached to this GameObject's part with a warning.
    /// </para>
    ///
    /// <para>
    /// To follow an animation, put the parts on the bones of an animated character and turn on
    /// <c>Follow Animation</c>. The Jolt menu <c>Create Ragdoll From Humanoid</c> does this for a humanoid Animator.
    /// Each frame the ragdoll reads the animated bone pose after the Animator ran and drives the bodies toward it with
    /// <see cref="RagdollDriveMode.Kinematic"/> or <see cref="RagdollDriveMode.Motors"/>. It then writes the visual pose
    /// back as a blend between the animation and the bodies, set by <see cref="PhysicsBlend"/>. Use
    /// <see cref="GoLimp"/> to fall over and <see cref="BlendToAnimation"/> to recover. Use the Animator's Normal
    /// update mode.
    /// </para>
    ///
    /// <para>
    /// The bones move smoothly every frame because the parts are interpolated between physics steps by default. See
    /// <see cref="interpolation"/>.
    /// </para>
    ///
    /// https://jrouwe.github.io/JoltPhysics/class_ragdoll.html
    /// </summary>
    [DefaultExecutionOrder(50)]
    [AddComponentMenu("Jolt/Ragdoll/Ragdoll")]
    [RequireComponent(typeof(PhysicsRagdollPart))]
    [JoltDocs("class_ragdoll.html")]
    [JoltSource("Physics/Ragdoll/Ragdoll.h")]
    [JoltWraps("Ragdoll", "RagdollSettings", "SkeletonPose")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "PhysicsRagdoll.html")]
    public class PhysicsRagdoll : NativeBehaviour<Ragdoll>
    {
        #region Fields

        [Header("Activation")]
        [SerializeField, Tooltip("Whether the ragdoll should be activated immediately after creation.")]
        private Activation activationMode = Activation.Activate;

        [SerializeField, Tooltip("Collision group ID for all parts, used by the parent and child collision filter. 0 gives a unique ID per ragdoll, which is recommended. Ragdolls that share a group ID do not collide with each other at all.")]
        private uint collisionGroupID;

        // Each ragdoll has its own GroupFilterTable. Jolt's GroupFilterTable::CanCollide rejects two bodies with the same
        // group ID but different filters, so ragdolls sharing an ID pass through each other completely. Every ragdoll
        // needs its own group ID, as in Jolt's RigPileTest which uses group_id++.
        private static uint _nextAutoGroupID = 0x40000000u;

        /// <summary>The collision group ID the ragdoll was created with. It is assigned automatically when the field is 0.</summary>
        public uint CollisionGroupID { get; private set; }

        [SerializeField, Tooltip("If true, parent and child body pairs of the ragdoll will not collide with each other.")]
        private bool disableParentChildCollisions = true;

        [SerializeField, Tooltip("User-defined 64-bit value carried by this ragdoll for game-side bookkeeping.")]
        private ulong userData;

        [Header("Interpolation")]
        [SerializeField, Tooltip("With None the bones are set to the bodies after every physics step. With Interpolate they are blended between the last two physics steps every frame, for smooth motion at any frame rate. " +
                                 "Parts that are moved kinematically to an animated pose show that pose itself, so they never lag the Animator.")]
        private BodyInterpolation interpolationMode = BodyInterpolation.Interpolate;

        [Header("Parts")]
        [SerializeField, Tooltip("If true, parts are found from the PhysicsRagdollPart components in the GameObject hierarchy at startup, or with the Refresh Parts context menu. Disable to control the parts array manually.")]
        private bool autoDiscoverParts = true;

        [SerializeField, HideIf(nameof(autoDiscoverParts)), Tooltip("Cached list of parts. When Auto Discover Parts is enabled this is rebuilt at startup. Otherwise the array is used as it is. Use the Refresh Parts context menu to rebuild manually.")]
        private PhysicsRagdollPart[] parts = Array.Empty<PhysicsRagdollPart>();

        [Header("Animation")]
        [SerializeField, Tooltip("The part GameObjects are animated bones. Each frame the animated pose is read after animation, the bodies are driven toward it, and the bones show a blend of animation and physics. When off, the bones simply follow the bodies.")]
        private bool followAnimation;

        [SerializeField, ShowIf(nameof(followAnimation)), Tooltip("Optional. While this Animator is disabled the animation is not sampled and the bones show the bodies.")]
        private Animator animator;

        [SerializeField, ShowIf(nameof(followAnimation)), Tooltip("Simulated gives a limp ragdoll. Kinematic moves the bodies to the animated pose, so they push others but are not pushed. Motors uses joint motors to pull dynamic bodies toward the pose, so they react to hits.")]
        private RagdollDriveMode driveMode = RagdollDriveMode.Kinematic;

        [SerializeField, Range(0f, 1f), ShowIf(nameof(followAnimation)), Tooltip("What the bones show. 0 shows the animation and 1 the simulated bodies.")]
        private float physicsBlend = 1f;

        [SerializeField, ShowIf(nameof(driveMode), RagdollDriveMode.Motors), Tooltip("In Motors mode, move the root part kinematically with the animation so the ragdoll stays on its feet. The limbs are motor driven.")]
        private bool kinematicRoot = true;

        [SerializeField, ShowIf(nameof(driveMode), RagdollDriveMode.Motors), Tooltip("In Motors mode, drive toward the animated pose and its velocity, which is smoother and tracks fast motion. When off, only the position is used.")]
        private bool driveWithVelocity = true;

        [Header("Motors")]
        [SerializeField, Tooltip("Strength of the joint motors used in Motors mode and by DriveToPoseUsingMotors. Each part scales the torque by its Motor Strength.")]
        private RagdollMotorSettings motorSettings = RagdollMotorSettings.Default;

        private RagdollSettings _settings;
        private Skeleton _skeleton;
        private int[] _parentIndices;

        private SwingTwistConstraint[] _partConstraints;
        private MotionType[] _authoredMotionTypes;
        private BodyID[] _bodyIds;
        private JoltRVec3[] _bodyPositions;
        private quaternion[] _bodyRotations;

        // Animation following
        private SkeletonPose _pose;
        private SkeletonPose _previousPose;
        private bool _hasPreviousPose;
        private int _poseVersion = -1;
        private Vector3[] _animPositions;
        private Quaternion[] _animRotations;
        private Vector3[] _animLocalPositions;
        private Quaternion[] _animLocalRotations;
        private bool _hasTarget;
        private int _targetVersion;
        private float _captureDeltaTime;
        private bool _poseWritten;
        private bool _teleportPending;
        private bool _subscribed;

        private Vector3[] _snapshotPositions;
        private Quaternion[] _snapshotRotations;
        private bool _useSnapshot;
        private float _blendTarget = -1f;
        private float _blendSpeed;

        // The body side of the blend that the bones show this frame.
        private Vector3[] _shownPositions;
        private Quaternion[] _shownRotations;

        // With interpolation a drive mode change can change what the bones show. The difference between the pose the
        // old mode showed and the new one is kept as a per part offset that fades out, so the bones do not jump.
        private const float ModeChangeBlendTime = 0.1f;
        private bool _handoffPending;
        private RagdollDriveMode _handoffMode;
        private bool _handoffKinematicRoot;
        private float _handoffDuration;
        private float _handoffWeight;
        private Vector3[] _handoffPositions;
        private Quaternion[] _handoffRotations;
        private Vector3[] _oldModePositions;
        private Quaternion[] _oldModeRotations;

        #endregion

        #region Properties

        /// <summary>The native ragdoll. Throws an InvalidOperationException when it has not been created yet.</summary>
        protected Ragdoll RagdollOrThrow => NativeObject ?? throw new InvalidOperationException("Ragdoll has not been created yet.");

        /// <summary>True once the native ragdoll exists.</summary>
        public bool HasRagdoll => IsValid;

        /// <summary>The underlying Jolt Ragdoll. Throws an InvalidOperationException before it is created.</summary>
        public Ragdoll Ragdoll => RagdollOrThrow;

        /// <summary>The Jolt settings the ragdoll was built from. Null before the ragdoll is created and after it is destroyed.</summary>
        public RagdollSettings Settings => _settings;

        /// <summary>The skeleton built from the parts, with one joint per part in part order.</summary>
        public Skeleton Skeleton => _skeleton;

        /// <summary>The part components in skeleton order, where every parent comes before its children.</summary>
        public IReadOnlyList<PhysicsRagdollPart> Parts => parts;

        /// <summary>Number of parts in the ragdoll.</summary>
        public int PartCount => parts?.Length ?? 0;

        /// <summary>Returns the part component at the given index, or null if out of range.</summary>
        public PhysicsRagdollPart GetPart(int index) =>
            (parts != null && index >= 0 && index < parts.Length) ? parts[index] : null;

        /// <summary>Returns the Transform of the part at <paramref name="index"/>, or null if the index is out of range.</summary>
        public Transform GetPartTransform(int index)
        {
            PhysicsRagdollPart part = GetPart(index);
            return part ? part.transform : null;
        }

        /// <summary>Returns the Jolt body of the part at <paramref name="index"/>. Throws an InvalidOperationException before the ragdoll is created.</summary>
        public BodyID GetPartBodyID(uint index) => RagdollOrThrow.GetBodyID(index);

        /// <summary>Index of the parent part of part <paramref name="index"/>, -1 for the root. Valid once created.</summary>
        public int GetParentIndex(int index) =>
            _parentIndices != null && index >= 0 && index < _parentIndices.Length ? _parentIndices[index] : -1;

        /// <summary>The constraint joining part <paramref name="index"/> to its parent, or null for the root.</summary>
        public SwingTwistConstraint GetPartConstraint(int index) =>
            _partConstraints != null && index >= 0 && index < _partConstraints.Length ? _partConstraints[index] : null;

        /// <summary>True when the bones are driven from an animation, as the class summary describes.</summary>
        public bool FollowAnimation => followAnimation;

        /// <summary>The Animator whose pose is followed, if any.</summary>
        public Animator Animator
        {
            get => animator;
            set => animator = value;
        }

        /// <summary>How the bodies follow the animation. Changing it switches the parts' motion types.</summary>
        public RagdollDriveMode DriveMode
        {
            get => driveMode;
            set => SetDriveMode(value);
        }

        /// <summary>What the bones show. 0 shows the animation and 1 the simulated bodies. Setting it cancels a running blend.</summary>
        public float PhysicsBlend
        {
            get => physicsBlend;
            set
            {
                physicsBlend = Mathf.Clamp01(value);
                _blendTarget = -1f;
            }
        }

        /// <summary>True while <see cref="BlendTo"/> is animating <see cref="PhysicsBlend"/>.</summary>
        public bool IsBlending => _blendTarget >= 0f;

        /// <summary>In Motors mode the root part follows the animation kinematically.</summary>
        public bool KinematicRoot
        {
            get => kinematicRoot;
            set
            {
                if (driveMode == RagdollDriveMode.Motors)
                    BeginHandoff(ModeChangeBlendTime);

                kinematicRoot = value;
                if (driveMode == RagdollDriveMode.Motors)
                    SetDriveMode(driveMode);
            }
        }

        /// <summary>
        /// Render interpolation for every part, like Rigidbody.interpolation. With Interpolate, which is the default,
        /// the bones are blended between the last two physics steps every frame and trail the simulation by up to one
        /// step. When the ragdoll follows an animation, parts that are moved kinematically to the animated pose show
        /// that pose itself, so they never lag the Animator, and motor driven parts move with the animated root.
        /// <see cref="Teleport"/>, <see cref="SetPose"/> and <see cref="TeleportToAnimation"/> jump without blending.
        /// Can be changed at runtime.
        /// </summary>
        // ReSharper disable once InconsistentNaming
        public BodyInterpolation interpolation
        {
            get => interpolationMode;
            set
            {
                if (interpolationMode == value)
                    return;

                interpolationMode = value;
                ApplyInterpolationMode();
            }
        }

        private bool Interpolates => interpolationMode == BodyInterpolation.Interpolate;

        /// <summary>In Motors mode, also drive toward the animation's joint velocities.</summary>
        public bool DriveWithVelocity
        {
            get => driveWithVelocity;
            set => driveWithVelocity = value;
        }

        /// <summary>Joint motor strength. Applies live to every joint.</summary>
        public RagdollMotorSettings MotorSettings
        {
            get => motorSettings;
            set
            {
                motorSettings = value;
                ApplyMotorSettings();
            }
        }

        #endregion

        #region Unity Lifecycle

#if UNITY_EDITOR
        private void OnValidate()
        {
            motorSettings.frequency = Mathf.Max(0f, motorSettings.frequency);
            motorSettings.maxTorque = Mathf.Max(0f, motorSettings.maxTorque);

            if (Application.isPlaying && IsValid)
            {
                ApplyMotorSettings();
                ApplyInterpolationMode();
            }
        }
#endif

        private void LateUpdate()
        {
            if (!IsValid || !followAnimation)
                return;

            UpdateBlend(Time.deltaTime);

            bool animating = !animator || animator.isActiveAndEnabled;
            if (animating)
                CaptureAnimatedPose();

            float weight = animating ? physicsBlend : 1f;
            if (weight > 0f)
            {
                WriteBlendedPose(weight);
            }
            else
            {
                // Only the animation is shown, so a drive mode change has nothing to ease.
                _poseWritten = false;
                _handoffPending = false;
                _handoffWeight = 0f;
            }
        }

        #endregion

        #region Native Factory

        protected override Ragdoll NativeCreate()
        {
            DiscoverParts();
            EnsureLocalPartIsFirst();

            if (parts == null || parts.Length == 0)
                throw new InvalidOperationException("PhysicsRagdoll requires at least one PhysicsRagdollPart in its hierarchy.");

            ValidateParts(parts);

            _parentIndices = ComputeParentIndices(parts);

            _skeleton = Skeleton.Create();
            BuildSkeleton(_skeleton, parts, _parentIndices);

            _settings = RagdollSettings.Create();
            _settings.Skeleton = _skeleton;
            _settings.ResizeParts((uint)parts.Length);

            for (int i = 0; i < parts.Length; i++)
                parts[i].ApplyToSettings(_settings, i, _parentIndices[i], motorSettings, allowMotionTypeChanges: followAnimation);

            if (disableParentChildCollisions)
                _settings.DisableParentChildCollisions();

            _settings.CalculateBodyIndexToConstraintIndex();
            _settings.CalculateConstraintIndexToBodyIdxPair();

            CollisionGroupID = collisionGroupID != 0 ? collisionGroupID : _nextAutoGroupID++;
            Ragdoll ragdoll = _settings.CreateRagdoll(CollisionGroupID, userData, Jolt.PhysicsSystem);
            ragdoll.AddToPhysicsSystem(activationMode, true);

            int count = parts.Length;
            _bodyIds = new BodyID[count];
            _bodyPositions = new JoltRVec3[count];
            _bodyRotations = new quaternion[count];
            _authoredMotionTypes = new MotionType[count];
            _shownPositions = new Vector3[count];
            _shownRotations = new Quaternion[count];
            _handoffPositions = new Vector3[count];
            _handoffRotations = new Quaternion[count];
            _oldModePositions = new Vector3[count];
            _oldModeRotations = new Quaternion[count];
            _handoffPending = false;
            _handoffWeight = 0f;

            // Push BodyIDs back to each part so it can drive its own runtime API and apply post-creation settings.
            // Animation-following ragdolls write the bone transforms themselves, so the sync only keeps their step
            // poses for interpolation and the debug overlay.
            BodySyncMode syncMode = followAnimation ? BodySyncMode.External : BodySyncMode.WriteOnly;
            for (int i = 0; i < count; i++)
            {
                _bodyIds[i] = ragdoll.GetBodyID((uint)i);
                _authoredMotionTypes[i] = parts[i].MotionType;
                parts[i].AttachBody(this, i, _bodyIds[i], syncMode, Interpolates);
            }

            _partConstraints = new SwingTwistConstraint[count];
            for (int i = 1; i < count; i++)
            {
                int constraintIndex = _settings.GetConstraintIndexForBodyIndex(i);
                if (constraintIndex < 0)
                    continue;

                // GetConstraint wraps the base type. Re-wrap the same pointer, which the ragdoll owns, as its real type.
                TwoBodyConstraint constraint = ragdoll.GetConstraint(constraintIndex);
                if (constraint == null)
                    continue;

                IntPtr handle = constraint.Handle;
                constraint.Dispose();
                _partConstraints[i] = new SwingTwistConstraint(handle, ownsHandle: false);
            }

            if (followAnimation)
            {
                _pose = SkeletonPose.Create();
                _pose.Skeleton = _skeleton;
                _previousPose = SkeletonPose.Create();
                _previousPose.Skeleton = _skeleton;

                _animPositions = new Vector3[count];
                _animRotations = new Quaternion[count];
                _animLocalPositions = new Vector3[count];
                _animLocalRotations = new Quaternion[count];
                _hasTarget = false;
                _hasPreviousPose = false;
                _poseVersion = -1;
            }

            return ragdoll;
        }

        protected override void OnPostCreate()
        {
            base.OnPostCreate();
            if (IsValid && followAnimation)
                SetDriveMode(driveMode);
        }

        protected override void NativeEnable()
        {
            RagdollOrThrow.Activate(true);

            if (followAnimation && !_subscribed)
            {
                PhysicsWorld.OnPrePhysicsTick += OnPrePhysicsTick;
                RagdollAnimationLoop.Register(this);
                _subscribed = true;
            }
        }

        protected override void NativeDisable()
        {
            // Ragdoll has no explicit deactivate. Bodies sleep naturally when at rest.
            Unsubscribe();
        }

        private void Unsubscribe()
        {
            if (!_subscribed)
                return;

            PhysicsWorld.OnPrePhysicsTick -= OnPrePhysicsTick;
            RagdollAnimationLoop.Unregister(this);
            _subscribed = false;
        }

        protected override void NativeDestroy()
        {
            Unsubscribe();

            // Tell each part to forget its body before the ragdoll tears them down.
            if (parts != null)
            {
                for (int i = 0; i < parts.Length; i++)
                {
                    if (parts[i])
                        parts[i].DetachBody(unregisterTransformSync: true);
                }
            }

            ReleaseConstraintWrappers();

            Ragdoll ragdoll = RagdollOrThrow;
            ragdoll.RemoveFromPhysicsSystem(true);
            ragdoll.Dispose();

            _pose?.Dispose();
            _pose = null;
            _previousPose?.Dispose();
            _previousPose = null;

            _settings?.Dispose();
            _settings = null;

            _skeleton?.Dispose();
            _skeleton = null;

            _parentIndices = null;
        }

        protected override void OnNativeForgotten()
        {
            // The world is gone, so drop everything without touching native memory.
            Unsubscribe();

            if (parts != null)
            {
                for (int i = 0; i < parts.Length; i++)
                {
                    if (parts[i])
                        parts[i].DetachBody(unregisterTransformSync: false);
                }
            }

            ReleaseConstraintWrappers();
            Forget(ref _pose);
            Forget(ref _previousPose);
            Forget(ref _settings);
            Forget(ref _skeleton);
            _parentIndices = null;
        }

        private static void Forget<T>(ref T handle) where T : NativeHandle
        {
            if (handle == null)
                return;
            handle.ReleaseOwnership();
            handle.Dispose();
            handle = null;
        }

        private void ReleaseConstraintWrappers()
        {
            if (_partConstraints == null)
                return;

            for (int i = 0; i < _partConstraints.Length; i++)
                _partConstraints[i]?.Dispose(); // non-owning views
            _partConstraints = null;
        }

        #endregion

        #region Part Discovery

        /// <summary>
        /// Rebuilds the cached parts array from <see cref="PhysicsRagdollPart"/> components in this hierarchy.
        /// Use when <see cref="autoDiscoverParts"/> is disabled and the hierarchy has changed at edit time.
        /// </summary>
        [ContextMenu("Refresh Parts")]
        public void RefreshParts()
        {
            parts = GetComponentsInChildren<PhysicsRagdollPart>(includeInactive: true);
            EnsureLocalPartIsFirst();
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
#endif
        }

        private void DiscoverParts()
        {
            if (!autoDiscoverParts)
                return;

            // Depth first order puts a part's ancestor part first. The skeleton needs that, and so do the bone writes,
            // which go from parents to children.
            parts = GetComponentsInChildren<PhysicsRagdollPart>(includeInactive: true);
        }

        /// <summary>Enforces the invariant that the part on this GameObject is <c>parts[0]</c>.</summary>
        private void EnsureLocalPartIsFirst()
        {
            PhysicsRagdollPart local = GetComponent<PhysicsRagdollPart>();
            if (!local)
            {
                throw new InvalidOperationException(
                    $"PhysicsRagdoll on '{name}' requires a PhysicsRagdollPart on the same GameObject (the ragdoll root).");
            }

            if (parts == null || parts.Length == 0)
            {
                parts = new[] { local };
                return;
            }

            int localIndex = Array.IndexOf(parts, local);

            if (localIndex < 0)
            {
                Debug.LogWarning($"[PhysicsRagdoll] '{name}': the local PhysicsRagdollPart was missing from the parts array. " +
                                 "Prepending it as the ragdoll root.", this);

                PhysicsRagdollPart[] expanded = new PhysicsRagdollPart[parts.Length + 1];
                expanded[0] = local;
                Array.Copy(parts, 0, expanded, 1, parts.Length);
                parts = expanded;
                return;
            }

            if (localIndex == 0)
                return;

            for (int i = localIndex; i > 0; i--)
                parts[i] = parts[i - 1];
            parts[0] = local;
        }

        /// <summary>Sanity-checks the parts array. Warns on issues that would silently produce wrong skeletons.</summary>
        private static void ValidateParts(PhysicsRagdollPart[] parts)
        {
            HashSet<Transform> seenTransforms = new(parts.Length);
            for (int i = 0; i < parts.Length; i++)
            {
                PhysicsRagdollPart part = parts[i];
                if (!part)
                    continue;

                if (!seenTransforms.Add(part.transform))
                {
                    Debug.LogWarning($"[PhysicsRagdoll] GameObject '{part.name}' has multiple PhysicsRagdollPart components. " +
                                     "Only one part per GameObject is supported — the skeleton tree will be ambiguous.", part);
                }

                if (!part.ShapeComponent)
                {
                    Debug.LogWarning($"[PhysicsRagdoll] Part '{part.name}' has no PhysicsShape; CreateRagdoll will throw.", part);
                }
            }
        }

        /// <summary>For each part, the index of the closest ancestor part. The root gets -1 and orphans are attached to part 0.</summary>
        private static int[] ComputeParentIndices(PhysicsRagdollPart[] parts)
        {
            Dictionary<Transform, int> transformToIndex = new(parts.Length);
            for (int i = 0; i < parts.Length; i++)
                transformToIndex[parts[i].transform] = i;

            int[] parentIndices = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                if (i == 0)
                {
                    parentIndices[0] = -1;
                    continue;
                }

                Transform t = parts[i].transform.parent;
                int parentIndex = -1;

                while (t)
                {
                    if (transformToIndex.TryGetValue(t, out int idx))
                    {
                        parentIndex = idx;
                        break;
                    }

                    t = t.parent;
                }

                if (parentIndex < 0)
                {
                    Debug.LogWarning($"[PhysicsRagdoll] Part '{parts[i].name}' is not parented under any other " +
                                     $"PhysicsRagdollPart in the hierarchy. Re-rooting it onto '{parts[0].name}'.",
                                     parts[i]);

                    parentIndex = 0;
                }

                parentIndices[i] = parentIndex;
            }

            return parentIndices;
        }

        private static void BuildSkeleton(Skeleton skeleton, PhysicsRagdollPart[] parts, int[] parentIndices)
        {
            // Suffix with the index to guarantee unique names. Branching rigs often reuse bone names.
            for (int i = 0; i < parts.Length; i++)
            {
                string baseName = string.IsNullOrEmpty(parts[i].name) ? "part" : parts[i].name;
                skeleton.AddJoint($"{baseName}_{i}", parentIndices[i]);
            }

            skeleton.CalculateParentJointIndices();
        }

        #endregion

        #region Teleport

        /// <summary>
        /// Teleports the ragdoll so the root part ends up at <paramref name="position"/> with <paramref name="rotation"/>.
        /// Every other part is carried rigidly along by the same delta. The bones move there at once, without
        /// interpolating from the old pose, so there is no flicker before the next physics step.
        /// </summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            if (!IsValid)
            {
                transform.SetPositionAndRotation(position, rotation);
                return;
            }

            PhysicsRagdollPart anchor = parts != null && parts.Length > 0 ? parts[0] : null;
            if (!anchor || !anchor.HasBody)
            {
                transform.SetPositionAndRotation(position, rotation);
                return;
            }

            BodyInterface bi = Jolt.PhysicsSystem.BodyInterface;
            bi.GetPositionAndRotation(anchor.BodyID, out JoltRVec3 anchorPosVec, out quaternion anchorRotQuat);

            Vector3 oldAnchorPos = new Vector3((float)anchorPosVec.x, (float)anchorPosVec.y, (float)anchorPosVec.z);
            Quaternion oldAnchorRot = anchorRotQuat;
            Quaternion deltaRot = rotation * Quaternion.Inverse(oldAnchorRot);

            for (int i = 0; i < parts.Length; i++)
            {
                PhysicsRagdollPart part = parts[i];
                if (!part || !part.HasBody)
                    continue;

                bi.GetPositionAndRotation(part.BodyID, out JoltRVec3 bodyPosVec, out quaternion bodyRotQuat);

                Vector3 bodyPos = new Vector3((float)bodyPosVec.x, (float)bodyPosVec.y, (float)bodyPosVec.z);

                Vector3 relPos = bodyPos - oldAnchorPos;
                Vector3 newBodyPos = position + (deltaRot * relPos);
                Quaternion newBodyRot = deltaRot * (Quaternion)bodyRotQuat;

                JoltRVec3 newPosVec = JoltMath.ToRVec3(newBodyPos);
                quaternion newRotJolt = newBodyRot;
                bi.SetPositionAndRotation(part.BodyID, in newPosVec, in newRotJolt, Activation.Activate);
            }

            RagdollOrThrow.ResetWarmStart();

            transform.SetPositionAndRotation(position, rotation);
            RestartInterpolation();
        }

        /// <summary>
        /// Moves every body to <paramref name="pose"/> at once, like Jolt's Ragdoll::SetPose. The bones jump there
        /// without interpolating from the old pose. Velocities are kept and sleeping bodies stay asleep. Call
        /// <see cref="ResetWarmStart"/> afterwards when the pose changes a lot. Throws an InvalidOperationException
        /// before the ragdoll is created.
        /// </summary>
        public void SetPose(SkeletonPose pose, bool lockBodies = true)
        {
            RagdollOrThrow.SetPose(pose, lockBodies);
            RestartInterpolation();
        }

        /// <summary>
        /// Moves every body straight to the animated pose at the next physics step, with zero velocity, instead of
        /// driving it there. Call it after moving an animation-following character far in one go, so the bodies do
        /// not sweep through the scene on their way. A limp ragdoll does this when it next follows the animation.
        /// </summary>
        public void TeleportToAnimation()
        {
            if (followAnimation)
                _teleportPending = true;
        }

        // Restarts interpolation at the bodies' current poses, so the bones jump there instead of blending over from
        // the old pose. A ragdoll that does not follow an animation also moves its bones there at once, parents first.
        private void RestartInterpolation()
        {
            if (!IsValid || _bodyIds == null || !Jolt.IsInitialized)
                return;

            ReadBodyPoses();
            PhysicsWorld world = Jolt.PhysicsWorld;

            for (int i = 0; i < _bodyIds.Length; i++)
            {
                world.NotifyTeleported(_bodyIds[i], _bodyPositions[i], _bodyRotations[i], transformMoved: !followAnimation);

                if (!followAnimation && parts[i])
                    parts[i].transform.SetPositionAndRotation(ToVector3(_bodyPositions[i]), _bodyRotations[i]);
            }

            _handoffPending = false;
            _handoffWeight = 0f;
        }

        #endregion

        #region Drive API

        /// <summary>Moves every body kinematically to <paramref name="pose"/> over <paramref name="deltaTime"/>. The bodies should be kinematic.</summary>
        public void DriveToPoseUsingKinematics(SkeletonPose pose, float deltaTime, bool lockBodies = true)
        {
            RagdollOrThrow.DriveToPoseUsingKinematics(pose, deltaTime, lockBodies);
        }

        /// <summary>Turns on every joint motor and sets its target orientation from <paramref name="pose"/>.</summary>
        public void DriveToPoseUsingMotors(SkeletonPose pose)
        {
            RagdollOrThrow.DriveToPoseUsingMotors(pose);
        }

        /// <summary>
        /// Like <see cref="DriveToPoseUsingMotors(SkeletonPose)"/>, but also drives each joint toward the angular
        /// velocity that takes <paramref name="previousPose"/> to <paramref name="pose"/> in <paramref name="deltaTime"/>.
        /// Tracks fast animation much better.
        /// </summary>
        public void DriveToPoseUsingMotors(SkeletonPose previousPose, SkeletonPose pose, float deltaTime)
        {
            if (deltaTime <= 0f)
            {
                RagdollOrThrow.DriveToPoseUsingMotors(pose);
                return;
            }

            RagdollOrThrow.DriveToPoseUsingMotorsWithVelocity(previousPose, pose, deltaTime);
        }

        /// <summary>Turns every joint motor off, so the joints only apply their limits and friction.</summary>
        public void DisableMotors()
        {
            if (_partConstraints == null)
                return;

            for (int i = 0; i < _partConstraints.Length; i++)
            {
                SwingTwistConstraint c = _partConstraints[i];
                if (c == null)
                    continue;

                c.SwingMotorState = MotorState.Off;
                c.TwistMotorState = MotorState.Off;
            }
        }

        /// <summary>Resets the warm-start cache used by the constraint solver. Call after teleporting.</summary>
        public void ResetWarmStart()
        {
            RagdollOrThrow.ResetWarmStart();
        }

        /// <summary>Creates a pose for this ragdoll's skeleton. Dispose it when done.</summary>
        public SkeletonPose CreatePose()
        {
            if (_skeleton == null)
                throw new InvalidOperationException("Ragdoll has not been created yet.");

            SkeletonPose pose = SkeletonPose.Create();
            pose.Skeleton = _skeleton;
            return pose;
        }

        /// <summary>Fills <paramref name="pose"/> from the current world transforms of the part GameObjects.</summary>
        public void CapturePoseFromTransforms(SkeletonPose pose)
        {
            if (parts == null || _parentIndices == null)
                return;

            int count = parts.Length;
            Vector3[] positions = new Vector3[count];
            Quaternion[] rotations = new Quaternion[count];
            for (int i = 0; i < count; i++)
            {
                parts[i].transform.GetPositionAndRotation(out positions[i], out rotations[i]);
            }
            FillPose(pose, positions, rotations);
        }

        /// <summary>Fills <paramref name="pose"/> from the current body transforms.</summary>
        public void GetPose(SkeletonPose pose) => RagdollOrThrow.GetPose(pose, true);

        #endregion

        #region Animation Following

        /// <summary>
        /// Switches how the bodies follow the animation and sets the parts' motion types to match. With interpolation
        /// the bones ease over 0.1 s from what the old mode showed. Leaving <see cref="RagdollDriveMode.Simulated"/>
        /// moves the bodies straight to the animated pose instead.
        /// </summary>
        public void SetDriveMode(RagdollDriveMode mode) => ChangeDriveMode(mode, ModeChangeBlendTime);

        private void ChangeDriveMode(RagdollDriveMode mode, float handoffDuration)
        {
            RagdollDriveMode previous = driveMode;

            // Leaving a limp ragdoll teleports the bodies to the animation, and that jump is meant to be seen.
            if (previous != mode && previous != RagdollDriveMode.Simulated)
                BeginHandoff(handoffDuration);

            driveMode = mode;

            if (!IsValid || _bodyIds == null)
                return;

            BodyInterface bi = Jolt.PhysicsSystem.BodyInterface;
            for (int i = 0; i < _bodyIds.Length; i++)
            {
                MotionType authored = _authoredMotionTypes[i] == MotionType.Static ? MotionType.Dynamic : _authoredMotionTypes[i];
                MotionType target = mode switch
                {
                    RagdollDriveMode.Kinematic => MotionType.Kinematic,
                    RagdollDriveMode.Motors => i == 0 && kinematicRoot ? MotionType.Kinematic : MotionType.Dynamic,
                    _ => authored,
                };

                bi.SetMotionType(_bodyIds[i], target, Activation.Activate);
            }

            if (mode != RagdollDriveMode.Motors)
                DisableMotors();

            // When coming out of a limp ragdoll, jump straight to the animated pose instead of sweeping through the scene.
            if (previous == RagdollDriveMode.Simulated && mode != RagdollDriveMode.Simulated)
                _teleportPending = true;

            _hasPreviousPose = false;
        }

        /// <summary>Animates <see cref="PhysicsBlend"/> to <paramref name="weight"/> over <paramref name="duration"/> seconds.</summary>
        public void BlendTo(float weight, float duration)
        {
            weight = Mathf.Clamp01(weight);
            if (duration <= 0f)
            {
                physicsBlend = weight;
                _blendTarget = -1f;

                if (weight <= 0f) _useSnapshot = false;

                return;
            }

            _blendTarget = weight;
            _blendSpeed = Mathf.Abs(weight - physicsBlend) / duration;
        }

        /// <summary>Goes limp. The bodies become fully simulated and keep their current velocities, and the bones blend to the bodies.</summary>
        public void GoLimp(float blendDuration = 0.1f)
        {
            _useSnapshot = false;
            ChangeDriveMode(RagdollDriveMode.Simulated, blendDuration);
            BlendTo(1f, blendDuration);
        }

        /// <summary>
        /// Recovers from a limp ragdoll. The bones blend from the ragdoll's current pose, frozen at the call, to the
        /// animation over <paramref name="blendDuration"/>, and the bodies switch to <paramref name="driveModeAfter"/>.
        /// Move the character root to where the ragdoll lies first if the animation should continue from there.
        /// </summary>
        public void BlendToAnimation(float blendDuration = 0.5f, RagdollDriveMode driveModeAfter = RagdollDriveMode.Kinematic)
        {
            if (!IsValid)
                return;

            int count = parts.Length;
            if (_snapshotPositions == null || _snapshotPositions.Length != count)
            {
                _snapshotPositions = new Vector3[count];
                _snapshotRotations = new Quaternion[count];
            }

            // Freeze what the bones show now, which with interpolation is not the latest step's pose.
            ReadShownBodyPoses();
            Array.Copy(_shownPositions, _snapshotPositions, count);
            Array.Copy(_shownRotations, _snapshotRotations, count);

            _useSnapshot = true;
            physicsBlend = 1f;
            ChangeDriveMode(driveModeAfter, 0f);
            _handoffPending = false;
            _handoffWeight = 0f;
            BlendTo(0f, blendDuration);
        }

        private void UpdateBlend(float deltaTime)
        {
            if (_handoffWeight > 0f)
                _handoffWeight = _handoffDuration > 0f ? Mathf.MoveTowards(_handoffWeight, 0f, deltaTime / _handoffDuration) : 0f;

            if (_blendTarget < 0f)
                return;

            physicsBlend = Mathf.MoveTowards(physicsBlend, _blendTarget, _blendSpeed * deltaTime);
            if (Mathf.Approximately(physicsBlend, _blendTarget))
            {
                physicsBlend = _blendTarget;
                _blendTarget = -1f;

                if (physicsBlend <= 0f)
                    _useSnapshot = false;
            }
        }

        /// <summary>Reads the animated pose of every part bone in LateUpdate, after the Animator.</summary>
        private void CaptureAnimatedPose()
        {
            for (int i = 0; i < parts.Length; i++)
            {
                Transform t = parts[i].transform;
                t.GetPositionAndRotation(out _animPositions[i], out _animRotations[i]);
                t.GetLocalPositionAndRotation(out _animLocalPositions[i], out _animLocalRotations[i]);
            }

            _captureDeltaTime = Time.deltaTime;
            _targetVersion++;
            _hasTarget = true;
        }

        /// <summary>Writes lerp(animation, bodies, weight) onto the bones, parents first.</summary>
        private void WriteBlendedPose(float weight)
        {
            bool haveAnimation = _hasTarget && weight < 1f;

            if (!_useSnapshot)
                ReadShownBodyPoses();

            for (int i = 0; i < parts.Length; i++)
            {
                Vector3 physicsPosition = _useSnapshot ? _snapshotPositions[i] : _shownPositions[i];
                Quaternion physicsRotation = _useSnapshot ? _snapshotRotations[i] : _shownRotations[i];

                Vector3 position = physicsPosition;
                Quaternion rotation = physicsRotation;

                if (haveAnimation)
                {
                    position = Vector3.LerpUnclamped(_animPositions[i], physicsPosition, weight);
                    rotation = Quaternion.SlerpUnclamped(_animRotations[i], physicsRotation, weight);
                }

                parts[i].transform.SetPositionAndRotation(position, rotation);
            }

            _poseWritten = true;
        }

        /// <summary>
        /// Fills <c>_shownPositions</c> and <c>_shownRotations</c> with the body side of the blend for this frame.
        /// Without interpolation that is the latest step's pose. With it, the pose blended between the last two steps,
        /// with the parts that follow the animation moved onto it and any drive mode change eased out.
        /// </summary>
        private void ReadShownBodyPoses()
        {
            int count = _bodyIds.Length;
            if (!Interpolates)
            {
                ReadBodyPoses();
                for (int i = 0; i < count; i++)
                {
                    _shownPositions[i] = ToVector3(_bodyPositions[i]);
                    _shownRotations[i] = _bodyRotations[i];
                }

                return;
            }

            PhysicsWorld world = Jolt.PhysicsWorld;
            float alpha = PhysicsTransformSync.InterpolationAlpha;

            for (int i = 0; i < count; i++)
            {
                if (world.TryGetInterpolatedPose(_bodyIds[i], alpha, out float3 position, out quaternion rotation))
                {
                    _shownPositions[i] = position;
                    _shownRotations[i] = rotation;
                }
                else
                {
                    Jolt.PhysicsSystem.BodyInterface.GetPositionAndRotation(_bodyIds[i], out JoltRVec3 p, out quaternion r);
                    _shownPositions[i] = ToVector3(p);
                    _shownRotations[i] = r;
                }
            }

            if (_handoffPending)
            {
                Array.Copy(_shownPositions, _oldModePositions, count);
                Array.Copy(_shownRotations, _oldModeRotations, count);
                MoveOntoAnimation(_handoffMode, _handoffKinematicRoot, _oldModePositions, _oldModeRotations);
            }

            MoveOntoAnimation(driveMode, kinematicRoot, _shownPositions, _shownRotations);

            if (_handoffPending)
            {
                // The offset starts at what the old mode shows now, including what is left of an earlier change.
                for (int i = 0; i < count; i++)
                {
                    if (_handoffWeight > 0f)
                        AddHandoff(i, ref _oldModePositions[i], ref _oldModeRotations[i], _handoffWeight);

                    _handoffPositions[i] = _oldModePositions[i] - _shownPositions[i];
                    _handoffRotations[i] = _oldModeRotations[i] * Quaternion.Inverse(_shownRotations[i]);
                }

                _handoffPending = false;
                _handoffWeight = 1f;
            }

            if (_handoffWeight > 0f)
            {
                for (int i = 0; i < count; i++)
                    AddHandoff(i, ref _shownPositions[i], ref _shownRotations[i], _handoffWeight);
            }
        }

        private void AddHandoff(int index, ref Vector3 position, ref Quaternion rotation, float weight)
        {
            position += _handoffPositions[index] * weight;
            rotation = Quaternion.Slerp(Quaternion.identity, _handoffRotations[index], weight) * rotation;
        }

        /// <summary>
        /// Moves the parts that follow the animation in <paramref name="mode"/> onto it. Kinematic bodies are driven to
        /// the animated pose of the frame before, so their interpolated pose trails the Animator by more than a step.
        /// They show this frame's animated pose instead, which is where they are headed. With Motors and a kinematic
        /// root, the dynamic parts keep their interpolated pose relative to the root and move with the animated root,
        /// so they stay attached to it.
        /// </summary>
        private void MoveOntoAnimation(RagdollDriveMode mode, bool rootKinematic, Vector3[] positions, Quaternion[] rotations)
        {
            if (!_hasTarget)
                return;

            int count = positions.Length;
            if (mode == RagdollDriveMode.Kinematic)
            {
                Array.Copy(_animPositions, positions, count);
                Array.Copy(_animRotations, rotations, count);
                return;
            }

            if (mode != RagdollDriveMode.Motors || !rootKinematic)
                return;

            Quaternion delta = _animRotations[0] * Quaternion.Inverse(rotations[0]);
            Vector3 root = positions[0];

            for (int i = 1; i < count; i++)
            {
                positions[i] = _animPositions[0] + delta * (positions[i] - root);
                rotations[i] = delta * rotations[i];
            }

            positions[0] = _animPositions[0];
            rotations[0] = _animRotations[0];
        }

        // Remembers what the bones show before a drive mode change, so the next frame can ease from it.
        private void BeginHandoff(float duration)
        {
            if (!Interpolates || !followAnimation || duration <= 0f)
            {
                _handoffPending = false;
                _handoffWeight = 0f;
                return;
            }

            // When the mode changes twice before the next frame, the first old mode is what the bones still show.
            if (!_handoffPending)
            {
                _handoffMode = driveMode;
                _handoffKinematicRoot = kinematicRoot;
                _handoffPending = true;
            }

            _handoffDuration = duration;
        }

        // Turns interpolation on or off for every part.
        private void ApplyInterpolationMode()
        {
            _handoffPending = false;
            _handoffWeight = 0f;

            if (!IsValid || _bodyIds == null || !Jolt.IsInitialized)
                return;

            for (int i = 0; i < _bodyIds.Length; i++)
                Jolt.PhysicsWorld.SetInterpolation(_bodyIds[i], Interpolates);
        }

        /// <summary>Puts the animated local pose back before animation runs. Called from <see cref="RagdollAnimationLoop"/>.</summary>
        internal void RestoreAnimatedPose()
        {
            if (!_poseWritten || !_hasTarget || parts == null)
                return;

            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i])
                    parts[i].transform.SetLocalPositionAndRotation(_animLocalPositions[i], _animLocalRotations[i]);
            }
            _poseWritten = false;
        }

        private void OnPrePhysicsTick(float deltaTime)
        {
            if (!IsValid || !followAnimation || !_hasTarget || driveMode == RagdollDriveMode.Simulated)
                return;

            Ragdoll ragdoll = NativeObject;
            BodyInterface bi = Jolt.PhysicsSystem.BodyInterface;

            if (_teleportPending)
            {
                _teleportPending = false;
                for (int i = 0; i < _bodyIds.Length; i++)
                {
                    JoltRVec3 p = JoltMath.ToRVec3(_animPositions[i]);
                    quaternion r = _animRotations[i];
                    bi.SetPositionAndRotation(_bodyIds[i], in p, in r, Activation.Activate);
                    bi.SetLinearAndAngularVelocity(_bodyIds[i], float3.zero, float3.zero);
                    Jolt.PhysicsWorld.NotifyTeleported(_bodyIds[i], in p, in r, false);
                }

                ragdoll.ResetWarmStart();
            }

            // Several physics steps can run per frame on the same captured pose. Only rebuild it when it changed.
            if (_poseVersion != _targetVersion)
            {
                (_pose, _previousPose) = (_previousPose, _pose);
                _hasPreviousPose = _poseVersion >= 0;
                FillPose(_pose, _animPositions, _animRotations);
                _poseVersion = _targetVersion;
            }

            if (driveMode == RagdollDriveMode.Kinematic)
            {
                ragdoll.DriveToPoseUsingKinematics(_pose, deltaTime, true);
                return;
            }

            // Motors
            if (kinematicRoot)
            {
                JoltRVec3 rootPosition = JoltMath.ToRVec3(_animPositions[0]);
                quaternion rootRotation = _animRotations[0];
                bi.MoveKinematic(_bodyIds[0], in rootPosition, in rootRotation, deltaTime);
            }

            if (driveWithVelocity && _hasPreviousPose && _captureDeltaTime > 0f)
                ragdoll.DriveToPoseUsingMotorsWithVelocity(_previousPose, _pose, _captureDeltaTime);
            else
                ragdoll.DriveToPoseUsingMotors(_pose);
        }

        /// <summary>Converts the world pose per part to joint states relative to the parent part. The root offset is the root position.</summary>
        private void FillPose(SkeletonPose pose, Vector3[] positions, Quaternion[] rotations)
        {
            pose.RootOffset = JoltMath.ToRVec3(positions[0]);
            pose.SetJointTranslation(0, float3.zero);
            pose.SetJointRotation(0, rotations[0]);

            for (int i = 1; i < positions.Length; i++)
            {
                int parent = _parentIndices[i];
                Quaternion inverseParent = Quaternion.Inverse(rotations[parent]);
                pose.SetJointTranslation((uint)i, inverseParent * (positions[i] - positions[parent]));
                pose.SetJointRotation((uint)i, inverseParent * rotations[i]);
            }

            pose.CalculateJointMatrices();
        }

        private unsafe void ReadBodyPoses()
        {
            fixed (BodyID* ids = _bodyIds)
            fixed (JoltRVec3* positions = _bodyPositions)
            fixed (quaternion* rotations = _bodyRotations)
            {
                Jolt.PhysicsSystem.BodyInterface.GetPositionsAndRotations(ids, (JPH_RVec3*)positions, (JPH_Quat*)rotations, (uint)_bodyIds.Length);
            }
        }

        private static Vector3 ToVector3(in JoltRVec3 v) => new Vector3((float)v.x, (float)v.y, (float)v.z);

        private void ApplyMotorSettings()
        {
            if (_partConstraints == null || parts == null)
                return;

            for (int i = 0; i < _partConstraints.Length; i++)
            {
                SwingTwistConstraint c = _partConstraints[i];
                if (c == null || !parts[i])
                    continue;

                MotorSettings settings = motorSettings.ToNative(parts[i].MotorStrength);
                c.SwingMotorSettings = settings;
                c.TwistMotorSettings = settings;
            }
        }

        /// <summary>Re-applies the motor settings of one part after its Motor Strength changed.</summary>
        internal void ApplyMotorSettings(int partIndex)
        {
            SwingTwistConstraint c = GetPartConstraint(partIndex);
            if (c == null || !parts[partIndex])
                return;

            MotorSettings settings = motorSettings.ToNative(parts[partIndex].MotorStrength);
            c.SwingMotorSettings = settings;
            c.TwistMotorSettings = settings;
        }

        #endregion
    }
}
