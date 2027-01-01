#nullable enable
using System;
using System.Runtime.CompilerServices;
using System.Threading;
using Jolt.Physics.Configuration;
using UnityEngine;

#if JOLT_DOUBLE_PRECISION
using JoltRVec3 = Unity.Mathematics.double4;
#else
using JoltRVec3 = Unity.Mathematics.float4;
#endif

namespace Jolt.Physics
{
    /// <summary>
    /// Handler for <see cref="PhysicsSystem.OnContactValidate"/>. Runs on a physics worker thread while all bodies
    /// are locked. Return a <see cref="ValidateResult"/> to accept or reject contacts for the pair. The collision
    /// result is relative to <paramref name="baseOffset"/>. An exception is logged and the contact is accepted.
    /// </summary>
    public delegate ValidateResult ContactValidateHandler(PhysicsSystem system, in BodyID body1, in BodyID body2, JoltRVec3 baseOffset, in CollideShapeResult collisionResult);

    /// <summary>
    /// Handler for <see cref="PhysicsSystem.OnContactAdded"/>. Runs on a physics worker thread while all bodies are
    /// locked. <paramref name="settings"/> refers to Jolt's own contact settings for this contact. Changes to friction,
    /// restitution, the inverse mass and inertia scales, the sensor flag and the relative surface velocities are
    /// applied to the contact constraint. Each subscriber sees the edits of the subscribers before it.
    /// </summary>
    public delegate void ContactAddedHandler(PhysicsSystem system, in BodyID body1, in BodyID body2, in ContactManifold manifold, ref ContactSettings settings);

    /// <summary>Same contract as <see cref="ContactAddedHandler"/>, for a contact that also existed last step.</summary>
    public delegate void ContactPersistedHandler(PhysicsSystem system, in BodyID body1, in BodyID body2, in ContactManifold manifold, ref ContactSettings settings);

    /// <summary>
    /// Handler for <see cref="PhysicsSystem.OnContactRemoved"/>. Runs on a physics worker thread. When a body has
    /// already been removed from the world its argument is <see cref="Body.sFixedToWorld"/> and its shape is null.
    /// Otherwise the shape is the leaf shape that was touching.
    /// </summary>
    public delegate void ContactRemovedHandler(PhysicsSystem system, in Body body1, in Body body2, in Shape shape1, in Shape shape2);

    /// <summary>
    /// Handler for <see cref="PhysicsSystem.OnBodyActivated"/> and <see cref="PhysicsSystem.OnBodyDeactivated"/>.
    /// Can run on any thread. <paramref name="bodyUserData"/> is the body's user data value.
    /// </summary>
    public delegate void BodyActivationHandler(PhysicsSystem system, in BodyID bodyID, ulong bodyUserData);

    /// <summary>
    /// Jolt's physics world, which holds the bodies and constraints and steps the simulation. The running one is
    /// <see cref="Jolt.PhysicsSystem"/>. This part adds setup from a <see cref="JoltConfiguration"/>, managed contact
    /// and activation events, and per-body soft body contact handlers.
    /// </summary>
    public unsafe partial class PhysicsSystem
    {
        private ContactListenerEvents _contactEvents;
        private BodyActivationListenerEvents _activationEvents;
        private SoftBodyContactListenerEvents _softBodyEvents;

        // Main-thread collision and trigger callbacks such as OnJoltCollisionEnter, fed from the listener callbacks below.
        private ContactEventDispatcher? _contactDispatcher;

        // Soft body handlers by body index. The owner array holds the full BodyID so a reused slot never matches.
        private ISoftBodyContactHandler?[] _softBodyHandlers = Array.Empty<ISoftBodyContactHandler?>();
        private uint[] _softBodyHandlerOwners = Array.Empty<uint>();

        internal ContactEventDispatcher? ContactDispatcher => _contactDispatcher;

        private BodyInterface _bodyInterface;
        private BodyInterface _bodyInterfaceNoLock;

        private BodyLockInterface _bodyLockInterface;
        private BodyLockInterface _bodyLockInterfaceNoLock;

        /// <summary>
        /// The interface for creating, adding, removing and changing bodies by BodyID. Each call takes the body lock
        /// it needs, so it is safe to use from any thread outside the physics step.
        /// </summary>
        public BodyInterface BodyInterface => _bodyInterface;

        /// <summary>
        /// Like <see cref="BodyInterface"/> but takes no locks. Use it only where bodies are already locked, such as
        /// inside contact callbacks, or when nothing else touches the bodies at the same time.
        /// </summary>
        public BodyInterface BodyInterfaceNoLock => _bodyInterfaceNoLock;

        /// <summary>Gives read or write locks on single bodies, for direct access to a Body while it is locked.</summary>
        public BodyLockInterface BodyLockInterface => _bodyLockInterface;

        /// <summary>
        /// Like <see cref="BodyLockInterface"/> but the locks do nothing. Use it only where bodies are already locked,
        /// such as inside contact callbacks.
        /// </summary>
        public BodyLockInterface BodyLockInterfaceNoLock => _bodyLockInterfaceNoLock;

        /// <summary>
        /// Sets up the system from <paramref name="configuration"/>. Builds the layer tables, sets capacity, gravity
        /// and solver settings, and installs the contact, activation and soft body listeners behind the managed
        /// events. Collision messages are sent after every physics tick of the world. Call it once, right after
        /// creating the system. The physics world does this for you.
        /// </summary>
        public void Initialize(JoltConfiguration configuration)
        {
            configuration.PhysicsLayers.BuildPhysicsLayerMatrix(
                out BroadPhaseLayerInterfaceTable broadPhaseLayerInterface,
                out ObjectLayerPairFilterTable objectLayerPairFilter,
                out ObjectVsBroadPhaseLayerFilterTable objectVsBroadPhaseLayerFilter);

            /*JPH_PhysicsSystemSettings systemSettings = default;
            configuration.BuildPhysicsSystemSettings(
                &systemSettings, 
                broadPhaseLayerInterface,
                objectLayerPairFilter,
                objectVsBroadPhaseLayerFilter);

            */
            PhysicsSettings physicsSettings = default;
            configuration.BuildPhysicsSettings(&physicsSettings);

            Init(
                configuration.MaxBodies,
                configuration.NumBodyMutexes == 0 ? 0 : (uint)Mathf.Clamp(Mathf.NextPowerOfTwo((int)configuration.NumBodyMutexes), 1, 64),
                configuration.MaxBodyPairs,
                configuration.MaxContactConstraints,
                broadPhaseLayerInterface,
                objectVsBroadPhaseLayerFilter,
                objectLayerPairFilter
            );

            Gravity = configuration.Gravity;

            // The native physics system owns these tables after creation, so the managed objects can be disposed.
            broadPhaseLayerInterface.ReleaseOwnershipAndDispose();
            objectLayerPairFilter.ReleaseOwnershipAndDispose();
            objectVsBroadPhaseLayerFilter.ReleaseOwnershipAndDispose();

            PhysicsSettings = physicsSettings;
            //SetPhysicsSettings(in physicsSettings);

            // ContactListenerEvents and BodyActivationListenerEvents are the native listeners themselves.
            // Each constructs its own native object and owns its GCHandle lifetime. Do not also create a separate
            // ContactListener or BodyActivationListener wrapper. Passing the GCHandle user data as if it were a
            // native handle makes Dispose() call delete on the user data pointer, which crashes on play mode exit.
            _contactEvents    = new ContactListenerEvents();
            _activationEvents = new BodyActivationListenerEvents();

            // Subscribe to raw pointer events and convert to managed types here
            _contactEvents.OnContactValidate  += ContactValidate;
            _contactEvents.OnContactAdded     += ContactAdded;
            _contactEvents.OnContactPersisted += ContactPersisted;
            _contactEvents.OnContactRemoved   += ContactRemoved;

            _activationEvents.OnBodyActivated   += BodyActivated;
            _activationEvents.OnBodyDeactivated += BodyDeactivated;

            _softBodyEvents = new SoftBodyContactListenerEvents();
            _softBodyEvents.OnSoftBodyContactValidate += SoftBodyContactValidate;
            _softBodyEvents.OnSoftBodyContactAdded    += SoftBodyContactAdded;

            _bodyInterface = GetBodyInterface();
            _bodyInterfaceNoLock = GetBodyInterfaceNoLock();
            _bodyLockInterface = GetBodyLockInterface();
            _bodyLockInterfaceNoLock = GetBodyLockInterfaceNoLock();

            uint maxBodies = Math.Max(1u, configuration.MaxBodies);
            _softBodyHandlers = new ISoftBodyContactHandler?[maxBodies];
            _softBodyHandlerOwners = new uint[maxBodies];
            for (int i = 0; i < _softBodyHandlerOwners.Length; i++)
                _softBodyHandlerOwners[i] = ContactEventDispatcher.InvalidBodyID;

            _contactDispatcher = new ContactEventDispatcher(this, maxBodies, in physicsSettings);

            // Register the listeners with the system so Jolt actually delivers contact and
            // activation callbacks. Without this, mContactManager and mBodyManager keep their
            // default null listener and none of the events subscribed above ever fire.
            // DisposeNative clears them again before the system is destroyed.
            Native_SetContactListener(this, _contactEvents);
            Native_SetBodyActivationListener(this, _activationEvents);
            Native_SetSoftBodyContactListener(this, _softBodyEvents);

            // Collision messages go out after the step and the transform sync, like Unity's.
            PhysicsWorld.OnPostPhysicsTick += OnPostPhysicsTick;
        }

        private void OnPostPhysicsTick(float deltaTime) => DispatchContactEvents();

        /// <summary>
        /// Sends the main-thread collision and trigger callbacks, such as OnJoltCollisionEnter, for the contacts of
        /// the last <see cref="Update"/>. The world calls this after every step. Call it yourself only when you step
        /// a system manually. Main thread only.
        /// </summary>
        public void DispatchContactEvents() => _contactDispatcher?.Dispatch();

        protected override void DisposeNative()
        {
            PhysicsWorld.OnPostPhysicsTick -= OnPostPhysicsTick;

            // The world is going away, so pairs are dropped without Exit callbacks.
            _contactDispatcher?.Dispose();

            if (Handle != IntPtr.Zero)
            {
                // Ensure native system no longer references managed listener wrappers.
                Native_SetContactListener(this, null);
                Native_SetBodyActivationListener(this, null);
                Native_SetSoftBodyContactListener(this, null);
                Native_Destroy(this);
            }

            // Safe to release the native listeners once the native system is fully destroyed.
            _contactEvents.Dispose();
            _activationEvents.Dispose();
            _softBodyEvents?.Dispose();
            Array.Clear(_softBodyHandlers, 0, _softBodyHandlers.Length);

            // The filter and interface handles given to PhysicsSystem at creation appear to be owned and freed
            // by the native system teardown. Disposing them here can double free.
        }

        #region Events

        /// <summary>
        /// Called after detecting a collision between a body pair, but before calling OnContactAdded and before adding the contact constraint.
        /// If the function returns false, the contact will not be added and any other contacts between this body pair will not be processed.
        /// This function will only be called once per PhysicsSystem::Update per body pair and may not be called again the next update
        /// if a contact persists and no new contact pairs between sub shapes are found.
        /// This is a rather expensive time to reject a contact point since a lot of the collision detection has happened already, make sure you
        /// filter out the majority of undesired body pairs through the ObjectLayerPairFilter that is registered on the PhysicsSystem.
        /// Note that this callback is called when all bodies are locked, so don't use any locking functions!
        /// The order of body 1 and 2 is undefined, but when one of the two bodies is dynamic it will be body 1
        /// </summary>
        public event ContactValidateHandler? OnContactValidate;

        /// <summary>
        /// Called whenever a new contact point is detected.
        /// Note that this callback is called when all bodies are locked, so don't use any locking functions!
        /// Body 1 and 2 will be sorted such that body 1 ID less than body 2 ID, so body 1 may not be dynamic.
        /// Note that only active bodies will report contacts, as soon as a body goes to sleep the contacts between that body and all other
        /// bodies will receive an OnContactRemoved callback, if this is the case then <see cref="Body.IsActive"/> will return false during the callback.
        /// When contacts are added, the constraint solver has not run yet, so the collision impulse is unknown at that point.
        /// The velocities of inBody1 and inBody2 are the velocities before the contact has been resolved, so you can use this to
        /// estimate the collision impulse to e.g. determine the volume of the impact sound to play.
        /// </summary>
        public event ContactAddedHandler? OnContactAdded;

        /// <summary>
        /// Called whenever a contact is detected that was also detected last update.
        /// Note that this callback is called when all bodies are locked, so don't use any locking functions!
        /// Body 1 and 2 will be sorted such that body 1 ID less than body 2 ID, so body 1 may not be dynamic.
        /// </summary>
        public event ContactPersistedHandler? OnContactPersisted;

        /// <summary>
        /// Called whenever a contact was detected last update but is not detected anymore.
        /// Note that this callback is called when all bodies are locked, so don't use any locking functions!
        /// Note that we're using BodyID's since the bodies may have been removed at the time of callback.
        /// Body 1 and 2 will be sorted such that body 1 ID less than body 2 ID, so body 1 may not be dynamic.
        /// </summary>
        public event ContactRemovedHandler? OnContactRemoved;

        /// <summary>
        /// Called whenever a body activates, note this can be called from any thread so make sure your code is thread safe.
        /// At the time of the callback the body inBodyID will be locked and no bodies can be activated/deactivated from the callback.
        /// </summary>
        public event BodyActivationHandler? OnBodyActivated;

        /// <summary>
        /// Called whenever a body deactivates, note this can be called from any thread so make sure your code is thread safe.
        /// At the time of the callback the body inBodyID will be locked and no bodies can be activated/deactivated from the callback.
        /// </summary>
        public event BodyActivationHandler? OnBodyDeactivated;

        #endregion Events

        #region Listener

        /// Called after detecting a collision between a body pair, but before calling OnContactAdded and before adding the contact constraint.
        /// If the function rejects the contact, the contact will not be processed by the simulation.
        /// This is a rather expensive time to reject a contact point since a lot of the collision detection has happened already, make sure you
        /// filter out the majority of undesired body pairs through the ObjectLayerPairFilter that is registered on the PhysicsSystem.
        ///
        /// This function may not be called again the next update if a contact persists and no new contact pairs between sub shapes are found.
        ///
        /// Note that this callback is called when all bodies are locked, so don't use any locking functions! See detailed class description of ContactListener.
        ///
        /// Body 1 will have a motion type that is larger or equal than body 2's motion type (order from large to small: dynamic -> kinematic -> static). When motion types are equal, they are ordered by BodyID.
        ///
        /// The collision result (inCollisionResult) is reported relative to inBaseOffset.
        private ValidateResult ContactValidate(BodyID body1, BodyID body2, JoltRVec3* baseOffset, CollideShapeResult* collisionResult)
        {
            ContactValidateHandler? handler = OnContactValidate;
            if (handler == null)
                return ValidateResult.AcceptAllContactsForThisBodyPair;

            // An exception must not unwind into Jolt's native worker thread.
            try { return handler(this, body1, body2, *baseOffset, in *collisionResult); }
            catch (Exception ex) { Debug.LogException(ex); return ValidateResult.AcceptAllContactsForThisBodyPair; }
        }

        /// Called whenever a new contact point is detected.
        ///
        /// Note that this callback is called when all bodies are locked, so don't use any locking functions! See detailed class description of ContactListener.
        ///
        /// Body 1 and 2 will be sorted such that body 1 ID less than body 2 ID, so body 1 may not be dynamic.
        ///
        /// Note that only active bodies will report contacts, as soon as a body goes to sleep the contacts between that body and all other
        /// bodies will receive an OnContactRemoved callback, if this is the case then Body::IsActive() will return false during the callback.
        ///
        /// When contacts are added, the constraint solver has not run yet, so the collision impulse is unknown at that point.
        /// The velocities of inBody1 and inBody2 are the velocities before the contact has been resolved, so you can use this to
        /// estimate the collision impulse to e.g. determine the volume of the impact sound to play (see: EstimateCollisionResponse).
        private void ContactAdded(BodyID body1, BodyID body2, ContactManifold* manifold, ContactSettings* settings)
        {
            // Pass Jolt's settings by reference so handler edits reach the contact constraint.
            ContactAddedHandler? handler = OnContactAdded;
            if (handler != null)
            {
                try { handler(this, body1, body2, in *manifold, ref *settings); }
                catch (Exception ex) { Debug.LogException(ex); }
            }

            // Recorded after the handlers so the main-thread callbacks see their edits, for example IsSensor.
            _contactDispatcher?.RecordContact(body1, body2, manifold, settings, persisted: false);
        }

        /// Called whenever a contact is detected that was also detected last update.
        ///
        /// Note that this callback is called when all bodies are locked, so don't use any locking functions! See detailed class description of ContactListener.
        ///
        /// Body 1 and 2 will be sorted such that body 1 ID less than body 2 ID, so body 1 may not be dynamic.
        ///
        /// If the structure of the shape of a body changes between simulation steps (e.g. by adding/removing a child shape of a compound shape),
        /// it is possible that the same sub shape ID used to identify the removed child shape is now reused for a different child shape. The physics
        /// system cannot detect this, so may send a 'contact persisted' callback even though the contact is now on a different child shape. You can
        /// detect this by keeping the old shape (before adding/removing a part) around until the next PhysicsSystem::Update (when the OnContactPersisted
        /// callbacks are triggered) and resolving the sub shape ID against both the old and new shape to see if they still refer to the same child shape.
        private void ContactPersisted(BodyID body1, BodyID body2, ContactManifold* manifold, ContactSettings* settings)
        {
            ContactPersistedHandler? handler = OnContactPersisted;
            if (handler != null)
            {
                try { handler(this, body1, body2, in *manifold, ref *settings); }
                catch (Exception ex) { Debug.LogException(ex); }
            }

            _contactDispatcher?.RecordContact(body1, body2, manifold, settings, persisted: true);
        }

        /// Called whenever a contact was detected last update but is not detected anymore.
        ///
        /// You cannot access the bodies at the time of this callback because:
        /// - All bodies are locked at the time of this callback.
        /// - Some properties of the bodies are being modified from another thread at the same time.
        /// - The body may have been removed and destroyed (you'll receive an OnContactRemoved callback in the PhysicsSystem::Update after the body has been removed).
        ///
        /// Cache what you need in the OnContactAdded and OnContactPersisted callbacks and store it in a separate structure to use during this callback.
        /// Alternatively, you could just record that the contact was removed and process it after PhysicsSystem::Update.
        ///
        /// Body 1 and 2 will be sorted such that body 1 ID less than body 2 ID, so body 1 may not be dynamic.
        ///
        /// The sub shape IDs were created in the previous simulation step, so if the structure of a shape changes (e.g. by adding/removing a child shape of a compound shape),
        /// the sub shape ID may not be valid / may not point to the same sub shape anymore.
        /// If you want to know if this is the last contact between the two bodies, use PhysicsSystem::WereBodiesInContact.
        private void ContactRemoved(SubShapeIDPair* subShapePair)
        {
            _contactDispatcher?.RecordRemoved(subShapePair);

            ContactRemovedHandler? handler = OnContactRemoved;
            if (handler == null)
                return;

            try { InvokeContactRemoved(handler, *subShapePair); }
            catch (Exception ex) { Debug.LogException(ex); }
        }

        private void InvokeContactRemoved(ContactRemovedHandler handler, SubShapeIDPair p)
        {
            // Jolt's docs say the bodies are locked for the duration of this callback, so this uses the no-lock
            // body interface. Taking a real lock here would deadlock. Bodies may also have been removed already.
            // When BodyLockRead.Succeeded() is false the handler gets Body.sFixedToWorld(), so the Body argument
            // is never invalid, and a null Shape that tells it the body is gone.
            BodyLockInterface lockIface = _bodyLockInterfaceNoLock;

            using BodyLockRead b1Lock = BodyLockRead.Create(lockIface, p.Body1);
            using BodyLockRead b2Lock = BodyLockRead.Create(lockIface, p.Body2);

            Body body1 = b1Lock.Succeeded() ? b1Lock.GetBody() : Body.sFixedToWorld();
            Body body2 = b2Lock.Succeeded() ? b2Lock.GetBody() : Body.sFixedToWorld();

            Shape? shape1 = b1Lock.Succeeded() ? ResolveLeafShape(body1, p.Sub1) : null;
            Shape? shape2 = b2Lock.Succeeded() ? ResolveLeafShape(body2, p.Sub2) : null;

            handler.Invoke(this, body1, body2, shape1!, shape2!);
        }

        /// <summary>
        /// Resolves a <see cref="SubShapeID"/> against a body's shape tree to the leaf <see cref="Shape"/> it identifies.
        /// SubShapeIDs are encoded paths into a shape that may be a compound, not direct shape references.
        /// <see cref="Shape.GetLeafShape"/> walks the tree and returns the actual leaf. For non-compound shapes the
        /// leaf is the body's shape itself. The caller must already have verified that the body is valid, for example
        /// with a successful body lock.
        /// </summary>
        private static Shape? ResolveLeafShape(Body body, SubShapeID subShapeID)
        {
            Shape root = body.GetShape();
            if (root is null || root.IsNull)
                return null;

            SubShapeID remainder = default;
            return root.GetLeafShape(subShapeID, ref remainder);
        }

        private void BodyActivated(BodyID bodyID, ulong userData)
        {
            _contactDispatcher?.RecordActivated(bodyID);

            BodyActivationHandler? handler = OnBodyActivated;
            if (handler == null)
                return;

            try { handler(this, bodyID, userData); }
            catch (Exception ex) { Debug.LogException(ex); }
        }

        private void BodyDeactivated(BodyID bodyID, ulong userData)
        {
            BodyActivationHandler? handler = OnBodyDeactivated;
            if (handler == null)
                return;

            try { handler(this, bodyID, userData); }
            catch (Exception ex) { Debug.LogException(ex); }
        }

        #endregion

        #region Soft body contacts

        /// <summary>
        /// Routes Jolt's soft body contact callbacks for <paramref name="softBody"/> to <paramref name="handler"/>.
        /// They run on worker threads, see <see cref="ISoftBodyContactHandler"/>. Replaces an earlier handler of the
        /// same body. Call it on the main thread, outside the physics step.
        /// </summary>
        public void RegisterSoftBodyContactHandler(BodyID softBody, ISoftBodyContactHandler handler)
        {
            if (handler == null)
                throw new ArgumentNullException(nameof(handler));

            uint index = softBody.Id & 0x007FFFFFu;
            if (softBody.Id == ContactEventDispatcher.InvalidBodyID || index >= (uint)_softBodyHandlers.Length)
                return;

            // Handler first, then the owner that makes workers use it.
            Volatile.Write(ref _softBodyHandlerOwners[index], ContactEventDispatcher.InvalidBodyID);
            _softBodyHandlers[index] = handler;
            Volatile.Write(ref _softBodyHandlerOwners[index], softBody.Id);
        }

        /// <summary>Stops routing soft body contacts of <paramref name="softBody"/>. Call it on the main thread, outside the physics step.</summary>
        public void UnregisterSoftBodyContactHandler(BodyID softBody)
        {
            uint index = softBody.Id & 0x007FFFFFu;
            if (index >= (uint)_softBodyHandlers.Length || _softBodyHandlerOwners[index] != softBody.Id)
                return;

            Volatile.Write(ref _softBodyHandlerOwners[index], ContactEventDispatcher.InvalidBodyID);
            _softBodyHandlers[index] = null;
        }

        private ISoftBodyContactHandler? FindSoftBodyHandler(BodyID softBody)
        {
            uint index = softBody.Id & 0x007FFFFFu;
            if (index >= (uint)_softBodyHandlerOwners.Length || Volatile.Read(ref _softBodyHandlerOwners[index]) != softBody.Id)
                return null;

            return _softBodyHandlers[index];
        }

        private SoftBodyValidateResult SoftBodyContactValidate(BodyID softBody, BodyID otherBody, SoftBodyContactSettings* settings)
        {
            ISoftBodyContactHandler? handler = FindSoftBodyHandler(softBody);
            if (handler == null)
                return SoftBodyValidateResult.AcceptContact;

            try { return handler.OnSoftBodyContactValidate(softBody, otherBody, ref *settings); }
            catch (Exception ex) { Debug.LogException(ex); return SoftBodyValidateResult.AcceptContact; }
        }

        private void SoftBodyContactAdded(BodyID softBody, JPH_SoftBodyManifold* manifold)
        {
            ISoftBodyContactHandler? handler = FindSoftBodyHandler(softBody);
            if (handler == null)
                return;

            try { handler.OnSoftBodyContactAdded(softBody, manifold); }
            catch (Exception ex) { Debug.LogException(ex); }
        }

        #endregion
    }
}

/*#nullable enable
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AOT;

#if JOLT_DOUBLE_PRECISION
using JoltRVec3 = Unity.Mathematics.double4;
#else
using JoltRVec3 = Unity.Mathematics.float4;
#endif

namespace Jolt.Physics
{
    public delegate ValidateResult ContactValidateHandler(PhysicsSystem system, in Body body1, in Body body2, JoltRVec3 baseOffset, in CollideShapeResult collisionResult);

    public delegate void ContactAddedHandler(PhysicsSystem system, in Body body1, in Body body2, in ContactManifold manifold, ref ContactSettings settings);

    public delegate void ContactPersistedHandler(PhysicsSystem system, in Body body1, in Body body2, in ContactManifold manifold, ref ContactSettings settings);

    public delegate void ContactRemovedHandler(PhysicsSystem system, ref SubShapeIDPair subShapePair);

    public delegate void BodyActivationHandler(PhysicsSystem system, in BodyID bodyID, ulong bodyUserData);

    public unsafe partial class PhysicsSystem
    {
        private static readonly JPH_ContactListener_Procs _contactListener_Procs;
        private static readonly JPH_BodyActivationListener_Procs _bodyActivationListener_Procs;

        private readonly IntPtr _listenerUserData;
        private readonly ContactListener _contactListener;
        private readonly BodyActivationListener _bodyActivationListener;

        public class Settings
        {
            public uint MaxBodies { get; set; } = 10240;
            public uint NumBodyMutexes { get; set; } = 0;
            public uint MaxBodyPairs { get; set; } = 65536;
            public uint MaxContactConstraints { get; set; } = 10240;
            public ObjectLayerPairFilter? ObjectLayerPairFilter { get; set; }
            public BroadPhaseLayerInterface? BroadPhaseLayerInterface { get; set; }
            public ObjectVsBroadPhaseLayerFilter? ObjectVsBroadPhaseLayerFilter { get; set; }
        }

        static PhysicsSystem()
        {
            _contactListener_Procs = new JPH_ContactListener_Procs
            {
                OnContactValidate = &OnContactValidateCallback,
                OnContactAdded = &OnContactAddedCallback,
                OnContactPersisted = &OnContactPersistedCallback,
                OnContactRemoved = &OnContactRemovedCallback
            };
            ContactListener.SetProcs(in _contactListener_Procs);

            _bodyActivationListener_Procs = new JPH_BodyActivationListener_Procs
            {
                OnBodyActivated = &OnBodyActivatedCallback,
                OnBodyDeactivated = &OnBodyDeactivatedCallback
            };
            BodyActivationListener.SetProcs(in _bodyActivationListener_Procs);
        }

        public PhysicsSystem(Settings settings)
        {
            if (settings.ObjectLayerPairFilter == null)
                throw new ArgumentNullException(nameof(settings.ObjectLayerPairFilter));

            if (settings.BroadPhaseLayerInterface == null)
                throw new ArgumentNullException(nameof(settings.BroadPhaseLayerInterface));

            if (settings.ObjectVsBroadPhaseLayerFilter == null)
                throw new ArgumentNullException(nameof(settings.ObjectVsBroadPhaseLayerFilter));

            JPH_PhysicsSystemSettings nativeSettings = new()
            {
                maxBodies = settings.MaxBodies,
                numBodyMutexes = settings.NumBodyMutexes,
                maxBodyPairs = settings.MaxBodyPairs,
                maxContactConstraints = settings.MaxContactConstraints,
                broadPhaseLayerInterface = settings.BroadPhaseLayerInterface.As<JPH_BroadPhaseLayerInterface>(),
                objectLayerPairFilter = settings.ObjectLayerPairFilter.As<JPH_ObjectLayerPairFilter>(),
                objectVsBroadPhaseLayerFilter = settings.ObjectVsBroadPhaseLayerFilter.As<JPH_ObjectVsBroadPhaseLayerFilter>()
            };
            Handle = Native_Create(&nativeSettings);

            _listenerUserData = DelegateProxies.CreateUserData(this, true);
            _contactListener = ContactListener.Create(_listenerUserData);
            _bodyActivationListener = BodyActivationListener.Create(_listenerUserData);

            SetContactListener(_contactListener);
            SetBodyActivationListener(_bodyActivationListener);
        }

        protected override void DisposeNative()
        {
            DelegateProxies.GetUserData<PhysicsSystem>(_listenerUserData, out GCHandle gch);

            _contactListener.Destroy();
            _bodyActivationListener.Destroy();

            if (Handle != IntPtr.Zero)
                Native_Destroy(this.As<JPH_PhysicsSystem>());

            gch.Free();
        }

        #region Events

        /// <summary>
        /// Called after detecting a collision between a body pair, but before calling OnContactAdded and before adding the contact constraint.
        /// If the function returns false, the contact will not be added and any other contacts between this body pair will not be processed.
        /// This function will only be called once per PhysicsSystem::Update per body pair and may not be called again the next update
        /// if a contact persists and no new contact pairs between sub shapes are found.
        /// This is a rather expensive time to reject a contact point since a lot of the collision detection has happened already, make sure you
        /// filter out the majority of undesired body pairs through the ObjectLayerPairFilter that is registered on the PhysicsSystem.
        /// Note that this callback is called when all bodies are locked, so don't use any locking functions!
        /// The order of body 1 and 2 is undefined, but when one of the two bodies is dynamic it will be body 1
        /// </summary>
        public event ContactValidateHandler? OnContactValidate;

        /// <summary>
        /// Called whenever a new contact point is detected.
        /// Note that this callback is called when all bodies are locked, so don't use any locking functions!
        /// Body 1 and 2 will be sorted such that body 1 ID less than body 2 ID, so body 1 may not be dynamic.
        /// Note that only active bodies will report contacts, as soon as a body goes to sleep the contacts between that body and all other
        /// bodies will receive an OnContactRemoved callback, if this is the case then <see cref="Body.IsActive"/> will return false during the callback.
        /// When contacts are added, the constraint solver has not run yet, so the collision impulse is unknown at that point.
        /// The velocities of inBody1 and inBody2 are the velocities before the contact has been resolved, so you can use this to
        /// estimate the collision impulse to e.g. determine the volume of the impact sound to play.
        /// </summary>
        public event ContactAddedHandler? OnContactAdded;

        /// <summary>
        /// Called whenever a contact is detected that was also detected last update.
        /// Note that this callback is called when all bodies are locked, so don't use any locking functions!
        /// Body 1 and 2 will be sorted such that body 1 ID less than body 2 ID, so body 1 may not be dynamic.
        /// </summary>
        public event ContactPersistedHandler? OnContactPersisted;

        /// <summary>
        /// Called whenever a contact was detected last update but is not detected anymore.
        /// Note that this callback is called when all bodies are locked, so don't use any locking functions!
        /// Note that we're using BodyID's since the bodies may have been removed at the time of callback.
        /// Body 1 and 2 will be sorted such that body 1 ID less than body 2 ID, so body 1 may not be dynamic.
        /// </summary>
        public event ContactRemovedHandler? OnContactRemoved;

        /// <summary>
        /// Called whenever a body activates, note this can be called from any thread so make sure your code is thread safe.
        /// At the time of the callback the body inBodyID will be locked and no bodies can be activated/deactivated from the callback.
        /// </summary>
        public event BodyActivationHandler? OnBodyActivated;

        /// <summary>
        /// Called whenever a body deactivates, note this can be called from any thread so make sure your code is thread safe.
        /// At the time of the callback the body inBodyID will be locked and no bodies can be activated/deactivated from the callback.
        /// </summary>
        public event BodyActivationHandler? OnBodyDeactivated;

        #endregion Events

        #region ContactListener

        [MonoPInvokeCallback(typeof(ContactValidateHandler))]
        private static ValidateResult OnContactValidateCallback(IntPtr context, JPH_Body* body1, JPH_Body* body2, JoltRVec3* baseOffset, CollideShapeResult* collisionResult)
        {
            PhysicsSystem listener = DelegateProxies.GetUserData<PhysicsSystem>(context, out _);

            if (listener.OnContactValidate != null)
            {
                return (ValidateResult)listener.OnContactValidate!(
                    listener, 
                    NativeHandleCache.FromHandle((IntPtr)body1, (handle) => new Body(handle))!,
                    NativeHandleCache.FromHandle((IntPtr)body2, (handle) => new Body(handle))!,
                    *baseOffset, 
                    *collisionResult);
            }

            return ValidateResult.AcceptAllContactsForThisBodyPair;
        }

        [MonoPInvokeCallback(typeof(ContactAddedHandler))]
        private static void OnContactAddedCallback(IntPtr context, JPH_Body* body1, JPH_Body* body2, JPH_ContactManifold* manifold, ContactSettings* settings)
        {
            PhysicsSystem listener = DelegateProxies.GetUserData<PhysicsSystem>(context, out _);

            listener.OnContactAdded?.Invoke(
                listener,
                NativeHandleCache.FromHandle((IntPtr)body1, (handle) => new Body(handle))!,
                NativeHandleCache.FromHandle((IntPtr)body2, (handle) => new Body(handle))!,
                NativeHandleCache.FromHandle((IntPtr)manifold, (handle) => new ContactManifold(handle))!,
                ref *settings
            );
        }

        [MonoPInvokeCallback(typeof(ContactPersistedHandler))]
        private static void OnContactPersistedCallback(IntPtr context, JPH_Body* body1, JPH_Body* body2, JPH_ContactManifold* manifold, ContactSettings* settings)
        {
            PhysicsSystem listener = DelegateProxies.GetUserData<PhysicsSystem>(context, out _);

            listener.OnContactPersisted?.Invoke(
                listener,
                NativeHandleCache.FromHandle<Body>((IntPtr)body1, (handle) => new Body(handle))!,
                NativeHandleCache.FromHandle<Body>((IntPtr)body2, (handle) => new Body(handle))!,
                NativeHandleCache.FromHandle((IntPtr)manifold, (handle) => new ContactManifold(handle))!,
                ref *settings
            );
        }

        [MonoPInvokeCallback(typeof(ContactRemovedHandler))]
        private static void OnContactRemovedCallback(IntPtr context, SubShapeIDPair* subShapePair)
        {
            PhysicsSystem listener = DelegateProxies.GetUserData<PhysicsSystem>(context, out _);

            listener.OnContactRemoved?.Invoke(listener, ref Unsafe.AsRef<SubShapeIDPair>(subShapePair));
        }

        #endregion ContactListener

        #region BodyActivationListener

        [MonoPInvokeCallback(typeof(BodyActivationHandler))]
        private static void OnBodyActivatedCallback(IntPtr context, BodyID bodyID, ulong bodyUserData)
        {
            PhysicsSystem listener = DelegateProxies.GetUserData<PhysicsSystem>(context, out _);
            listener.OnBodyActivated?.Invoke(listener, bodyID, bodyUserData);
        }

        [MonoPInvokeCallback(typeof(BodyActivationHandler))]
        private static void OnBodyDeactivatedCallback(IntPtr context, BodyID bodyID, ulong bodyUserData)
        {
            PhysicsSystem listener = DelegateProxies.GetUserData<PhysicsSystem>(context, out _);
            listener.OnBodyDeactivated?.Invoke(listener, bodyID, bodyUserData);
        }

        #endregion BodyActivationListener
    }
}*/