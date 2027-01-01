using System;
using System.Collections.Generic;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Base class for all constraint MonoBehaviour wrappers.
    /// Constraints connect bodies together, or attach a body to the static world, and limit their relative motion.
    ///
    /// <para>The native constraint is created as soon as its bodies exist. That is in Awake, in Start, or before the
    /// next physics step when a body is created later. Enabling or disabling the component enables or disables the
    /// constraint.</para>
    /// https://jrouwe.github.io/JoltPhysics/class_constraint.html
    /// </summary>
    [DefaultExecutionOrder(100)]
    [JoltDocs("class_constraint.html")]
    [JoltSource("Physics/Constraints/Constraint.h")]
    [JoltWraps("Constraint")]
    public abstract class PhysicsConstraint : NativeBehaviour<Constraint>
    {
        #region Shared Settings

        /// <summary>
        /// Solver priority of this constraint. Constraints with a higher priority are solved later, so they win over
        /// lower priority ones. Defaults to 0.
        /// </summary>
        [Header("Solver")]
        [SerializeField, Tooltip("Priority used by the solver when ordering constraints. Constraints with higher priority are solved later, allowing them to override lower-priority ones.")]
        protected uint constraintPriority;

        /// <summary>Number of velocity solver iterations for this constraint. 0 uses the physics system default.</summary>
        [SerializeField, Tooltip("Override the number of velocity solver iterations for this constraint. 0 uses the system default.")]
        protected uint numVelocityStepsOverride;

        /// <summary>Number of position solver iterations for this constraint. 0 uses the physics system default.</summary>
        [SerializeField, Tooltip("Override the number of position solver iterations for this constraint. 0 uses the system default.")]
        protected uint numPositionStepsOverride;

        /// <summary>Size of this constraint when the Jolt debug renderer draws it. Defaults to 1.</summary>
        [SerializeField, Tooltip("Size used when drawing this constraint with the debug renderer.")]
        protected float drawConstraintSize = 1.0f;

        /// <summary>A 64 bit value of your own that the native constraint carries. Jolt does not use it.</summary>
        [SerializeField, Tooltip("User-defined 64-bit value carried by this constraint for game-side bookkeeping.")]
        protected ulong userData;

        #endregion

        #region State

        // Set when creation failed for a reason that retrying cannot fix. The error is logged once.
        private bool _creationFailed;

        // Constraints that are waiting for their bodies or need per step work such as validation and break checks.
        private static readonly List<PhysicsConstraint> Tracked = new();
        private bool _tracked;

        // This is not a static constructor because PhysicsWorld clears its tick events at SubsystemRegistration on
        // every play mode entry and whenever Jolt.Shutdown or Reinitialize disposes a world. So subscribe once per
        // play session and again every time a new world starts. AfterAssembliesLoaded runs after that clear, also
        // without a domain reload.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        private static void SubscribeToJolt()
        {
            Jolt.OnShutdown -= OnJoltShutdown;
            Jolt.OnInitialized -= SubscribeToWorldTicks;
            Jolt.OnShutdown += OnJoltShutdown;
            Jolt.OnInitialized += SubscribeToWorldTicks;
            SubscribeToWorldTicks();
        }

        private static void SubscribeToWorldTicks()
        {
            PhysicsWorld.OnPrePhysicsTick -= PrePhysicsTick;
            PhysicsWorld.OnPhysicsTick -= PostPhysicsTick;
            PhysicsWorld.OnPrePhysicsTick += PrePhysicsTick;
            PhysicsWorld.OnPhysicsTick += PostPhysicsTick;
        }

        #endregion

        #region Properties

        /// <summary>The native constraint. Throws an InvalidOperationException when it has not been created yet.</summary>
        protected Constraint ConstraintOrThrow => IsValid ? NativeObject : throw new InvalidOperationException($"{GetType().Name} on '{name}': the native constraint has not been created yet.");

        /// <summary>True while the native constraint exists.</summary>
        public bool HasConstraint => IsValid;

        /// <summary>The native constraint. Throws when it has not been created yet. Check <see cref="HasConstraint"/> first.</summary>
        public Constraint Constraint => ConstraintOrThrow;

        /// <summary>True when the constraint exists, is enabled and at least one of its bodies is awake.</summary>
        public bool IsActive => IsValid && NativeObject.IsActive();

        /// <summary>
        /// Solver priority of this constraint. Constraints with a higher priority are solved later, so they win over
        /// lower priority ones. Applies to a running constraint at once.
        /// </summary>
        public uint ConstraintPriority
        {
            get => constraintPriority;
            set
            {
                constraintPriority = value;
                if (IsValid) NativeObject.ConstraintPriority = value;
            }
        }

        /// <summary>
        /// Number of velocity solver iterations for this constraint. 0 uses the physics system default. Raise it
        /// for a stiffer constraint. Applies to a running constraint at once.
        /// </summary>
        public uint NumVelocityStepsOverride
        {
            get => numVelocityStepsOverride;
            set
            {
                numVelocityStepsOverride = value;
                if (IsValid) NativeObject.NumVelocityStepsOverride = value;
            }
        }

        /// <summary>
        /// Number of position solver iterations for this constraint. 0 uses the physics system default. Raise it to
        /// reduce drift. Applies to a running constraint at once.
        /// </summary>
        public uint NumPositionStepsOverride
        {
            get => numPositionStepsOverride;
            set
            {
                numPositionStepsOverride = value;
                if (IsValid) NativeObject.NumPositionStepsOverride = value;
            }
        }

        /// <summary>A 64 bit value of your own that the native constraint carries. Jolt does not use it.</summary>
        public ulong UserData
        {
            get => userData;
            set
            {
                userData = value;
                if (IsValid) NativeObject.UserData = value;
            }
        }

        /// <summary>Returns the native constraint as <typeparamref name="T"/>, or null when it does not exist.</summary>
        protected T NativeAs<T>() where T : Constraint => IsValid ? NativeObject as T : null;

        #endregion

        #region Unity Lifecycle

        // Creation is driven here instead of NativeBehaviour.Awake so a constraint can wait for its bodies.
        protected override bool DeferNativeCreation => true;

        protected override void Awake()
        {
            base.Awake();
            TryCreateNative();
        }

        /// <summary>
        /// Tries again to create the native constraint, for bodies that were created after this Awake. Overrides
        /// must call base.Start.
        /// </summary>
        protected virtual void Start()
        {
            TryCreateNative();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            Untrack();
        }

        /// <summary>
        /// In play mode, sends Inspector edits straight to the running constraint through
        /// <see cref="ApplyRuntimeSettings"/>. Overrides must call base.OnValidate to keep that.
        /// </summary>
        protected virtual void OnValidate()
        {
            // Inspector edits in play mode go straight to the running constraint.
            if (Application.isPlaying && IsValid && Jolt.IsInitialized)
                ApplyRuntimeSettings();
        }

        #endregion

        #region Native Factory

        protected override Constraint NativeCreate()
        {
            Constraint constraint = CreateConstraint();
            if (constraint == null)
                return null;

            constraint.ConstraintPriority = constraintPriority;
            constraint.NumVelocityStepsOverride = numVelocityStepsOverride;
            constraint.NumPositionStepsOverride = numPositionStepsOverride;
            constraint.UserData = userData;

            // Awake runs for disabled components too. OnEnable enables the constraint later.
            constraint.Enabled = enabled;

            Jolt.PhysicsSystem.AddConstraint(constraint);
            return constraint;
        }

        protected override void OnPostCreate()
        {
            base.OnPostCreate();

            if (NeedsPhysicsStepCallbacks)
                Track();
            else
                Untrack();

            OnConstraintCreated();
        }

        protected override void NativeEnable()
        {
            ConstraintOrThrow.Enabled = true;
        }

        protected override void NativeDisable()
        {
            ConstraintOrThrow.Enabled = false;
        }

        protected override void NativeDestroy()
        {
            Constraint constraint = ConstraintOrThrow;
            Jolt.PhysicsSystem.RemoveConstraint(constraint);

            // The generated wrapper has no native destructor because there is no JPH_Constraint_Destroy, so drop
            // the reference that *_Create returned here. Disposing without ownership keeps this correct if one is added.
            constraint.Release();
            constraint.ReleaseOwnershipAndDispose();
        }

        #endregion

        #region Creation

        /// <summary>Result of <see cref="GetCreateReadiness"/>.</summary>
        protected enum CreateReadiness
        {
            /// <summary>Everything needed exists, so create now.</summary>
            Ready,

            /// <summary>Something, usually a body, is not created yet. Retry before the next physics step.</summary>
            Waiting,

            /// <summary>Retrying will not help. Stop and log the error when one is given.</summary>
            Invalid,
        }

        /// <summary>Override to delay creation until dependencies such as bodies exist.</summary>
        protected virtual CreateReadiness GetCreateReadiness(out string error)
        {
            error = null;
            return CreateReadiness.Ready;
        }

        /// <summary>
        /// Creates the native constraint now if it can be. Called on Awake, Start and before every physics step
        /// while the constraint is waiting. Returns true when the constraint exists afterwards.
        /// </summary>
        protected bool TryCreateNative()
        {
            if (IsValid)
                return true;

            if (!this || !Jolt.IsInitialized || _creationFailed || !CanCreateNow())
                return false;

            switch (GetCreateReadiness(out string error))
            {
                case CreateReadiness.Waiting:
                    Track();
                    return false;

                case CreateReadiness.Invalid:
                    _creationFailed = true;
                    Untrack();

                    if (error != null)
                        Debug.LogError($"[Jolt] {GetType().Name} on '{name}': {error}", this);

                    return false;
            }

            try
            {
                GetOrCreateNative();
            }
            catch (Exception ex)
            {
                _creationFailed = true;
                Debug.LogException(ex, this);
            }

            if (!IsValid)
            {
                Untrack();
                return false;
            }

            return true;
        }

        /// <summary>Extra gate checked before creation, so that a broken constraint stays down. True by default.</summary>
        protected virtual bool CanCreateNow() => true;

        /// <summary>Removes the native constraint, if there is one, without destroying the component.</summary>
        protected void DestroyNative()
        {
            if (IsValid && Jolt.IsInitialized)
                NativeDestroy();
        }

        /// <summary>
        /// Destroys and re-creates the native constraint from the current settings. Use it after changing a
        /// setting that a running constraint cannot pick up, which is anything not exposed as a runtime property.
        /// </summary>
        public virtual void RecreateConstraint()
        {
            DestroyNative();
            _creationFailed = false;
            TryCreateNative();
        }

        /// <summary>Applies the shared creation settings. These are the enabled state, priority, step overrides, draw size and user data.</summary>
        protected void ApplyCommonSettings(ConstraintSettings settings)
        {
            settings.Enabled = enabled;
            settings.ConstraintPriority = constraintPriority;
            settings.NumVelocityStepsOverride = numVelocityStepsOverride;
            settings.NumPositionStepsOverride = numPositionStepsOverride;
            settings.DrawConstraintSize = drawConstraintSize;
            settings.UserData = userData;
        }

        /// <summary>
        /// Pushes every setting a running constraint can change, such as limits, motors, springs and friction, to the
        /// native constraint. Called after Inspector edits in play mode.
        /// </summary>
        protected virtual void ApplyRuntimeSettings()
        {
            Constraint constraint = NativeObject;
            constraint.ConstraintPriority = constraintPriority;
            constraint.NumVelocityStepsOverride = numVelocityStepsOverride;
            constraint.NumPositionStepsOverride = numPositionStepsOverride;
            constraint.UserData = userData;
            constraint.DrawConstraintSize = drawConstraintSize;
        }

        /// <summary>Called right after the native constraint has been created and added to the world.</summary>
        protected virtual void OnConstraintCreated()
        {
        }

        #endregion

        #region Physics Step

        /// <summary>True when the constraint needs <see cref="OnPrePhysicsStep"/> and <see cref="OnPostPhysicsStep"/> while it exists.</summary>
        protected virtual bool NeedsPhysicsStepCallbacks => false;

        /// <summary>Main thread, before each physics step, while the constraint exists and is tracked.</summary>
        protected virtual void OnPrePhysicsStep()
        {
        }

        /// <summary>Main thread, right after each physics step, while the constraint exists and is tracked.</summary>
        protected virtual void OnPostPhysicsStep(float deltaTime)
        {
        }

        private void Track()
        {
            if (_tracked)
                return;

            _tracked = true;
            Tracked.Add(this);
        }

        /// <summary>
        /// Stops the per step callbacks and creation retries for this constraint. Does nothing when it is not tracked.
        /// </summary>
        protected void Untrack()
        {
            if (!_tracked)
                return;

            _tracked = false;
            Tracked.Remove(this);
        }

        private static void PrePhysicsTick(float deltaTime)
        {
            for (int i = Tracked.Count - 1; i >= 0; i--)
            {
                if (i >= Tracked.Count)
                    continue;

                PhysicsConstraint constraint = Tracked[i];
                if (!constraint)
                {
                    Tracked.RemoveAt(i);
                    continue;
                }

                try
                {
                    if (constraint.IsValid)
                        constraint.OnPrePhysicsStep();

                    // Waiting for bodies, or dropped by OnPrePhysicsStep because a body went away.
                    if (!constraint.IsValid)
                        constraint.TryCreateNative();
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex, constraint);
                }
            }
        }

        private static void PostPhysicsTick(float deltaTime)
        {
            for (int i = Tracked.Count - 1; i >= 0; i--)
            {
                if (i >= Tracked.Count)
                    continue;

                PhysicsConstraint constraint = Tracked[i];
                if (!constraint || !constraint.IsValid)
                    continue;

                try
                {
                    constraint.OnPostPhysicsStep(deltaTime);
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex, constraint);
                }
            }
        }

        private static void OnJoltShutdown()
        {
            foreach (PhysicsConstraint constraint in Tracked)
                if (constraint)
                    constraint._tracked = false;

            Tracked.Clear();
        }

        #endregion

        #region Factory

        /// <summary>
        /// Builds the native constraint from the serialized settings. The base class then applies the shared
        /// settings and adds it to the physics system. Return null when it cannot be created.
        /// </summary>
        protected abstract Constraint CreateConstraint();

        #endregion
    }
}
