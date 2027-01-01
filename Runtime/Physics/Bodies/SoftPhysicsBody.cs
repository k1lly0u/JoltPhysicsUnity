using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

#if JOLT_DOUBLE_PRECISION
using JoltRMat44 = Unity.Mathematics.double4x4;
#else
using JoltRMat44 = Unity.Mathematics.float4x4;
#endif

namespace Jolt.Physics
{
    /// <summary>
    /// Deformable physics body built from a triangle mesh. Jolt simulates the mesh as a particle system where each
    /// vertex is a point mass, and edge, shear, bend, long range attachment, volume and skin constraints hold the
    /// particles together. Use it for cloth, banners, flags, soft volumes, jelly, and balloons with
    /// <see cref="Pressure"/>.
    ///
    /// <para>
    /// The topology comes from <c>Source Mesh</c>, then the <c>Skin Source</c> renderer's mesh, then the
    /// GameObject's <see cref="MeshFilter"/>. The mesh must be marked Read/Write. Vertices that share a position,
    /// such as on UV seams and hard edges, are welded into one particle so the surface does not tear apart. The
    /// render mesh keeps its own vertices and reads the welded particle positions back.
    /// </para>
    ///
    /// <para>
    /// Pinned vertices have infinite mass. Pick them by vertex color alpha, world or local boxes, or explicit
    /// indices. With a <c>Pin Anchor</c> the pinned vertices follow that transform, like a flag on a moving pole.
    /// With a <c>Skin Source</c>, an animated <see cref="SkinnedMeshRenderer"/>, every vertex is attached to the
    /// skinned pose and may move at most <c>Skin Max Distance</c> away from it, the way Unity's Cloth uses max
    /// distance. Vertex color alpha can scale that distance per vertex.
    /// </para>
    ///
    /// <para>
    /// The live mesh is written once per rendered frame from a single batched read of all particle positions,
    /// only when a physics step ran. Contacts with rigid bodies are reported through
    /// <see cref="ContactsUpdated"/> and the Unity-style collision messages.
    /// </para>
    ///
    /// https://jrouwe.github.io/JoltPhysics/class_soft_body_motion_properties.html
    /// </summary>
    [AddComponentMenu("Jolt/Body/Soft Body")]
    [JoltSource("Physics/SoftBody/SoftBodySharedSettings.h")]
    [JoltWraps("Body", "SoftBodyCreationSettings", "SoftBodySharedSettings")]
    [RequireComponent(typeof(MeshFilter))]
    [RequireComponent(typeof(MeshRenderer))]
    [HelpURL(JoltDocumentation.ComponentsUrl + "SoftPhysicsBody.html")]
    public partial class SoftPhysicsBody : PhysicsBody
    {
        // Jolt adds a soft body's accumulated force to the particles in the body's local frame in
        // SoftBodyMotionProperties::IntegratePositions, so rotate world-space forces into it.
        protected override float3 ToNativeForce(in float3 force)
            => IsValid ? math.mul(math.inverse(BI.GetRotation(BodyID)), force) : force;

        #region Body Creation Settings

        [Header("Soft Body Source")]
        [SerializeField, Tooltip("Mesh used to build the soft body. Must be Read/Write enabled. If empty, the Skin Source mesh is used, then the MeshFilter's mesh.")]
        private Mesh sourceMesh;

        [SerializeField, Tooltip("Merge vertices that share a position, such as on UV seams and hard edges, into one simulated particle. Without this, Unity meshes with seams fall apart and closed meshes leak pressure.")]
        private bool weldVertices = true;

        [SerializeField, Min(0f), ShowIf(nameof(weldVertices)), Tooltip("Vertices closer than this distance in meters, after scale, are welded together.")]
        private float weldTolerance = 0.0001f;

        [SerializeField, Min(0f), Tooltip("Inverse mass in 1/kg of every particle. 0 pins the particle, lower is heavier, and 1 gives 1 kg per particle.")]
        private float vertexInverseMass = 1.0f;

        [Header("Constraints")]
        [SerializeField, Tooltip("Generate edge, shear, bend and LRA constraints from the mesh faces. Turn off only if you add constraints yourself in OnBuildSharedSettings.")]
        private bool createConstraints = true;

        [SerializeField, Min(0f), ShowIf(nameof(createConstraints)), Tooltip("Edge compliance against stretching, the inverse of stiffness. 0 cannot stretch. Try 1e-4 for stretchy cloth.")]
        private float constraintCompliance;

        [SerializeField, Min(0f), ShowIf(nameof(createConstraints)), Tooltip("Shear compliance for the diagonal edges added across quads. 0 is rigid in shear.")]
        private float shearCompliance;

        [SerializeField, ShowIf(nameof(createConstraints)), Tooltip("Bend constraint type. None folds freely, Distance is cheap, and Dihedral is angle based and the most accurate for cloth.")]
        private BendType bendType = BendType.Distance;

        [SerializeField, Min(0f), ShowIf(nameof(createConstraints)), Tooltip("Bend compliance. 0 resists folding fully and larger values fold more easily.")]
        private float bendCompliance = 0.001f;

        [SerializeField, Range(0f, 45f), ShowIf(nameof(createConstraints)), Tooltip("Shear edges are added when two triangles form a quad within this angle tolerance in degrees.")]
        private float shearAngleTolerance = 8f;

        [SerializeField, ShowIf(nameof(createConstraints)), Tooltip("Long range attachment keeps every free particle within its rest distance of the nearest pinned particle, which stops hanging cloth from stretching. Needs pinned vertices.")]
        private LRAType lraType = LRAType.None;

        [SerializeField, Min(1f), ShowIf(nameof(createConstraints)), Tooltip("LRA slack. 1.01 lets a particle get 1% farther from its pinned anchor than in the rest pose.")]
        private float lraMaxDistanceMultiplier = 1.0f;

        [SerializeField, Tooltip("Add volume constraints where every face forms a tetrahedron with an extra particle at the mesh center. Keeps closed meshes like jelly from collapsing without using pressure.")]
        private bool volumeConstraints;

        [SerializeField, Min(0f), ShowIf(nameof(volumeConstraints)), Tooltip("Volume compliance. 0 preserves the volume exactly.")]
        private float volumeCompliance;

        [Header("Pinning")]
        [SerializeField, Tooltip("How to choose the pinned, immovable vertices at creation.")]
        private PinMode pinMode = PinMode.None;

        [SerializeField, Range(0f, 1f), ShowIf(nameof(pinMode), PinMode.VertexColorAlpha), Tooltip("Vertices whose vertex color alpha is <= this value are pinned.")]
        private float pinColorAlphaThreshold;

        [SerializeField, ShowIf(nameof(pinMode), PinMode.WorldBounds), Tooltip("Vertices whose world position at creation lies inside this box are pinned.")]
        private Bounds pinWorldBounds = new Bounds(Vector3.zero, Vector3.one);

        [SerializeField, ShowIf(nameof(pinMode), PinMode.LocalBoxes), Tooltip("Boxes in this GameObject's local space. Vertices inside any box are pinned. Use two boxes to pin two corners.")]
        private Bounds[] pinLocalBoxes = Array.Empty<Bounds>();

        [SerializeField, ShowIf(nameof(pinMode), PinMode.Explicit), Tooltip("Mesh vertex indices to pin.")]
        private int[] pinExplicitIndices = Array.Empty<int>();

        [SerializeField, HideIf(nameof(skinSource)), Tooltip("Optional. Pinned vertices follow this transform every step instead of staying at their creation position, like a flag on a moving pole or a curtain on a moving train.")]
        private Transform pinAnchor;

        [Header("Skinning")]
        [SerializeField, Tooltip("Animated SkinnedMeshRenderer this cloth follows. Its bind pose mesh, bones, bind poses and bone weights drive the skin constraints. Put the soft body on a separate GameObject.")]
        private SkinnedMeshRenderer skinSource;

        [SerializeField, Min(0f), ShowIf(nameof(skinSource)), Tooltip("How far in meters a vertex may move away from its skinned position. 0 is fully skinned.")]
        private float skinMaxDistance = 0.1f;

        [SerializeField, ShowIf(nameof(skinSource)), Tooltip("Scale each vertex's max distance by its vertex color alpha. Paint 0 where the cloth is sewn on and 1 where it hangs free.")]
        private bool maxDistanceFromVertexColor;

        [SerializeField, ShowIf(nameof(skinSource)), Tooltip("Stop vertices from passing behind the skinned surface into the body, using a sphere behind each skinned vertex.")]
        private bool enableBackStop;

        [SerializeField, Min(0f), ShowIf(nameof(enableBackStop)), Tooltip("How far behind the skinned position, along its normal, a vertex may go. Must be less than the max distance to have an effect.")]
        private float backStopDistance = 0.02f;

        [SerializeField, Min(0.001f), ShowIf(nameof(enableBackStop)), Tooltip("Radius of the back stop sphere. A larger radius gives a flatter back stop.")]
        private float backStopRadius = 1f;

        [SerializeField, ShowIf(nameof(skinSource)), Tooltip("Disable the source SkinnedMeshRenderer so only the simulated cloth is drawn.")]
        private bool hideSkinSource = true;

        [Header("Soft Body")]
        [SerializeField, Tooltip("Treat faces as double sided for collision.")]
        private bool facesDoubleSided;

        [SerializeField, Tooltip("Bake the body's initial rotation into the vertices and use identity rotation. Slightly more accurate for static-world setups.")]
        private bool makeRotationIdentity;

        [SerializeField, Min(1u), Tooltip("Solver iterations per step. More iterations are stiffer and stretch less but cost more CPU.")]
        private uint numIterations = 5;

        [SerializeField, Min(0f), Tooltip("Internal pressure as n·R·T. Non-zero turns a closed mesh into a balloon. Try 1000 to 5000 for a 1 m sphere.")]
        private float pressure;

        [SerializeField, Tooltip("Move the body and this GameObject with the particles' center each step. Turn off for soft bodies hanging from a fixed point.")]
        private bool updatePosition = true;

        [SerializeField, Min(0f), Tooltip("Collision radius around each particle.")]
        private float vertexRadius = 0.01f;

        [Header("Rigid Body Interaction")]
        [SerializeField, Min(0f), Tooltip("Scales the soft body particles' inverse mass in contacts. At 0 the particles act as if infinitely heavy, so they push rigid bodies but are not pushed.")]
        private float softBodyInverseMassScale = 1f;

        [SerializeField, Min(0f), Tooltip("Scales the other body's inverse mass in contacts. At 0 the soft body cannot push rigid bodies.")]
        private float otherBodyInverseMassScale = 1f;

        [SerializeField, Min(0f), Tooltip("Scales the other body's inverse inertia in contacts. At 0 the soft body cannot spin rigid bodies.")]
        private float otherBodyInverseInertiaScale = 1f;

        [SerializeField, Tooltip("Report contacts but do not resolve them, so the soft body passes through like a trigger.")]
        private bool contactsAsSensor;

        [SerializeField, Tooltip("Collect per-vertex contacts each step and raise ContactsUpdated and the collision messages. Costs one native call per particle per touching body.")]
        private bool reportContacts = true;

        [Header("Rendering")]
        [SerializeField, Tooltip("UpdateMeshFilter clones the source mesh onto the MeshFilter and writes the simulated positions to it.")]
        private MeshRenderMode renderMode = MeshRenderMode.None;

        [SerializeField, ShowIf(nameof(renderMode), MeshRenderMode.UpdateMeshFilter), Tooltip("Recalculate normals after each update.")]
        private bool recalculateNormals = true;

        [SerializeField, ShowIf(nameof(renderMode), MeshRenderMode.UpdateMeshFilter), Tooltip("Recalculate bounds after each update, which culling needs.")]
        private bool recalculateBounds = true;

        #endregion

        #region Private Fields

        private SoftBodyMotionProperties _softBodyMotionProperties;

        // Built alongside the shared settings. Maps each render mesh vertex to its particle.
        private int[] _renderToSim;
        private int _simVertexCount;      // Particles that come from the mesh, without the volume center.
        private int _totalVertexCount;    // All particles in the body.
        private float[] _initialInvMass;  // Per particle, used by UnpinVertex.
        private float3[] _simPositions;   // Scratch buffer for batched reads.

        // Live mesh.
        private Mesh _renderMeshInstance;
        private MeshFilter _meshFilter;
        private Vector3[] _renderVertexBuffer;
        private Mesh _originalMeshForRestore;
        private bool _meshDirty;

        private bool _subscribedToTicks;

        #endregion

        #region Public Enums

        /// <summary>How pinned vertices with inverse mass 0 are chosen at creation.</summary>
        public enum PinMode
        {
            /// <summary>No vertices are pinned.</summary>
            None = 0,
            /// <summary>Pin vertices whose vertex color alpha is at or below the threshold.</summary>
            VertexColorAlpha = 1,
            /// <summary>Pin vertices whose world position at creation lies inside <c>Pin World Bounds</c>.</summary>
            WorldBounds = 2,
            /// <summary>Pin vertices whose mesh index is in <c>Pin Explicit Indices</c>.</summary>
            Explicit = 3,
            /// <summary>Pin vertices inside any of the <c>Pin Local Boxes</c>, given in local space.</summary>
            LocalBoxes = 4,
        }

        /// <summary>How the visual mesh is updated.</summary>
        public enum MeshRenderMode
        {
            /// <summary>Leave the MeshFilter's mesh in its rest pose.</summary>
            None = 0,
            /// <summary>Clone the source mesh and write the simulated positions to it each frame a step ran.</summary>
            UpdateMeshFilter = 1,
        }

        #endregion

        #region Properties

        public override bool ShouldSyncTransform => UpdatePosition;

        /// <summary>Live <see cref="SoftBodyMotionProperties"/> for this body. Null until the body exists.</summary>
        public SoftBodyMotionProperties MotionProperties
        {
            get
            {
                if (_softBodyMotionProperties != null && !_softBodyMotionProperties.IsNull)
                    return _softBodyMotionProperties;

                if (!IsValid)
                    return null;

                // Body.GetMotionProperties always wraps the base type, so the soft body cast would fail. Take the raw
                // handle from the base wrapper and wrap it again as the derived type. The base wrapper does not own
                // the handle, so disposing it only clears its cache entry. The object belongs to the body, so the new
                // wrapper does not own it either.
                MotionProperties baseProps = GetMotionProperties();
                if (baseProps == null || baseProps.IsNull)
                    return null;

                IntPtr handle = baseProps.Handle;
                baseProps.Dispose();

                _softBodyMotionProperties = new SoftBodyMotionProperties(handle, ownsHandle: false);
                return _softBodyMotionProperties;
            }
        }

        /// <summary>
        /// When true, the body and this GameObject move with the center of the particles every step. Turn it off for a soft
        /// body that hangs from a fixed point. On by default and applies live.
        /// </summary>
        public bool UpdatePosition
        {
            get => updatePosition;
            set
            {
                if (value == updatePosition)
                    return;

                updatePosition = value;

                if (IsValid)
                {
                    SoftBodyMotionProperties motionProperties = MotionProperties;
                    if (motionProperties != null)
                        motionProperties.UpdatePosition = value;

                    RefreshTransformSync();
                }
            }
        }

        /// <summary>Solver iterations per step. Applies live.</summary>
        public uint NumIterations
        {
            get => numIterations;
            set
            {
                numIterations = value < 1 ? 1 : value;
                if (MotionProperties != null) MotionProperties.NumIterations = numIterations;
            }
        }

        /// <summary>Internal pressure for balloons. Applies live and wakes the body.</summary>
        public float Pressure
        {
            get => pressure;
            set
            {
                pressure = Mathf.Max(0f, value);
                if (MotionProperties == null) return;

                MotionProperties.Pressure = pressure;
                Jolt.PhysicsSystem.BodyInterface.ActivateBody(BodyID);
            }
        }

        /// <summary>Per-particle collision radius. Applies live.</summary>
        public float VertexRadius
        {
            get => vertexRadius;
            set
            {
                vertexRadius = Mathf.Max(0f, value);
                if (MotionProperties != null) MotionProperties.VertexRadius = vertexRadius;
            }
        }

        /// <summary>Whether faces are double sided for collision. Applies live.</summary>
        public bool FacesDoubleSided
        {
            get => facesDoubleSided;
            set
            {
                facesDoubleSided = value;
                if (MotionProperties != null) MotionProperties.FacesDoubleSided = value;
            }
        }

        /// <summary>Turns all skin constraints on or off. Applies live.</summary>
        public bool EnableSkinConstraints
        {
            get => MotionProperties?.EnableSkinConstraints ?? false;
            set { if (MotionProperties != null) MotionProperties.EnableSkinConstraints = value; }
        }

        /// <summary>Multiplies every vertex's skin max distance. 0 is hard skinned and 1 is as authored. Applies live.</summary>
        public float SkinnedMaxDistanceMultiplier
        {
            get => MotionProperties?.SkinnedMaxDistanceMultiplier ?? 1f;
            set { if (MotionProperties != null) MotionProperties.SkinnedMaxDistanceMultiplier = Mathf.Max(0f, value); }
        }

        /// <summary>Contact inverse mass scale for the particles. Read by the solver thread each step.</summary>
        public float SoftBodyInverseMassScale
        {
            get => softBodyInverseMassScale;
            set => softBodyInverseMassScale = Mathf.Max(0f, value);
        }

        /// <summary>Contact inverse mass scale for the other body. At 0 the soft body cannot push it.</summary>
        public float OtherBodyInverseMassScale
        {
            get => otherBodyInverseMassScale;
            set => otherBodyInverseMassScale = Mathf.Max(0f, value);
        }

        /// <summary>Contact inverse inertia scale for the other body. At 0 the soft body cannot spin it.</summary>
        public float OtherBodyInverseInertiaScale
        {
            get => otherBodyInverseInertiaScale;
            set => otherBodyInverseInertiaScale = Mathf.Max(0f, value);
        }

        /// <summary>When true, contacts are reported but not resolved.</summary>
        public bool ContactsAsSensor
        {
            get => contactsAsSensor;
            set => contactsAsSensor = value;
        }

        /// <summary>Collect per-vertex contacts each step.</summary>
        public bool ReportContacts
        {
            get => reportContacts;
            set => reportContacts = value;
        }

        /// <summary>Current volume, negative if the mesh is inside-out. Useful for tuning pressure.</summary>
        public float Volume => MotionProperties?.GetVolume() ?? 0f;

        /// <summary>
        /// Number of particles in the live body. Welded vertices count once, plus the volume center particle if
        /// there is one.
        /// </summary>
        public int VertexCount => MotionProperties != null ? (int)MotionProperties.GetNumVertices() : 0;

        /// <summary>Number of particles that come from mesh vertices, without the volume center particle.</summary>
        public int MeshParticleCount => _simVertexCount;

        /// <summary>The live shared settings with the topology and constraints. Null until created. Do not modify while simulating.</summary>
        public SoftBodySharedSettings SharedSettings => MotionProperties?.GetSettings();

        /// <summary>Render mode. Changing it takes effect on the next <see cref="Rebuild"/> or enable.</summary>
        public MeshRenderMode RenderMode
        {
            get => renderMode;
            set => renderMode = value;
        }

        /// <summary>The animated renderer this cloth is skinned to, if any.</summary>
        public SkinnedMeshRenderer SkinSource => skinSource;

        /// <summary>Transform the pinned vertices follow, if any.</summary>
        public Transform PinAnchor => pinAnchor;

        #endregion

        #region Unity Lifecycle

#if UNITY_EDITOR
        private void OnValidate()
        {
            ValidateObjectLayer();
            vertexInverseMass = Mathf.Max(0f, vertexInverseMass);
            constraintCompliance = Mathf.Max(0f, constraintCompliance);
            shearCompliance = Mathf.Max(0f, shearCompliance);
            bendCompliance = Mathf.Max(0f, bendCompliance);
            lraMaxDistanceMultiplier = Mathf.Max(1f, lraMaxDistanceMultiplier);
            volumeCompliance = Mathf.Max(0f, volumeCompliance);

            if (numIterations < 1) numIterations = 1;

            pressure = Mathf.Max(0f, pressure);
            vertexRadius = Mathf.Max(0f, vertexRadius);
            pinColorAlphaThreshold = Mathf.Clamp01(pinColorAlphaThreshold);
            skinMaxDistance = Mathf.Max(0f, skinMaxDistance);
            weldTolerance = Mathf.Max(0f, weldTolerance);
        }
#endif

        protected override void OnEnable()
        {
            base.OnEnable();

            if (!IsValid)
                return;

            if (renderMode == MeshRenderMode.UpdateMeshFilter && !_renderMeshInstance)
                TryInitializeRenderMesh();

            if (HasSkinning)
            {
                if (skinSource && hideSkinSource)
                    skinSource.enabled = false;

                ApplySkinning(hardSkinAll: true);
            }

            RegisterContactHandler();
            SubscribeTicks();
            _meshDirty = true;
        }

        protected override void OnDisable()
        {
            UnsubscribeTicks();
            UnregisterContactHandler();

            if (skinSource && hideSkinSource)
                skinSource.enabled = true;

            base.OnDisable();
        }

        protected override void OnDestroy()
        {
            UnsubscribeTicks();
            UnregisterContactHandler();
            TeardownRenderMesh();
            base.OnDestroy();
        }

        protected override void OnNativeBodyDestroyed()
        {
            // Drop the cached wrapper so the next MotionProperties access binds against the new body.
            _softBodyMotionProperties = null;
        }

        private void SubscribeTicks()
        {
            if (_subscribedToTicks)
                return;

            PhysicsWorld.OnPrePhysicsTick += OnPrePhysicsTick;
            PhysicsWorld.OnPostPhysicsTick += OnPostPhysicsTick;
            _subscribedToTicks = true;
        }

        private void UnsubscribeTicks()
        {
            if (!_subscribedToTicks)
                return;

            PhysicsWorld.OnPrePhysicsTick -= OnPrePhysicsTick;
            PhysicsWorld.OnPostPhysicsTick -= OnPostPhysicsTick;
            _subscribedToTicks = false;
        }

        private void OnPrePhysicsTick(float deltaTime)
        {
            if (!IsValid)
                return;

            if (HasSkinning)
                ApplySkinning(hardSkinAll: false);
        }

        private void OnPostPhysicsTick(float deltaTime)
        {
            if (!IsValid)
                return;

            _meshDirty = true;
            DispatchContacts();
        }

        private void LateUpdate()
        {
            if (_meshDirty)
            {
                _meshDirty = false;
                UpdateRenderMesh();
            }
        }

        #endregion

        #region Native Factory

        protected override BodyID CreateSettingsAndBody()
        {
            using SoftBodySharedSettings sharedSettings = BuildSharedSettings();
            using SoftBodyCreationSettings settings = SoftBodyCreationSettings.Create(sharedSettings, JoltMath.ToRVec3(transform.position), transform.rotation, EffectiveObjectLayer);

            // Skinned or anchored cloth must keep simulating while its joints move, even if it is at rest.
            bool followsTransforms = HasSkinning;

            settings.AllowSleeping = allowSleeping && !followsTransforms;
            settings.Friction = friction;
            settings.GravityFactor = gravityFactor;
            settings.LinearDamping = linearDamping;
            settings.MaxLinearVelocity = maxLinearVelocity;
            settings.ObjectLayer = EffectiveObjectLayer;
            settings.Restitution = restitution;
            settings.UserData = userData;
            settings.FacesDoubleSided = facesDoubleSided;
            settings.MakeRotationIdentity = makeRotationIdentity;
            settings.NumIterations = numIterations;
            settings.Pressure = pressure;
            settings.UpdatePosition = updatePosition;
            settings.VertexRadius = vertexRadius;

            return Jolt.PhysicsSystem.BodyInterface.CreateAndAddSoftBody(settings, ActivationMode);
        }

        #endregion

        #region Public API

        /// <summary>
        /// Destroys the native body and builds it again from the current authored settings. Use it after changing the
        /// source mesh, pinning, skinning or constraint settings at runtime.
        /// </summary>
        public void Rebuild()
        {
            UnregisterContactHandler();
            TeardownRenderMesh();
            RebuildNativeBody();

            if (!IsValid || !isActiveAndEnabled)
                return;

            if (renderMode == MeshRenderMode.UpdateMeshFilter)
                TryInitializeRenderMesh();

            if (HasSkinning)
                ApplySkinning(hardSkinAll: true);

            RegisterContactHandler();
            _meshDirty = true;
        }

        /// <summary>Maps a render mesh vertex index to its particle index. Welded vertices share one particle. Returns -1 if out of range.</summary>
        public int GetParticleIndex(int meshVertexIndex)
        {
            if (_renderToSim == null || meshVertexIndex < 0 || meshVertexIndex >= _renderToSim.Length)
                return -1;

            return _renderToSim[meshVertexIndex];
        }

        /// <summary>Pins a particle at runtime by setting its inverse mass to 0.</summary>
        public void PinVertex(int particleIndex)
        {
            SoftBodyMotionProperties mp = MotionProperties;
            if (mp == null || particleIndex < 0 || particleIndex >= mp.GetNumVertices()) return;

            mp.SetVertexInvMass((uint)particleIndex, 0f);
            mp.SetVertexVelocity((uint)particleIndex, float3.zero);
        }

        /// <summary>
        /// Unpins a particle at runtime and restores its inverse mass from creation. A particle that was pinned at
        /// creation gets <c>Vertex Inverse Mass</c>.
        /// </summary>
        public void UnpinVertex(int particleIndex)
        {
            SoftBodyMotionProperties mp = MotionProperties;
            if (mp == null || particleIndex < 0 || particleIndex >= mp.GetNumVertices()) return;

            float invMass = _initialInvMass != null && particleIndex < _initialInvMass.Length && _initialInvMass[particleIndex] > 0f
                ? _initialInvMass[particleIndex]
                : vertexInverseMass;

            mp.SetVertexInvMass((uint)particleIndex, invMass);
            Jolt.PhysicsSystem.BodyInterface.ActivateBody(BodyID);
        }

        /// <summary>True if the particle currently has inverse mass 0.</summary>
        public bool IsVertexPinned(int particleIndex)
        {
            SoftBodyMotionProperties mp = MotionProperties;
            if (mp == null || particleIndex < 0 || particleIndex >= mp.GetNumVertices()) return false;

            return mp.GetVertexInvMass((uint)particleIndex) == 0f;
        }

        /// <summary>Position of a particle relative to the body's center of mass transform.</summary>
        public Vector3 GetVertexPosition(int particleIndex)
        {
            SoftBodyMotionProperties mp = MotionProperties;
            if (mp == null || particleIndex < 0 || particleIndex >= mp.GetNumVertices()) return Vector3.zero;

            return mp.GetVertexPosition((uint)particleIndex);
        }

        /// <summary>World space position of a particle.</summary>
        public Vector3 GetVertexWorldPosition(int particleIndex)
        {
            if (!IsValid) return Vector3.zero;

            float4x4 com = ToFloat4x4(GetCenterOfMassTransform());
            return math.transform(com, (float3)GetVertexPosition(particleIndex));
        }

        /// <summary>Velocity of a particle in world space.</summary>
        public Vector3 GetVertexVelocity(int particleIndex)
        {
            SoftBodyMotionProperties mp = MotionProperties;
            if (mp == null || particleIndex < 0 || particleIndex >= mp.GetNumVertices()) return Vector3.zero;

            return mp.GetVertexVelocity((uint)particleIndex);
        }

        /// <summary>Sets a particle's velocity in world space and wakes the body.</summary>
        public void SetVertexVelocity(int particleIndex, Vector3 velocity)
        {
            SoftBodyMotionProperties mp = MotionProperties;
            if (mp == null || particleIndex < 0 || particleIndex >= mp.GetNumVertices()) return;

            mp.SetVertexVelocity((uint)particleIndex, velocity);
            Jolt.PhysicsSystem.BodyInterface.ActivateBody(BodyID);
        }

        /// <summary>True if the particle touched something in the last step.</summary>
        public bool GetVertexHasContact(int particleIndex)
        {
            SoftBodyMotionProperties mp = MotionProperties;
            if (mp == null || particleIndex < 0 || particleIndex >= mp.GetNumVertices()) return false;

            return mp.GetVertexHasContact((uint)particleIndex);
        }

        /// <summary>
        /// Copies every particle position into <paramref name="positions"/> with one native call. Positions are
        /// world space if <paramref name="worldSpace"/>, else relative to the center of mass. Returns the number written.
        /// </summary>
        public int GetVertexPositions(Vector3[] positions, bool worldSpace = true)
        {
            if (positions == null || !IsValid)
                return 0;

            int count = ReadParticlePositions();
            count = Mathf.Min(count, positions.Length);

            if (worldSpace)
            {
                float4x4 com = ToFloat4x4(GetCenterOfMassTransform());
                for (int i = 0; i < count; i++)
                    positions[i] = math.transform(com, _simPositions[i]);
            }
            else
            {
                for (int i = 0; i < count; i++)
                    positions[i] = _simPositions[i];
            }

            return count;
        }

        #endregion

        #region Live Mesh Rendering

        /// <summary>Reads all particle positions into <see cref="_simPositions"/> and returns the count.</summary>
        private int ReadParticlePositions()
        {
            SoftBodyMotionProperties mp = MotionProperties;
            if (mp == null)
                return 0;

            int count = _totalVertexCount > 0 ? _totalVertexCount : (int)mp.GetNumVertices();
            if (_simPositions == null || _simPositions.Length < count)
                _simPositions = new float3[count];

            return SoftBodyNativeBatch.GetVertexPositions(mp, _simPositions, count);
        }

        /// <summary>Clones the source mesh onto the MeshFilter so it can be deformed. The original is restored on teardown.</summary>
        private void TryInitializeRenderMesh()
        {
            _meshFilter = GetComponent<MeshFilter>();
            if (!_meshFilter)
            {
                Debug.LogWarning($"[Jolt] SoftPhysicsBody on '{name}': Render Mode is UpdateMeshFilter but there is no MeshFilter.", this);
                return;
            }

            Mesh source = ResolveSourceMesh(throwIfMissing: false);
            if (!source)
            {
                Debug.LogWarning($"[Jolt] SoftPhysicsBody on '{name}': no source mesh available for live rendering.", this);
                return;
            }

            _originalMeshForRestore = _meshFilter.sharedMesh;

            _renderMeshInstance = Instantiate(source);
            _renderMeshInstance.name = source.name + " (Soft Body Instance)";
            _renderMeshInstance.MarkDynamic();
            _meshFilter.sharedMesh = _renderMeshInstance;

            _renderVertexBuffer = new Vector3[_renderMeshInstance.vertexCount];
        }

        private void TeardownRenderMesh()
        {
            if (_meshFilter && _renderMeshInstance && _meshFilter.sharedMesh == _renderMeshInstance)
                _meshFilter.sharedMesh = _originalMeshForRestore;

            if (_renderMeshInstance)
            {
                if (Application.isPlaying) Destroy(_renderMeshInstance);
                else DestroyImmediate(_renderMeshInstance);
            }

            _renderMeshInstance = null;
            _meshFilter = null;
            _renderVertexBuffer = null;
            _originalMeshForRestore = null;
        }

        private void UpdateRenderMesh()
        {
            if (!IsValid || !_renderMeshInstance || _renderVertexBuffer == null || _renderToSim == null)
                return;

            int count = ReadParticlePositions();
            if (count == 0)
                return;

            // Particles are relative to the body's center of mass. Bring them into this GameObject's local space.
            float4x4 toLocal = math.mul((float4x4)transform.worldToLocalMatrix, ToFloat4x4(GetCenterOfMassTransform()));

            int renderCount = Mathf.Min(_renderVertexBuffer.Length, _renderToSim.Length);
            for (int i = 0; i < renderCount; i++)
            {
                int sim = _renderToSim[i];
                if ((uint)sim < (uint)count)
                    _renderVertexBuffer[i] = math.transform(toLocal, _simPositions[sim]);
            }

            _renderMeshInstance.SetVertices(_renderVertexBuffer);

            if (recalculateNormals)
                _renderMeshInstance.RecalculateNormals();

            if (recalculateBounds)
                _renderMeshInstance.RecalculateBounds();
        }

        private static float4x4 ToFloat4x4(in JoltRMat44 m) => (float4x4)m;

        #endregion
    }
}
