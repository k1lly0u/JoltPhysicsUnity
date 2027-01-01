using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Jolt.Physics.Configuration;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

#if JOLT_DOUBLE_PRECISION
using JoltRVec3 = Unity.Mathematics.double4;
#else
using JoltRVec3 = Unity.Mathematics.float4;
#endif

namespace Jolt.Physics
{
    /// <summary>
    /// Simulated hair strands using Jolt Hair, which models them as Cosserat rods. The strands are built from a grid
    /// patch, a mesh's vertices or hand-authored guide curves, in the local space of this GameObject. Their roots are
    /// fixed to <see cref="AttachTo"/>, which is this Transform by default. When that object has a
    /// <see cref="PhysicsBody"/> the roots follow the simulated body, otherwise its Transform.
    ///
    /// <para>
    /// The hair steps once per physics step, after the rigid bodies, on Jolt's CPU compute backend, so it needs no GPU
    /// and runs on every platform. It uses the physics system's gravity and collides with the convex hull shapes of
    /// rigid bodies whose object layer collides with <see cref="EffectiveObjectLayer"/>. Jolt 5.7 hair ignores every
    /// other shape type. The strands are drawn as a line mesh. Read them with <see cref="GetPositions"/> to render them
    /// yourself.
    /// </para>
    ///
    /// <para>Jolt marks Hair as work in progress. It has no level of detail and no wind, and collides with convex hulls only.</para>
    /// </summary>
    [AddComponentMenu("Jolt/Hair/Physics Hair")]
    [JoltDocs("class_hair.html")]
    [JoltSource("Physics/Hair/Hair.h")]
    [JoltWraps("Hair", "HairSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "PhysicsHair.html")]
    public class PhysicsHair : MonoBehaviour
    {
        #region Serialized

        [Group("Strands")]
        [SerializeField, Tooltip("Where the strands come from. Grid Patch makes a grid of straight strands, Mesh Vertices grows one strand per mesh vertex along its normal, and Guide Curves uses hand-authored polylines.")]
        private HairStrandSource source = HairStrandSource.GridPatch;

        [Group("Strands")]
        [SerializeField, ShowIf(nameof(source), HairStrandSource.GridPatch), Tooltip("Size of the patch along local X and Z in meters.")]
        private Vector2 patchSize = new(0.2f, 0.2f);

        [Group("Strands")]
        [SerializeField, ShowIf(nameof(source), HairStrandSource.GridPatch), Tooltip("Number of strands along local X and Z.")]
        private Vector2Int strandGrid = new(8, 8);

        [Group("Strands")]
        [SerializeField, Min(0f), ShowIf(nameof(source), HairStrandSource.GridPatch), Tooltip("At 0 the patch is flat on the local XZ plane and strands grow along local +Y. Above 0 the patch lies on top of a sphere of this radius centred on the local origin and the strands grow along the sphere normal.")]
        private float sphereRadius;

        [Group("Strands")]
        [SerializeField, ShowIf(nameof(source), HairStrandSource.MeshVertices), Tooltip("Read/Write enabled mesh whose vertices become strand roots. When empty, the MeshFilter's mesh is used.")]
        private Mesh sourceMesh;

        [Group("Strands")]
        [SerializeField, ShowIf(nameof(source), HairStrandSource.MeshVertices), Tooltip("Only vertices whose normal points along this local direction, within Min Normal Dot, grow a strand.")]
        private Vector3 normalFilter = Vector3.up;

        [Group("Strands")]
        [SerializeField, Range(-1f, 1f), ShowIf(nameof(source), HairStrandSource.MeshVertices), Tooltip("Minimum dot product between a vertex normal and Normal Filter. -1 takes every vertex and 0 one hemisphere.")]
        private float minNormalDot = -1f;

        [Group("Strands")]
        [SerializeField, Min(1), ShowIf(nameof(source), HairStrandSource.MeshVertices), Tooltip("Maximum number of strands. Vertices are thinned out evenly above this.")]
        private int maxStrands = 512;

        [Group("Strands")]
        [SerializeField, ShowIf(nameof(source), HairStrandSource.GuideCurves), Tooltip("Strands as local space points from root to tip. Each curve is resampled to Vertices Per Strand at equal spacing.")]
        private List<HairGuideCurve> guideCurves = new();

        [Group("Strands")]
        [SerializeField, Min(0.001f), HideIf(nameof(source), HairStrandSource.GuideCurves), Tooltip("Length of the generated strands in meters, in local space.")]
        private float strandLength = 0.15f;

        [Group("Strands")]
        [SerializeField, Range(2, 64), Tooltip("Simulated vertices per strand, root included. More vertices are smoother but slower.")]
        private int verticesPerStrand = 10;

        [Group("Strands")]
        [SerializeField, Min(0.001f), Tooltip("Inverse mass in 1/kg of every vertex except the root, which is fixed.")]
        private float vertexInverseMass = 1f;

        [Group("Attachment")]
        [SerializeField, Tooltip("The roots follow this object, or this Transform when empty. When it has a PhysicsBody, the roots follow the simulated body.")]
        private Transform attachTo;

        [Group("Simulation")]
        [SerializeField, Tooltip("Choose the object layer yourself. When off, the configuration's Default Moving Layer is used. The hair collides with the bodies that this layer collides with.")]
        private bool overrideObjectLayer;

        [Group("Simulation")]
        [SerializeField, ShowIf(nameof(overrideObjectLayer)), ObjectLayer, Tooltip("Object layer used to find the bodies the hair collides with.")]
        private uint objectLayer = 1;

        [Group("Simulation")]
        [SerializeField, Min(1), Tooltip("Solver iterations per second, 360 by default in Jolt. Each physics step runs round(dt * this) iterations.")]
        private int iterationsPerSecond = 360;

        [Group("Simulation")]
        [SerializeField, Min(0.001f), Tooltip("Longest time step simulated in one update. Longer steps are clamped, so the hair slows down instead of exploding.")]
        private float maxDeltaTime = 1f / 30f;

        [Group("Simulation")]
        [SerializeField, Tooltip("Cells of the velocity and density grid used for hair to hair interaction, from 2 to 256 per axis. Used when the hair is built.")]
        private Vector3Int gridSize = new(32, 32, 32);

        [Group("Simulation")]
        [SerializeField, Tooltip("Padding around the hair's modeled bounds, in meters. Bodies are only collided with inside these bounds. Used when the hair is built.")]
        private Vector3 boundsPadding = new(0.1f, 0.1f, 0.1f);

        [Group("Material")]
        [SerializeField]
        private PhysicsHairMaterial material = new();

        [Group("Rendering")]
        [SerializeField, Tooltip("Draw the strands as a line mesh.")]
        private bool renderStrands = true;

        [Group("Rendering")]
        [SerializeField, ShowIf(nameof(renderStrands)), Tooltip("Material for the lines, whose vertex colors go from root to tip. When empty, a built-in unlit vertex color material is used.")]
        private Material lineMaterial;

        [Group("Rendering")]
        [SerializeField, ShowIf(nameof(renderStrands))]
        private Color rootColor = new(0.25f, 0.15f, 0.08f, 1f);

        [Group("Rendering")]
        [SerializeField, ShowIf(nameof(renderStrands))]
        private Color tipColor = new(0.75f, 0.55f, 0.3f, 1f);

        #endregion

        #region Runtime state

        private HairSettings _settings;
        private Hair _hair;
        private int _generation;
        private bool _buildFailed;
        private bool _subscribedToTick;

        // Render positions in hair space. Strand s uses the range [s * _builtVerticesPerStrand, (s + 1) * _builtVerticesPerStrand).
        private Vector3[] _positions;
        private int _strandCount;
        private int _builtVerticesPerStrand;
        private Vector3 _hairPosition;
        private Quaternion _hairRotation = Quaternion.identity;

        private PhysicsBody _attachedBody;
        private Transform _attachedBodyTransform;

        private Mesh _mesh;
        private bool _meshDirty;
        private static Material _defaultLineMaterial;

#if UNITY_EDITOR
        // Gizmo preview of the strands, only drawn in the Editor.
        private List<Vector3> _preview;
        private bool _previewDirty = true;
#endif

        #endregion

        #region Public API

        /// <summary>True while the native hair exists in the running world.</summary>
        public bool IsSimulating => _hair != null && !_hair.IsNull && PhysicsWorld.IsCurrentGeneration(_generation);

        /// <summary>Number of strands of the built hair.</summary>
        public int StrandCount => _strandCount;

        /// <summary>Vertices per strand of the built hair.</summary>
        public int VerticesPerStrand => _builtVerticesPerStrand;

        /// <summary>Total number of vertices of the built hair, StrandCount * VerticesPerStrand.</summary>
        public int VertexCount => _positions?.Length ?? 0;

        /// <summary>Number of strands that are simulated. The others follow the closest simulated strand.</summary>
        public int SimulatedStrandCount => IsSimulating ? (int)_settings.GetSimStrandCount() : 0;

        /// <summary>The object the roots follow, or this Transform when none is set. Takes effect on <see cref="Rebuild"/>.</summary>
        public Transform AttachTo
        {
            get => attachTo ? attachTo : transform;
            set => attachTo = value;
        }

        /// <summary>The simulation material. Call <see cref="ApplyMaterial"/> after changing it at runtime.</summary>
        public PhysicsHairMaterial Material => material;

        /// <summary>The object layer the hair uses to find the bodies it collides with.</summary>
        public uint EffectiveObjectLayer
        {
            get
            {
                JoltConfiguration config = Jolt.Configuration;
                uint fallback = config ? config.DefaultMovingLayer : 1u;

                if (!overrideObjectLayer)
                    return fallback;

                if (config && config.PhysicsLayers != null && !config.PhysicsLayers.IsValidLayer(objectLayer))
                    return fallback;

                return objectLayer;
            }
        }

        /// <summary>The native settings, or null until built. The native hair shares them, so do not dispose them.</summary>
        public HairSettings NativeSettings => IsSimulating ? _settings : null;

        /// <summary>The native hair instance, or null until built. Do not dispose it.</summary>
        public Hair NativeHair => IsSimulating ? _hair : null;

        /// <summary>Raised after every hair step, once the new positions are available.</summary>
        public event Action<PhysicsHair> Stepped;

        /// <summary>
        /// Copies the vertex positions of the last step into <paramref name="result"/>. Strand s uses the range
        /// [s * VerticesPerStrand, (s + 1) * VerticesPerStrand) with the root first. Returns the number written.
        /// </summary>
        public int GetPositions(Vector3[] result, bool worldSpace = true)
        {
            if (result == null || _positions == null)
                return 0;

            int count = Mathf.Min(result.Length, _positions.Length);

            if (!worldSpace)
            {
                Array.Copy(_positions, result, count);
                return count;
            }

            for (int i = 0; i < count; i++)
                result[i] = _hairPosition + _hairRotation * _positions[i];
            return count;
        }

        /// <summary>World position of a vertex of the last step. Vertex 0 is the root.</summary>
        public Vector3 GetPosition(int strand, int vertex)
        {
            if (_positions == null || (uint)strand >= (uint)_strandCount || (uint)vertex >= (uint)_builtVerticesPerStrand)
                throw new ArgumentOutOfRangeException(strand >= _strandCount ? nameof(strand) : nameof(vertex));

            return _hairPosition + _hairRotation * _positions[strand * _builtVerticesPerStrand + vertex];
        }

        /// <summary>Destroys the native hair and builds it again from the current settings.</summary>
        public bool Rebuild()
        {
            DestroyNative();
            _buildFailed = false;
#if UNITY_EDITOR
            _previewDirty = true;
#endif
            return Build();
        }

        /// <summary>
        /// Puts the hair back in its modeled pose at the attachment's current pose on the next step. Use it after
        /// moving the attachment a long way in one step.
        /// </summary>
        public void Teleport()
        {
            if (IsSimulating)
                _hair.OnTeleported();
        }

        /// <summary>
        /// Sends <see cref="Material"/> to the running simulation. Strand fraction and gravity preload only change on
        /// <see cref="Rebuild"/>.
        /// </summary>
        public void ApplyMaterial()
        {
            if (!IsSimulating)
                return;

            material.Validate();
            _settings.SetMaterial(0, material.ToNative());
        }

        /// <summary>Sends the iteration count and maximum time step to the running simulation.</summary>
        public void ApplySimulationSettings()
        {
            if (!IsSimulating)
                return;

            _settings.NumIterationsPerSecond = (uint)Mathf.Max(1, iterationsPerSecond);
            _settings.MaxDeltaTime = Mathf.Max(0.001f, maxDeltaTime);
        }

        #endregion

        #region Unity lifecycle

        private void OnEnable()
        {
            Jolt.OnInitialized += OnJoltInitialized;
            Jolt.OnShutdown += OnJoltShutdown;

            if (Jolt.IsInitialized)
                OnJoltInitialized();
        }

        private void OnDisable()
        {
            Jolt.OnInitialized -= OnJoltInitialized;
            Jolt.OnShutdown -= OnJoltShutdown;
            UnsubscribeTick();
            DestroyNative();
        }

        private void OnDestroy()
        {
            DestroyNative();
            if (_mesh)
                Destroy(_mesh);

            _mesh = null;
        }

        private void OnJoltInitialized()
        {
            // The world clears its tick handlers when it is disposed, so subscribe again for every world.
            UnsubscribeTick();
            PhysicsWorld.OnPhysicsTick += OnPhysicsTick;
            _subscribedToTick = true;
            _buildFailed = false;

            if (!IsSimulating)
            {
                DestroyNative();
                Build();
            }
        }

        private void OnJoltShutdown()
        {
            UnsubscribeTick();

            // Raised before the native library shuts down, while Jolt.IsInitialized is already false. Free natively now.
            _hair?.Dispose();
            _settings?.Dispose();
            _hair = null;
            _settings = null;
            _generation = 0;
        }

        private void UnsubscribeTick()
        {
            if (!_subscribedToTick)
                return;

            PhysicsWorld.OnPhysicsTick -= OnPhysicsTick;
            _subscribedToTick = false;
        }

        private void OnPhysicsTick(float deltaTime)
        {
            if (!IsSimulating)
            {
                if (_hair != null)
                    ForgetStaleNative();

                if (_buildFailed || !Build())
                    return;
            }

            Step(deltaTime);
        }

        private void LateUpdate()
        {
            if (!renderStrands || _positions == null || _positions.Length == 0)
                return;

            EnsureMesh();
            if (_meshDirty)
            {
                _mesh.SetVertices(_positions);
                _mesh.RecalculateBounds();
                _meshDirty = false;
            }

            RenderParams renderParams = new RenderParams(lineMaterial ? lineMaterial : DefaultLineMaterial)
            {
                layer = gameObject.layer,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
            };

            Graphics.RenderMesh(renderParams, _mesh, 0, Matrix4x4.TRS(_hairPosition, _hairRotation, Vector3.one));
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            strandGrid = Vector2Int.Max(strandGrid, Vector2Int.one);
            patchSize = Vector2.Max(patchSize, Vector2.zero);
            verticesPerStrand = Mathf.Clamp(verticesPerStrand, 2, 64);
            vertexInverseMass = Mathf.Max(0.001f, vertexInverseMass);
            strandLength = Mathf.Max(0.001f, strandLength);
            iterationsPerSecond = Mathf.Max(1, iterationsPerSecond);
            maxDeltaTime = Mathf.Max(0.001f, maxDeltaTime);
            gridSize = new Vector3Int(Mathf.Clamp(gridSize.x, 2, 256), Mathf.Clamp(gridSize.y, 2, 256), Mathf.Clamp(gridSize.z, 2, 256));
            boundsPadding = Vector3.Max(boundsPadding, Vector3.zero);
            material ??= new PhysicsHairMaterial();
            material.Validate();
            _previewDirty = true;

            if (Application.isPlaying && IsSimulating)
            {
                ApplyMaterial();
                ApplySimulationSettings();
            }
        }

        private void OnDrawGizmosSelected()
        {
            if (Application.isPlaying && _positions != null)
                return;

            if (_previewDirty || _preview == null)
            {
                _preview ??= new List<Vector3>();
                _preview.Clear();
                CollectStrands(_preview, out _, out _);
                _previewDirty = false;
            }

            Gizmos.matrix = transform.localToWorldMatrix;
            int vps = Mathf.Clamp(verticesPerStrand, 2, 64);
            for (int i = 0; i + 1 < _preview.Count; i++)
            {
                if ((i + 1) % vps == 0)
                    continue;

                Gizmos.color = Color.Lerp(rootColor, tipColor, (i % vps) / (float)(vps - 1));
                Gizmos.DrawLine(_preview[i], _preview[i + 1]);
            }
            Gizmos.matrix = Matrix4x4.identity;
        }
#endif

        #endregion

        #region Build / step

        private int CollectStrands(List<Vector3> points, out string error, out int vps)
        {
            error = null;
            vps = Mathf.Clamp(verticesPerStrand, 2, 64);
            switch (source)
            {
                case HairStrandSource.GridPatch:
                    return PhysicsHairStrands.BuildGrid(points, patchSize, strandGrid, sphereRadius, strandLength, vps);
                case HairStrandSource.MeshVertices:
                {
                    Mesh mesh = sourceMesh;
                    if (!mesh && TryGetComponent(out MeshFilter filter))
                        mesh = filter.sharedMesh;

                    return PhysicsHairStrands.BuildFromMesh(points, mesh, normalFilter, minNormalDot, maxStrands, strandLength, vps, out error);
                }
                case HairStrandSource.GuideCurves:
                {
                    int count = PhysicsHairStrands.BuildFromCurves(points, guideCurves, vps);
                    if (count == 0)
                        error = "no guide curve with at least 2 distinct points";

                    return count;
                }
                default:
                    return 0;
            }
        }

        private bool Build()
        {
            if (!Jolt.IsInitialized || !isActiveAndEnabled)
                return false;

            if (!HairCompute.EnsureCreated())
            {
                _buildFailed = true;
                return false;
            }

            List<Vector3> local = new List<Vector3>();

            int strands = CollectStrands(local, out string error, out int vps);
            if (strands == 0)
                return Fail(error ?? "no strands");

            // Hair space is the attachment's frame without scale. This object's scale and offset are baked in.
            GetAttachPose(out Vector3 attachPosition, out Quaternion attachRotation);
            Quaternion toHair = Quaternion.Inverse(attachRotation);
            Matrix4x4 localToWorld = transform.localToWorldMatrix;

            HairSettings_SVertex[] vertices = new HairSettings_SVertex[local.Count];
            HairSettings_SStrand[] nativeStrands = new HairSettings_SStrand[strands];
            _positions = new Vector3[local.Count];
            for (int s = 0; s < strands; s++)
            {
                uint start = (uint)(s * vps);
                nativeStrands[s] = new HairSettings_SStrand(start, start + (uint)vps, 0);
                for (int v = 0; v < vps; v++)
                {
                    int i = s * vps + v;
                    Vector3 p = toHair * (localToWorld.MultiplyPoint3x4(local[i]) - attachPosition);
                    _positions[i] = p;
                    vertices[i] = new HairSettings_SVertex(p, v == 0 ? 0f : vertexInverseMass);
                }
            }

            material.Validate();
            _settings = HairSettings.Create();
            _generation = PhysicsWorld.CurrentGeneration;
            _settings.AddMaterial(material.ToNative());
            _settings.NumIterationsPerSecond = (uint)Mathf.Max(1, iterationsPerSecond);
            _settings.MaxDeltaTime = Mathf.Max(0.001f, maxDeltaTime);
            _settings.GridSize = new int4(gridSize.x, gridSize.y, gridSize.z, 0);
            _settings.SimulationBoundsPadding = (float3)boundsPadding;
            _settings.InitialGravity = (float3)(toHair * (Vector3)Jolt.PhysicsSystem.Gravity);

            if (!_settings.InitRenderAndSimulationStrands(vertices, nativeStrands))
                return Fail("Jolt rejected the strands (a strand has coincident vertices)");

            bool initialized;
            unsafe { initialized = _settings.Init(null); }

            if (!initialized || !_settings.InitCompute(HairCompute.System))
                return Fail("the hair settings could not be initialized");

            JoltRVec3 position = new JoltRVec3(attachPosition.x, attachPosition.y, attachPosition.z, 0);
            _hair = Hair.Create(_settings, position, attachRotation, new ObjectLayer(EffectiveObjectLayer));

            if (_hair == null || _hair.IsNull || !_hair.Init(HairCompute.System))
                return Fail("the hair instance could not be initialized");

            _strandCount = strands;
            _builtVerticesPerStrand = vps;
            _hairPosition = attachPosition;
            _hairRotation = attachRotation;
            BuildMeshTopology();

            // A zero step puts the strands in their modeled pose so they render before the first physics step.
            Step(0f);
            return IsSimulating;
        }

        private void Step(float deltaTime)
        {
            GetAttachPose(out Vector3 position, out Quaternion rotation);
            _hair.SetPosition(new JoltRVec3(position.x, position.y, position.z, 0));
            _hair.SetRotation(rotation);

            ComputeQueue queue = HairCompute.Queue;
            if (!HairCompute.IsAvailable || !_hair.Update(deltaTime, Jolt.PhysicsSystem, HairCompute.Shaders, HairCompute.System, queue))
            {
                Fail("the hair update failed");
                return;
            }

            queue.ExecuteAndWait();
            _hair.ReadBackGPUState(queue);
            _hair.GetRenderPositions(MemoryMarshal.Cast<Vector3, float3>(_positions.AsSpan()));

            _hairPosition = position;
            _hairRotation = rotation;
            _meshDirty = true;
            Stepped?.Invoke(this);
        }

        private void GetAttachPose(out Vector3 position, out Quaternion rotation)
        {
            Transform target = AttachTo;
            if (_attachedBodyTransform != target)
            {
                _attachedBodyTransform = target;
                _attachedBody = target.GetComponent<PhysicsBody>();
            }

            if (_attachedBody && _attachedBody.IsValid && Jolt.IsInitialized)
            {
                Jolt.PhysicsSystem.BodyInterface.GetPositionAndRotation(_attachedBody.BodyID, out JoltRVec3 p, out quaternion r);
                position = new Vector3((float)p.x, (float)p.y, (float)p.z);
                rotation = r;
                return;
            }

            position = target.position;
            rotation = target.rotation;
        }

        private bool Fail(string reason)
        {
            Debug.LogError($"[Jolt] PhysicsHair '{name}': {reason}.", this);
            DestroyNative();
            _buildFailed = true;
            return false;
        }

        private void DestroyNative()
        {
            if (_hair != null || _settings != null)
            {
                if (Jolt.IsInitialized && PhysicsWorld.IsCurrentGeneration(_generation))
                {
                    _hair?.Dispose();
                    _settings?.Dispose();
                }
                else
                {
                    ForgetStaleNative();
                }
            }

            _hair = null;
            _settings = null;
            _generation = 0;
        }

        // The world and native library these handles belonged to are gone, so drop them without native calls.
        private void ForgetStaleNative()
        {
            _hair?.ReleaseOwnershipAndDispose();
            _settings?.ReleaseOwnershipAndDispose();
            _hair = null;
            _settings = null;
            _generation = 0;
        }

        #endregion

        #region Rendering

        private static Material DefaultLineMaterial
        {
            get
            {
                if (_defaultLineMaterial)
                    return _defaultLineMaterial;

                Shader shader = Shader.Find("Sprites/Default");
                if (!shader)
                    shader = Shader.Find("Hidden/Internal-Colored");

                _defaultLineMaterial = new Material(shader) { name = "Jolt Hair Lines", hideFlags = HideFlags.HideAndDontSave };
                return _defaultLineMaterial;
            }
        }

        private void EnsureMesh()
        {
            if (_mesh)
                return;

            BuildMeshTopology();
        }

        private void BuildMeshTopology()
        {
            if (_positions == null)
                return;

            if (!_mesh)
            {
                _mesh = new Mesh { name = "Jolt Hair Strands", hideFlags = HideFlags.HideAndDontSave };
                _mesh.MarkDynamic();
            }

            int vps = _builtVerticesPerStrand;
            Color[] colors = new Color[_positions.Length];
            int[] indices = new int[_strandCount * (vps - 1) * 2];
            int k = 0;
            for (int s = 0; s < _strandCount; s++)
            {
                for (int v = 0; v < vps; v++)
                {
                    int i = s * vps + v;
                    colors[i] = Color.Lerp(rootColor, tipColor, v / (float)(vps - 1));

                    if (v + 1 < vps)
                    {
                        indices[k++] = i;
                        indices[k++] = i + 1;
                    }
                }
            }

            _mesh.Clear();
            _mesh.indexFormat = _positions.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            _mesh.SetVertices(_positions);
            _mesh.SetColors(colors);
            _mesh.SetIndices(indices, MeshTopology.Lines, 0);
            _mesh.RecalculateBounds();
            _meshDirty = false;
        }

        #endregion
    }
}
