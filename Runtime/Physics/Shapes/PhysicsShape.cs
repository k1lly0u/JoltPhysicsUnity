using System;
using System.Collections.Generic;
using Jolt.Physics.Characters;
using Unity.Mathematics;
using Unity.Mathematics.Geometry;
using UnityEngine;
using UnityEngine.Pool;

#if JOLT_DOUBLE_PRECISION
using JoltRMat44 = Unity.Mathematics.double4x4;
#else
using JoltRMat44 = Unity.Mathematics.float4x4;
#endif

namespace Jolt.Physics
{
    /// <summary>
    /// Base class for all shapes, the collision volume of a body.
    ///
    /// A shape is pure, immutable geometry with no world position of its own. Shapes are created
    /// on demand. The first consumer, such as a body, a character, a compound or a collision query, calls
    /// <see cref="GetOrCreateShape"/>, which builds the native shape and any shapes it depends on.
    ///
    /// The consumer places the shape. A body uses its own transform, a <see cref="CompoundPhysicsShape"/>
    /// reads each child's transform, and the decorator shapes apply an explicit offset. Leaf shapes are
    /// always raw geometry at the origin.
    ///
    /// <para>Like a Unity Collider without a Rigidbody, a shape that no body, character, ragdoll,
    /// compound or decorator uses becomes an implicit static collider. At Start it gets a static body of
    /// its own at its Transform, see <see cref="FromStaticBodyID"/>. Disabling the shape removes that body
    /// from the world, enabling it adds it back, and moving the Transform from script moves the body. Changing the
    /// Transform scale rebuilds the body's shape before the next physics step. The check runs in the transform
    /// sync's read job, so it stays cheap with many static colliders. Only this shape's own Transform is watched.
    /// The child placements of a <see cref="CompoundPhysicsShape"/> are baked into the compound when it is built.</para>
    /// https://jrouwe.github.io/JoltPhysics/class_shape.html
    /// </summary>
    [JoltDocs("class_shape.html")]
    [JoltSource("Physics/Collision/Shape/Shape.h")]
    [JoltWraps("Shape", "ShapeSettings")]
    public abstract class PhysicsShape : NativeBehaviour<Shape>, IBodyTransformSync
    {
        #region Fields

        [SerializeField, Tooltip("User-defined 64-bit value carried by this shape for game-side bookkeeping.")]
        private ulong userData;

        [SerializeField, Tooltip("Surface material with friction, bounciness and how they combine, like Collider.sharedMaterial. Empty uses the body's friction and restitution. Only convex, plane and mesh shapes have a surface that uses it. A mesh can also set one material per submesh.")]
        private PhysicsMaterialAsset material;

        #endregion

        #region Private Fields

        // Implicit static body of a shape with no consumer. Invalid when the shape has none.
        private BodyID _staticBodyID = JoltBodyIDs.Invalid;
        private int _staticBodyGeneration;
        private Vector3 _staticBuiltScale = Vector3.one; // Transform scale the implicit static body's shape was built with.

        // Consumers that reference this shape without being on its GameObject or an ancestor, such as a body's
        // explicitly assigned shape. Any claim keeps the shape from becoming an implicit static collider.
        private int _claimCount;
        private PhysicsBody _claimingBody;

        private bool _started;

        #endregion

        #region Properties

        /// <summary>True once this shape's native object has been created.</summary>
        public bool HasShape => IsValid;

        /// <summary>
        /// Surface material of this shape, like <c>Collider.sharedMaterial</c>. The native shape takes it when it is built,
        /// so a change made after that applies the next time the shape is built. Edits to the asset's values apply at once.
        /// </summary>
        public PhysicsMaterialAsset Material
        {
            get => material;
            set => material = value;
        }

        /// <summary>True for shapes that carry a surface material, which are convex, plane and mesh shapes. Decorators and compounds do not.</summary>
        public virtual bool SupportsMaterial => false;

        /// <summary>
        /// The material that decides this shape's surface. That is its own <see cref="Material"/>, or for a decorator
        /// the material of the shape it wraps. Null when there is none. Bodies take their friction and restitution from it.
        /// </summary>
        public PhysicsMaterialAsset SurfaceMaterial
        {
            get
            {
                PhysicsShape shape = this;
                for (int depth = 0; shape && depth < 16; depth++)
                {
                    if (shape.SupportsMaterial)
                        return shape.material;

                    shape = GetDecoratorInner(shape);
                }
                return null;
            }
        }

        /// <summary>The native material to pass to the shape settings, or null for Jolt's default when no material is set.</summary>
        protected CustomPhysicsMaterial NativeMaterial => material ? material.NativeMaterial : null;

        /// <summary>
        /// True if another <see cref="PhysicsShape"/> on the same GameObject wraps this one as its inner shape.
        /// The decorators are RotatedTranslated, Scaled and OffsetCenterOfMass. This finds the outermost shape of
        /// a decorator chain stacked on one GameObject. Runtime compound gathering and inspector drawing only take
        /// outermost shapes, since the decorators reach the inner shapes themselves.
        /// </summary>
        public bool IsConsumedByDecoratorSibling()
        {
            using (ListPool<PhysicsShape>.Get(out List<PhysicsShape> shapes))
            {
                GetComponents(shapes);
                foreach (PhysicsShape other in shapes)
                {
                    if (other != this && GetDecoratorInner(other) == this)
                        return true;
                }
            }
            return false;
        }

        /// <summary>
        /// True if a RotatedTranslated, Scaled or OffsetCenterOfMass decorator on this GameObject or on an
        /// ancestor wraps this shape. Such a shape is built only through that decorator.
        /// </summary>
        public bool IsConsumedByDecorator()
        {
            using (ListPool<PhysicsShape>.Get(out List<PhysicsShape> shapes))
            {
                for (Transform t = transform; t; t = t.parent)
                {
                    t.GetComponents(shapes);
                    foreach (PhysicsShape other in shapes)
                    {
                        if (other != this && GetDecoratorInner(other) == this)
                            return true;
                    }
                }
            }
            return false;
        }

        /// <summary>True when this shape is the outermost shape of its decorator stack.</summary>
        public bool IsOutermost => !IsConsumedByDecorator();

        /// <summary>
        /// The compound that gathers this shape. That is another compound on the same GameObject, or else the nearest
        /// ancestor compound when no GameObject in between has a shape, since the compound's gather stops there.
        /// Null when no compound gathers it, or when a decorator sibling wraps it and the compound reaches it through that.
        /// </summary>
        public CompoundPhysicsShape FindGatheringCompound()
        {
            if (IsConsumedByDecoratorSibling())
                return null;

            using (ListPool<PhysicsShape>.Get(out List<PhysicsShape> shapes))
            {
                GetComponents(shapes);
                foreach (PhysicsShape other in shapes)
                {
                    if (other != this && other is CompoundPhysicsShape sibling)
                        return sibling;
                }

                for (Transform t = transform.parent; t; t = t.parent)
                {
                    t.GetComponents(shapes);
                    if (shapes.Count == 0)
                        continue;

                    foreach (PhysicsShape other in shapes)
                    {
                        if (other is CompoundPhysicsShape compound)
                            return compound;
                    }
                    return null;
                }
            }
            return null;
        }

        /// <summary>
        /// The body this shape belongs to, like <c>Collider.attachedRigidbody</c>. That is the body that was assigned
        /// this shape explicitly, or else the nearest <see cref="RigidPhysicsBody"/> on this GameObject or an ancestor.
        /// Null for an implicit static collider and for a shape no body uses.
        /// </summary>
        // ReSharper disable once InconsistentNaming
        public PhysicsBody attachedBody
        {
            get
            {
                if (HasStaticBody)
                    return null;

                if (_claimCount > 0 && _claimingBody)
                    return _claimingBody;

                return GetComponentInParent<RigidPhysicsBody>(true);
            }
        }

        /// <summary>
        /// The convex radius in metres that shapes with rounded edges use, 0.05, the same as Jolt's default. Jolt keeps
        /// a thin rounded shell of this size around convex shapes to make collision cheaper and more stable.
        /// </summary>
        protected const float DefaultConvexRadius = 0.05f;

        // Shapes are created on demand by their consumers, not in Awake.
        protected sealed override bool DeferNativeCreation => true;

        /// <summary>The native shape, throwing if it cannot be created.</summary>
        private Shape ShapeOrThrow => GetOrCreateShape()
            ?? throw new InvalidOperationException($"{GetType().Name} on '{name}': shape could not be created (is Jolt initialized?).");

        private static BodyInterface BI => Jolt.PhysicsSystem.BodyInterface;

        #endregion

        #region Unity Lifecycle

        /// <summary>
        /// Decides whether this shape needs an implicit static body of its own, which happens when no body, compound
        /// or character uses it. Overrides must call base.
        /// </summary>
        protected virtual void Start()
        {
            _started = true;
            RefreshImplicitCollider();
        }

        protected override void OnEnable()
        {
            base.OnEnable();

            if (_started)
                RefreshImplicitCollider();

            NotifyOwnerShapesChanged();
        }

        protected override void OnDisable()
        {
            base.OnDisable();

            if (HasStaticBody)
                RemoveStaticBodyFromWorld();

            NotifyOwnerShapesChanged();
        }

        protected override void OnDestroy()
        {
            PendingRefresh.Remove(this);
            DestroyStaticBody();
            base.OnDestroy();
        }

        private void OnTransformParentChanged()
        {
            // Re-parented under or out of a body, compound or character.
            if (_started)
                QueueColliderRefresh(this);

            NotifyOwnerShapesChanged();
        }

        #endregion

        #region Scene Gizmos

        // Most shapes are drawn by the editor's JoltSceneDraw and JoltShapeRenderer in Editor/Drawing. The
        // OnDrawGizmosSelected hook below remains for the mesh, convex hull and height field shapes, which still
        // draw with Gizmos.DrawWireMesh and DrawWireCube. Once those move to an edge extraction path, this region
        // can be removed.

        private void OnDrawGizmosSelected()
        {
            Color previousColor = Gizmos.color;
            Gizmos.color = new Color(0.20f, 0.85f, 1.0f, 1.0f);
            DrawGizmosSelected();
            Gizmos.color = previousColor;
        }

        /// <summary>
        /// Draws this shape's gizmo while it is selected. Gizmos.color is already set. Override it for shapes the
        /// editor's shape drawing does not cover, such as meshes and height fields.
        /// </summary>
        protected virtual void DrawGizmosSelected()
        {
        }

        /// <summary>Runs <paramref name="draw"/> with Gizmos.matrix set to <paramref name="matrix"/>, then restores the previous matrix.</summary>
        protected static void WithGizmosMatrix(Matrix4x4 matrix, Action draw)
        {
            Matrix4x4 previous = Gizmos.matrix;
            Gizmos.matrix = matrix;
            draw();
            Gizmos.matrix = previous;
        }

        #endregion

        #region Native Factory

        /// <summary>
        /// Returns this shape's native Jolt <see cref="Shape"/>, creating it and anything it depends on
        /// on first access. Returns null only if Jolt is not initialized yet.
        /// </summary>
        public Shape GetOrCreateShape() => GetOrCreateNative();

        protected sealed override Shape NativeCreate()
        {
            Shape shape = CreateShape();
            if (shape == null)
                return null;

            shape.UserData = userData;
            // Register so hit lookups by SubShapeID in PhysicsTrace can map a leaf Jolt shape back to its
            // PhysicsShape component. The last writer wins, but native handles are unique for a shape's
            // lifetime, so two PhysicsShapes should never share one.
            ByShapeHandle[shape.Handle] = this;
            return shape;
        }

        protected override void NativeEnable()
        {
            // Shapes are immutable data objects. OnEnable handles the implicit static body.
        }

        protected override void NativeDisable()
        {
            // Shapes are immutable data objects. OnDisable handles the implicit static body.
        }

        protected override void NativeDestroy()
        {
            if (NativeObject != null)
                ByShapeHandle.Remove(NativeObject.Handle);

            NativeObject?.Dispose();
        }

        #endregion

        #region Shape-handle Registry

        // Keyed by the native Shape handle. PhysicsTrace resolves a SubShapeID to a PhysicsShape by walking
        // to the leaf with Shape.GetLeafShape and looking up the leaf's handle here.
        private static readonly Dictionary<IntPtr, PhysicsShape> ByShapeHandle = new();

        // Implicit static bodies keyed by raw BodyID.
        private static readonly Dictionary<uint, PhysicsShape> ByStaticBodyId = new();

        // Shapes whose implicit collider state must be re-evaluated at the next physics step.
        private static readonly HashSet<PhysicsShape> PendingRefresh = new();

        static PhysicsShape()
        {
            Jolt.OnShutdown += () =>
            {
                ByShapeHandle.Clear();
                ByStaticBodyId.Clear();
                PendingRefresh.Clear();
            };
        }

        /// <summary>
        /// Resolves a native Jolt <see cref="Shape"/> handle back to the Unity
        /// <see cref="PhysicsShape"/> component that created it. Returns null when the registry does not
        /// know the handle, for example a shape built natively outside the components, or a temporary
        /// cast shape made inside <see cref="PhysicsTrace"/>.
        /// </summary>
        public static PhysicsShape FromShapeHandle(IntPtr handle)
        {
            return ByShapeHandle.TryGetValue(handle, out PhysicsShape shape) ? shape : null;
        }

        /// <summary>
        /// Resolves the <see cref="BodyID"/> of an implicit static body back to the shape that owns it. Such a
        /// body belongs to a shape with no body, like a Unity Collider without a Rigidbody. Returns null for any
        /// other body, which <see cref="PhysicsBody.FromBodyID"/> resolves, and for an invalid or unknown id.
        /// Main thread only.
        /// </summary>
        public static PhysicsShape FromStaticBodyID(BodyID id)
        {
            if (id.Id == JoltBodyIDs.InvalidValue)
                return null;

            return ByStaticBodyId.TryGetValue(id.Id, out PhysicsShape shape) && shape ? shape : null;
        }

        #endregion

        #region Implicit Static Collider

        /// <summary>True while this shape owns an implicit static body in the running world.</summary>
        public bool HasStaticBody => _staticBodyID.Id != JoltBodyIDs.InvalidValue && PhysicsWorld.IsCurrentGeneration(_staticBodyGeneration);

        /// <summary>The implicit static body of this shape, or an invalid id when it has none.</summary>
        public BodyID StaticBodyID => HasStaticBody ? _staticBodyID : JoltBodyIDs.Invalid;

        BodyID IBodyTransformSync.BodyID => StaticBodyID;

        /// <summary>
        /// True when a body, character, ragdoll, compound or decorator builds this shape, so it gets no implicit
        /// static body. The rules follow Unity's collider ownership, where anything under a body belongs to it.
        /// </summary>
        public bool IsUsedByConsumer()
        {
            if (_claimCount > 0)
                return true;

            if (IsConsumedByDecorator())
                return true;

            if (FindGatheringCompound())
                return true;

            for (Transform t = transform; t; t = t.parent)
            {
                if (t.TryGetComponent(out RigidPhysicsBody _)) return true;

                if (t.TryGetComponent(out PhysicsCharacterBase _)) return true;

                if (t.TryGetComponent(out PhysicsRagdoll _)) return true;

                if (t.TryGetComponent(out PhysicsRagdollPart _)) return true;
            }

            return false;
        }

        /// <summary>Re-evaluates whether this shape should own an implicit static body, and adds, removes or destroys it.</summary>
        internal void RefreshImplicitCollider()
        {
            if (!_started || !Jolt.IsInitialized || !this)
                return;

            // A body left over from a world that is gone. Forget it without touching the new world.
            if (_staticBodyID.Id != JoltBodyIDs.InvalidValue && !PhysicsWorld.IsCurrentGeneration(_staticBodyGeneration))
                ForgetStaticBody();

            if (IsUsedByConsumer())
            {
                DestroyStaticBody();
                return;
            }

            if (!enabled || !gameObject.activeInHierarchy)
            {
                RemoveStaticBodyFromWorld();
                return;
            }

            if (HasStaticBody)
                AddStaticBodyToWorld();
            else
                CreateStaticBody();
        }

        private void CreateStaticBody()
        {
            Shape shape;
            try
            {
                shape = GetOrCreateShape();
            }
            catch (Exception ex)
            {
                Debug.LogException(ex, this);
                return;
            }

            if (shape == null)
                return;

            Vector3 scale = transform.lossyScale;
            Shape placed = PhysicsShapeBuilder.ApplyScale(shape, scale, this);
            transform.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);

            PhysicsWorld world = Jolt.PhysicsWorld;
            uint layer = world.Configuration ? world.Configuration.DefaultStaticLayer : 0;
            PhysicsBody.WarnIfLayerCollidesWithNothing(layer, this);

            BodyID id;
            using (BodyCreationSettings settings = BodyCreationSettings.Create(placed, JoltMath.ToRVec3(position), rotation, MotionType.Static, layer))
            {
                PhysicsMaterialAsset surface = SurfaceMaterial;
                if (surface)
                {
                    settings.Friction = surface.Friction;
                    settings.Restitution = surface.Bounciness;
                }

                id = BI.CreateBody(settings);
            }

            if (!ReferenceEquals(placed, shape))
                placed.Dispose(); // The body holds its own reference.

            if (id.Id == JoltBodyIDs.InvalidValue)
            {
                Debug.LogWarning($"[Jolt] Could not create the static collider for '{name}': the world is out of bodies (raise Max Bodies in the Jolt configuration).", this);
                return;
            }

            _staticBodyID = id;
            _staticBodyGeneration = world.Generation;
            _staticBuiltScale = scale;
            ByStaticBodyId[id.Id] = this;

            BI.AddBody(id, Activation.DontActivate);
            world.RegisterBody(this, BodySyncMode.Static, false);
            world.WatchStaticScale(this, true);
        }

        private void AddStaticBodyToWorld()
        {
            if (!HasStaticBody)
                return;

            BodyID id = _staticBodyID;
            if (!BI.IsAdded(id))
            {
                // Pick up Transform moves made while the shape was disabled.
                transform.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
                BI.SetPositionAndRotation(id, JoltMath.ToRVec3(position), rotation, Activation.DontActivate);
                BI.AddBody(id, Activation.DontActivate);
            }

            Jolt.PhysicsWorld.RegisterBody(this, BodySyncMode.Static, false);
            Jolt.PhysicsWorld.WatchStaticScale(this, true);
            RebuildStaticShapeIfScaled(); // Scale changes made while the shape was disabled.
        }

        private void RemoveStaticBodyFromWorld()
        {
            if (!HasStaticBody)
                return;

            Jolt.PhysicsWorld.UnregisterBody(this);
            if (BI.IsAdded(_staticBodyID))
                PhysicsBody.RemoveAndWakeNeighbours(_staticBodyID);
        }

        private void DestroyStaticBody()
        {
            if (_staticBodyID.Id == JoltBodyIDs.InvalidValue)
                return;

            if (!HasStaticBody)
            {
                ForgetStaticBody();
                return;
            }

            BodyID id = _staticBodyID;
            Jolt.PhysicsWorld.UnregisterBody(this);

            if (BI.IsAdded(id))
                PhysicsBody.RemoveAndWakeNeighbours(id);

            BI.DestroyBody(id);

            ForgetStaticBody();
        }

        private void ForgetStaticBody()
        {
            if (ByStaticBodyId.TryGetValue(_staticBodyID.Id, out PhysicsShape owner) && owner == this)
                ByStaticBodyId.Remove(_staticBodyID.Id);

            _staticBodyID = JoltBodyIDs.Invalid;
            _staticBodyGeneration = 0;
        }

        /// <summary>Rebuilds the implicit static bodies whose Transform scale changed. Called by <see cref="PhysicsWorld"/> before each step.</summary>
        internal static void RebuildScaledStaticColliders(List<BodyID> ids)
        {
            for (int i = 0; i < ids.Count; i++)
            {
                PhysicsShape shape = FromStaticBodyID(ids[i]);
                if (shape)
                    shape.RebuildStaticShapeIfScaled();
            }
        }

        // Gives the implicit static body a shape with the current Transform scale and wakes the bodies around it.
        // The body keeps its pose, like RigidPhysicsBody does when it rebuilds on a scale change.
        private void RebuildStaticShapeIfScaled()
        {
            if (!HasStaticBody)
                return;

            Vector3 scale = transform.lossyScale;
            Vector3 built = _staticBuiltScale;
            float tolerance = 1e-5f * Mathf.Max(1f, Mathf.Max(Mathf.Abs(built.x), Mathf.Max(Mathf.Abs(built.y), Mathf.Abs(built.z))));

            if (Mathf.Abs(scale.x - built.x) <= tolerance && Mathf.Abs(scale.y - built.y) <= tolerance && Mathf.Abs(scale.z - built.z) <= tolerance)
                return;

            Shape shape = GetOrCreateShape();
            if (shape == null)
                return;

            Shape placed = PhysicsShapeBuilder.ApplyScale(shape, scale, this);
            BodyID id = _staticBodyID;
            bool added = BI.IsAdded(id);
            MinMaxAABB before = default;
            bool hadBounds = added && PhysicsBody.TryGetBounds(id, out before);

            BI.SetShape(id, placed, false, Activation.DontActivate);
            if (!ReferenceEquals(placed, shape))
                placed.Dispose(); // The body holds its own reference.

            _staticBuiltScale = scale;

            if (!added)
                return;

            // Bodies resting on or against it must notice that it grew or shrank.
            BI.InvalidateContactCache(id);
            if (hadBounds)
                PhysicsBody.WakeBodiesIn(before);

            if (PhysicsBody.TryGetBounds(id, out MinMaxAABB after))
                PhysicsBody.WakeBodiesIn(after);
        }

        /// <summary>Re-evaluates <paramref name="shape"/>'s implicit collider at the next physics step.</summary>
        internal static void QueueColliderRefresh(PhysicsShape shape)
        {
            if (shape)
                PendingRefresh.Add(shape);
        }

        /// <summary>Applies queued implicit collider changes. Called by <see cref="PhysicsWorld"/> before each step.</summary>
        internal static void FlushPendingColliderUpdates()
        {
            if (PendingRefresh.Count == 0)
                return;

            using (ListPool<PhysicsShape>.Get(out List<PhysicsShape> pending))
            {
                pending.AddRange(PendingRefresh);
                PendingRefresh.Clear();

                foreach (PhysicsShape shape in pending)
                {
                    if (shape)
                        shape.RefreshImplicitCollider();
                }
            }
        }

        /// <summary>
        /// Called when a body, character or ragdoll was created at <paramref name="owner"/> after the shapes under it
        /// started. Those shapes now belong to it and drop their implicit static bodies.
        /// </summary>
        internal static void RefreshCollidersUnder(Component owner)
        {
            if (!owner || owner is not (PhysicsBody or PhysicsCharacterBase or PhysicsRagdoll))
                return;

            using (ListPool<PhysicsShape>.Get(out List<PhysicsShape> shapes))
            {
                owner.GetComponentsInChildren(true, shapes);
                foreach (PhysicsShape shape in shapes)
                {
                    if (shape._staticBodyID.Id != JoltBodyIDs.InvalidValue)
                        shape.RefreshImplicitCollider();
                }
            }
        }

        /// <summary>Called when a body that used the shapes under <paramref name="owner"/> is gone. Re-evaluates them at the next step.</summary>
        internal static void QueueCollidersUnder(Component owner)
        {
            if (!owner)
                return;

            using (ListPool<PhysicsShape>.Get(out List<PhysicsShape> shapes))
            {
                owner.GetComponentsInChildren(true, shapes);
                foreach (PhysicsShape shape in shapes)
                    QueueColliderRefresh(shape);
            }
        }

        /// <summary>Marks this shape as used by <paramref name="body"/>, which references it explicitly.</summary>
        internal void AddClaim(PhysicsBody body)
        {
            _claimCount++;
            _claimingBody = body;

            if (_staticBodyID.Id != JoltBodyIDs.InvalidValue)
                RefreshImplicitCollider();
        }

        /// <summary>Releases a claim made with <see cref="AddClaim"/>.</summary>
        internal void RemoveClaim(PhysicsBody body)
        {
            if (_claimCount <= 0)
                return;

            _claimCount--;
            if (_claimingBody == body)
                _claimingBody = null;

            if (_claimCount == 0)
                QueueColliderRefresh(this);
        }

        // A gathered child shape was enabled or disabled, so the body above rebuilds its automatic compound.
        private void NotifyOwnerShapesChanged()
        {
            if (!Jolt.IsInitialized)
                return;

            RigidPhysicsBody body = GetComponentInParent<RigidPhysicsBody>(true);
            if (body)
                body.QueueShapeRebuild();
        }

        #endregion

        #region Outermost Shapes

        /// <summary>
        /// The first shape on <paramref name="gameObject"/> that no decorator wraps, which is the outermost shape of its
        /// decorator stack. Null when there is none. Use this instead of <c>GetComponent&lt;PhysicsShape&gt;()</c>, which
        /// can return the inner shape of a decorator.
        /// </summary>
        public static PhysicsShape GetOutermostShape(GameObject gameObject)
        {
            if (!gameObject)
                return null;

            using (ListPool<PhysicsShape>.Get(out List<PhysicsShape> shapes))
            {
                gameObject.GetComponents(shapes);
                foreach (PhysicsShape shape in shapes)
                {
                    if (!shape.IsConsumedByDecorator())
                        return shape;
                }
            }
            return null;
        }

        /// <summary>Adds every shape on <paramref name="gameObject"/> that no decorator wraps to <paramref name="results"/>.</summary>
        public static void GetOutermostShapes(GameObject gameObject, List<PhysicsShape> results)
        {
            if (!gameObject || results == null)
                return;

            using (ListPool<PhysicsShape>.Get(out List<PhysicsShape> shapes))
            {
                gameObject.GetComponents(shapes);
                foreach (PhysicsShape shape in shapes)
                {
                    if (!shape.IsConsumedByDecorator())
                        results.Add(shape);
                }
            }
        }

        /// <summary>The shape a decorator wraps, or null when <paramref name="shape"/> is not a decorator.</summary>
        internal static PhysicsShape GetDecoratorInner(PhysicsShape shape) => shape switch
        {
            RotatedTranslatedPhysicsShape rt => rt.InnerShape,
            ScaledPhysicsShape s => s.InnerShape,
            OffsetCenterOfMassPhysicsShape o => o.InnerShape,
            _ => null,
        };

        #endregion

        #region Factory

        /// <summary>Builds the raw native shape at the origin. Implemented by each concrete shape.</summary>
        protected abstract Shape CreateShape();

        /// <summary>Returns <paramref name="shape"/> when settings built it without error. Otherwise logs the error, disposes it and returns null.</summary>
        protected T CheckCreated<T>(T shape, string error) where T : Shape
        {
            if (shape != null && string.IsNullOrEmpty(error))
                return shape;

            Debug.LogError($"{GetType().Name} on '{name}' creation failed: {error}", this);
            shape?.Dispose();
            return null;
        }

        #endregion

        #region Shape API

        /// <summary>Casts a ray against this shape and returns true on the first hit.</summary>
        public bool CastRay(in float3 origin, in float3 direction, out RayCastResult hit)
        {
            hit = default;

            Shape shape = GetOrCreateShape();
            if (shape == null)
                return false;

            RayCast ray = new RayCast { Origin = origin, Direction = direction };
            return shape.CastRay(in ray, ref hit);
        }

        /// <summary>Casts a ray against this shape using custom ray cast settings and a collector buffer.</summary>
        public uint CastRayAll(in float3 origin, in float3 direction, RayCastSettings rayCastSettings, ShapeFilter shapeFilter, Span<RayCastResult> resultBuffer)
        {
            Shape shape = GetOrCreateShape();
            if (shape == null)
                return 0;

            RayCast ray = new RayCast { Origin = origin, Direction = direction };
            return shape.CastRay(in ray, in rayCastSettings, shapeFilter, resultBuffer);
        }

        /// <summary>Tests whether a point lies inside this shape.</summary>
        public uint CollidePoint(in float3 point, ShapeFilter shapeFilter, Span<CollidePointResult> resultBuffer)
        {
            Shape shape = GetOrCreateShape();
            if (shape == null)
                return 0;

            return shape.CollidePoint(point, shapeFilter, resultBuffer);
        }

        /// <summary>Returns the local center of mass offset.</summary>
        public float3 GetCenterOfMass() => ShapeOrThrow.GetCenterOfMass();

        /// <summary>Returns the inner radius used by support functions.</summary>
        public float GetInnerRadius() => ShapeOrThrow.GetInnerRadius();

        /// <summary>Returns the leaf shape for a sub-shape id.</summary>
        public unsafe Shape GetLeafShape(SubShapeID subShapeID, SubShapeID* remainder)
        {
            SubShapeID outRemainder = default;
            Shape shape = ShapeOrThrow.GetLeafShape(subShapeID, ref outRemainder);

            if (remainder != null)
            {
                *remainder = outRemainder;
            }

            return shape;
        }

        /// <summary>Returns local-space axis-aligned bounds of this shape.</summary>
        public MinMaxAABB GetLocalBounds() => ShapeOrThrow.GetLocalBounds();

        /// <summary>Returns mass properties computed for this shape.</summary>
        public MassProperties GetMassProperties() => ShapeOrThrow.GetMassProperties();

        /// <summary>Returns material associated with the given sub-shape id.</summary>
        public PhysicsMaterial GetMaterial(SubShapeID subShapeID) => ShapeOrThrow.GetMaterial(subShapeID);

        /// <summary>Returns the Jolt shape subtype.</summary>
        public ShapeSubType GetSubType() => ShapeOrThrow.GetSubType();

        /// <summary>Returns recursive sub-shape id bit count used for id packing.</summary>
        public uint GetSubShapeIDBitsRecursive() => ShapeOrThrow.GetSubShapeIDBitsRecursive();

        /// <summary>Gets supporting face vertices for the given direction.</summary>
        public unsafe void GetSupportingFace(SubShapeID subShapeID, in float3 direction, in float3 scale, in float4x4 centerOfMassTransform, ref float3 outVertices, uint* ioCount)
            => ShapeOrThrow.GetSupportingFace(subShapeID, direction, scale, centerOfMassTransform, ref outVertices, ioCount);

        /// <summary>Gets the local-space surface normal at a local-space position on a sub-shape.</summary>
        public float3 GetSurfaceNormal(SubShapeID subShapeID, in float3 localPosition) => ShapeOrThrow.GetSurfaceNormal(subShapeID, in localPosition);

        /// <summary>Returns the top-level Jolt shape type. This is not <see cref="object.GetType"/>.</summary>
        public ShapeType GetShapeType() => ShapeOrThrow.GetType();

        /// <summary>Returns the total volume of this shape.</summary>
        public float GetVolume() => ShapeOrThrow.GetVolume();

        /// <summary>Computes world-space bounds using center of mass transform and scale.</summary>
        public MinMaxAABB GetWorldSpaceBounds(in JoltRMat44 centerOfMassTransform, in float3 scale)
            => ShapeOrThrow.GetWorldSpaceBounds(centerOfMassTransform, scale);

        /// <summary>Returns true if a scale vector is valid for this shape.</summary>
        public bool IsValidScale(in float3 scale) => ShapeOrThrow.IsValidScale(scale);

        /// <summary>Adjusts an invalid scale into the nearest valid scale for this shape.</summary>
        public float3 MakeScaleValid(in float3 scale) => ShapeOrThrow.MakeScaleValid(scale);

        /// <summary>Returns true if this shape can only be used on static bodies.</summary>
        public bool MustBeStatic() => ShapeOrThrow.MustBeStatic();

        #endregion
    }
}
