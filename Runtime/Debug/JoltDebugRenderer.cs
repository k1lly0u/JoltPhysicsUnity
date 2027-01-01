using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

#if UNITY_EDITOR
using UnityEditor;
#endif

#if JOLT_DOUBLE_PRECISION
using JoltRVec3 = Unity.Mathematics.double4;
#else
using JoltRVec3 = Unity.Mathematics.float4;
#endif

namespace Jolt.Physics
{
    /// <summary>
    /// Bridges Jolt's <see cref="DebugRendererSimple"/> into Unity's renderer. After a physics step it clears the
    /// native debug renderer, calls the enabled draw methods and uploads the result into two dynamic
    /// <see cref="Mesh"/> objects, one for lines and one for triangles. The native renderer runs in buffered mode.
    /// Jolt writes every line and triangle vertex into native arrays, and the meshes are filled from those arrays
    /// in one copy, with no call into managed code per line or triangle.
    ///
    /// The meshes are drawn by child MeshRenderers, so the overlay appears in every camera whose culling mask
    /// matches <see cref="layer"/>, in both the game view and the scene view. Text labels are drawn with
    /// <see cref="Handles.Label"/> in <see cref="SceneView.duringSceneGui"/> and with GUI.Label in the game view.
    ///
    /// <para>
    /// Jolt draws the simulated state of the last physics step. For each body with interpolation the native renderer
    /// records which vertices the body drew and the pose it was drawn at. Every rendered frame those vertices are
    /// moved by the difference between the interpolated pose and the drawn pose, so the outline stays on the
    /// interpolated mesh. Each constraint is drawn on its own and follows one body the same way. A vehicle follows
    /// its chassis, and a joint follows its first body that is not static. Text labels show the simulated state.
    /// </para>
    ///
    /// <para>
    /// The hot path makes no managed allocations. Text labels still arrive through a callback, which is fine because
    /// Jolt draws few of them. The identity index buffer is cached and grown geometrically.
    /// </para>
    ///
    /// <para>
    /// Requires <see cref="Jolt"/> to be initialized. The component disables itself with a warning if the world
    /// isn't up yet. It only runs in play mode, since an edit mode preview would need Jolt to initialize outside
    /// <c>Awake</c>.
    /// </para>
    /// </summary>
    [AddComponentMenu("Jolt/Debug/Debug Renderer")]
    [DefaultExecutionOrder(-31000)]
    [JoltDocs("class_debug_renderer.html")]
    [JoltSource("Renderer/DebugRenderer.h")]
    [JoltWraps("DebugRendererSimple", "DebugRenderer")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "JoltDebugRenderer.html")]
    public sealed class JoltDebugRenderer : MonoBehaviour
    {
        #region Fields

        [Group("Bodies")]
        [SerializeField, Tooltip("Master toggle for PhysicsSystem.DrawBodies. When off the call is skipped and costs nothing. Body Settings below configure what gets drawn when on.")]
        private bool drawBodies = true;

        [SerializeField, Group("Bodies"), ShowIf(nameof(drawBodies)), Tooltip("What to draw for each body, such as the shape, center of mass, bounding box, velocities and soft body internals. Mirrors Jolt's BodyDrawSettings struct.")]
        private BodyDrawConfig bodySettings = BodyDrawConfig.Default;

        [SerializeField, Group("Bodies"), Tooltip("Move the drawing of each body with interpolation, and of the constraints that follow it, to its interpolated pose every frame, so it lines up with the body's mesh. Off shows the latest simulated state, which updates at the physics rate and runs up to one step ahead of the mesh.")]
        private bool followInterpolation = true;

        [Group("Constraints")]
        [SerializeField, Tooltip("Draw every constraint in the world, with its anchors and axes.")]
        private bool drawConstraints = true;

        [SerializeField, Group("Constraints"), Tooltip("Draw constraint limits as cones, arcs and swing and twist ranges.")]
        private bool drawConstraintLimits;

        [SerializeField, Group("Constraints"), Tooltip("Draw the reference frame of each constraint, usually the joint axes.")]
        private bool drawConstraintReferenceFrame;

        [Group("Rendering")]
        [SerializeField, Tooltip("Optional material override. Leave it empty to use a fallback material built on Unity's Hidden/Internal-Colored shader, which is recommended. A stale or missing material here is the most common reason the overlay shows no colors, so clear this field first if anything looks wrong.")]
        private Material material;

        [SerializeField, Group("Rendering"), Tooltip("Render layer. Cameras whose culling mask includes this layer will display the debug primitives.")]
        private int layer;

        [SerializeField, Group("Rendering"), Min(256), Tooltip("Starting vertex capacity per primitive type. Buffers grow geometrically on demand. Raise this for scenes with thousands of bodies to avoid the first resizes.")]
        private int initialVertexCapacity = 4096;

        [SerializeField, Group("Rendering"), Tooltip("Render Jolt's DrawText3D output as labels. The scene view uses Handles.Label and the game view uses GUI.Label projected through Camera.main, which also works in builds.")]
        private bool drawText = true;

        // Render state property IDs on Hidden/Internal-Colored. They are set once when the fallback material
        // is built, so blend, depth and culling suit a debug overlay.
        private static readonly int _SrcBlendId = Shader.PropertyToID("_SrcBlend");
        private static readonly int _DstBlendId = Shader.PropertyToID("_DstBlend");
        private static readonly int _ZWriteId   = Shader.PropertyToID("_ZWrite");
        private static readonly int _ZTestId    = Shader.PropertyToID("_ZTest");
        private static readonly int _CullId     = Shader.PropertyToID("_Cull");

        #endregion

        #region Native handles

        // The events object owns the native JPH_DebugRendererSimple, its constructor calls
        // JPH_DebugRendererSimple_Create. _renderer is a non-owning wrapper around the same handle. The renderer
        // runs in buffered mode, so the events object only receives text labels.
        private DebugRendererSimpleEvents _events;
        private DebugRendererSimple _renderer;

        #endregion

        #region Per-frame buffers

        // Vertices as Jolt drew them in the last fan-out. The memory belongs to the native renderer and stays valid
        // until the next fan-out calls NextFrame. A DebugVertex is a float3 position followed by a Color32, the same
        // bytes as _vertexLayout, so it goes to Mesh.SetVertexBufferData without conversion.
        private unsafe DebugVertex* _lineVerts;
        private unsafe DebugVertex* _triVerts;
        private int _lineVertCount;
        private int _triVertCount;

        // Uploaded vertices while bodies with interpolation are followed. A copy of the drawn ones with each body
        // range moved to its interpolated pose.
        private NativeList<DebugVertex> _lineShown;
        private NativeList<DebugVertex> _triShown;

        // Rigid move from the pose a body was drawn at to its interpolated pose, computed as To + Rotation * (v - From).
        private struct Correction
        {
            public float3 From;
            public quaternion Rotation;
            public float3 To;
        }

        // Vertex ranges of the bodies with interpolation in the last fan-out, in draw order.
        private NativeList<DebugBodyRange> _ranges;
        private NativeList<Correction> _corrections;
        private bool _following;

        // Vertex slots allocated in each Mesh. They grow geometrically and never shrink, so
        // SetVertexBufferParams is only called when the capacity is exceeded.
        private int _lineVertCapacity;
        private int _triVertCapacity;

        // Identity index buffers holding 0, 1, 2 up to N-1. Cached and grown geometrically so they are never
        // reallocated mid-frame. Mesh.SetIndices takes a length, so the array is not truncated each step.
        private int[] _lineIndices = Array.Empty<int>();
        private int[] _triIndices = Array.Empty<int>();

        // Labels from OnDrawText3D. Converting the UTF-8 text allocates a string, which is fine because text
        // drawing is rare. Drawn in the scene view with Handles.Label and in the game view with GUI.Label.
        private struct Label { public Vector3 position; public Color color; public string text; public float height; }
        private List<Label> _labels;

        #endregion

        #region Output

        private Mesh _lineMesh;
        private Mesh _triMesh;
        private Material _fallbackMaterial;

        // Child GameObjects with a MeshFilter and MeshRenderer. Graphics.DrawMesh calls are hard to spot in the
        // Frame Debugger and have had edge cases across SRP and the built-in pipeline. A MeshRenderer is the
        // standard path. It renders with the scene, uses the GameObject's layer and shows up in the Frame Debugger
        // as normal draw calls.
        private GameObject _lineGameObject;
        private GameObject _triGameObject;
        private MeshRenderer _lineMeshRenderer;
        private MeshRenderer _triMeshRenderer;

        #endregion

        #region Context menu

        /// <summary>
        /// Resets <see cref="bodySettings"/> to the overlay defaults, with wireframe on and coloring by motion type.
        /// Useful after upgrading the plugin if the serialized field still has the older filled shape defaults.
        /// Choosing Reset on the struct field gives the all-zero C# default instead.
        /// </summary>
        [ContextMenu("Reset Body Settings to Overlay Defaults")]
        private void ResetBodySettingsToDefaults()
        {
            bodySettings = BodyDrawConfig.Default;
#if UNITY_EDITOR
            EditorUtility.SetDirty(this);
#endif
        }

        #endregion

        #region Unity Lifecycle

        private unsafe void OnEnable()
        {
            if (!Jolt.IsInitialized)
            {
                Debug.LogWarning(
                    $"[Jolt] {nameof(JoltDebugRenderer)} on '{name}' enabled but the world isn't initialized. " +
                    "Add a Jolt component to the scene and enter play mode.", this);

                enabled = false;
                return;
            }

            // The events object allocates the native DebugRendererSimple. The same handle is then wrapped as a
            // non-owning DebugRendererSimple, which the PhysicsSystem draw calls accept.
            _events = new DebugRendererSimpleEvents();
            _events.DrawText3D += OnDrawText3D;
            _renderer = new DebugRendererSimple(_events.Handle, ownsHandle: false);

            try
            {
                _renderer.SetBuffered(true);
            }
            catch (EntryPointNotFoundException)
            {
                Debug.LogWarning(
                    $"[Jolt] {nameof(JoltDebugRenderer)} on '{name}' needs a newer joltc native library with the buffered " +
                    "debug renderer. Rebuild or update the native libraries.", this);

                enabled = false;
                return;
            }

            _lineShown = new NativeList<DebugVertex>(0, Allocator.Persistent);
            _triShown  = new NativeList<DebugVertex>(0, Allocator.Persistent);
            _ranges = new NativeList<DebugBodyRange>(64, Allocator.Persistent);
            _corrections = new NativeList<Correction>(64, Allocator.Persistent);
            _labels = new List<Label>();

            // The meshes use the layout in _vertexLayout and start at the configured capacity. Each upload is
            // one SetVertexBufferData<DebugVertex> call, since DebugVertex matches that layout byte for byte.
            _lineMesh = BuildDynamicMesh("Jolt Debug Lines");
            _triMesh  = BuildDynamicMesh("Jolt Debug Triangles");
            EnsureVertexCapacity(_lineMesh, ref _lineVertCapacity, initialVertexCapacity);
            EnsureVertexCapacity(_triMesh,  ref _triVertCapacity,  initialVertexCapacity);

            // Child renderers at the local identity transform. See _lineGameObject for why they are used
            // instead of Graphics.DrawMesh.
            Material mat = EnsureMaterial();
            _lineGameObject = CreateChildRenderer("Jolt Debug Lines (Renderer)", _lineMesh, mat, out _lineMeshRenderer);
            _triGameObject  = CreateChildRenderer("Jolt Debug Triangles (Renderer)", _triMesh, mat, out _triMeshRenderer);

            PhysicsWorld.OnPostPhysicsTick += OnPostPhysicsTick;
            _stateChanged = true;

#if UNITY_EDITOR
            SceneView.duringSceneGui += OnSceneGui;
#endif
        }

        private unsafe void OnDisable()
        {
            PhysicsWorld.OnPostPhysicsTick -= OnPostPhysicsTick;

#if UNITY_EDITOR
            SceneView.duringSceneGui -= OnSceneGui;
#endif

            if (_events != null)
                _events.DrawText3D -= OnDrawText3D;

            // _renderer does not own its handle, so disposing it only clears the wrapper. _events owns the native
            // object and its Dispose frees JPH_DebugRendererSimple along with the vertex buffers.
            _renderer?.Dispose();
            _renderer = null;
            _events?.Dispose();
            _events = null;
            _lineVerts = null;
            _triVerts = null;
            _lineVertCount = 0;
            _triVertCount = 0;

            if (_lineGameObject) DestroyImmediate(_lineGameObject);

            if (_triGameObject)  DestroyImmediate(_triGameObject);

            if (_lineMesh) DestroyImmediate(_lineMesh);

            if (_triMesh) DestroyImmediate(_triMesh);

            if (_fallbackMaterial) DestroyImmediate(_fallbackMaterial);

            _lineMeshRenderer = null;
            _triMeshRenderer = null;

            if (_lineShown.IsCreated) _lineShown.Dispose();

            if (_triShown.IsCreated) _triShown.Dispose();

            if (_ranges.IsCreated) _ranges.Dispose();

            if (_corrections.IsCreated) _corrections.Dispose();

            _following = false;
            _lineVertCapacity = 0;
            _triVertCapacity = 0;
            _labels = null;
        }

        private void LateUpdate()
        {
            if (_stateChanged)
            {
                _stateChanged = false;
                FanOut();
            }
            else if (_following)
            {
                // No new step, only the interpolated poses moved.
                CorrectRanges();

                DebugBodyRange first = _ranges[0];
                DebugBodyRange last = _ranges[_ranges.Length - 1];
                UploadSpan(_lineMesh, _lineShown, (int)first.LineStart, (int)last.LineEnd);
                UploadSpan(_triMesh,  _triShown,  (int)first.TriangleStart, (int)last.TriangleEnd);
            }

            // The MeshRenderers do the drawing. Their material, layer and enabled state follow the inspector
            // every frame, so field changes show at once.
            Material mat = EnsureMaterial();
            if (!mat) return;

            SyncChildRenderer(_lineGameObject, _lineMeshRenderer, mat, _lineVertCount > 0);
            SyncChildRenderer(_triGameObject,  _triMeshRenderer,  mat, _triVertCount > 0);
        }

        private void SyncChildRenderer(GameObject go, MeshRenderer mr, Material mat, bool hasGeometry)
        {
            if (!go || !mr) return;

            if (mr.sharedMaterial != mat) mr.sharedMaterial = mat;

            if (go.layer != layer) go.layer = layer;

            // Turn the renderer off when there is no geometry. That saves an empty draw call and
            // keeps the scene hierarchy gizmo accurate.
            if (mr.enabled != hasGeometry) mr.enabled = hasGeometry;
        }

        private GameObject CreateChildRenderer(string name, Mesh mesh, Material mat, out MeshRenderer mr)
        {
            GameObject go = new GameObject(name)
            {
                hideFlags = HideFlags.HideAndDontSave,
                layer = layer,
            };

            go.transform.SetParent(transform, worldPositionStays: false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mr.allowOcclusionWhenDynamic = false;
            mr.enabled = false; // SyncChildRenderer turns it on when there is geometry.

            return go;
        }

        #endregion

        #region Fan-out

        /// <summary>Number of lines drawn in the last update of the overlay. Shown in the inspector's stats.</summary>
        public int LineCount => _lineVertCount / 2;

        /// <summary>Number of triangles drawn in the last update of the overlay.</summary>
        public int TriangleCount => _triVertCount / 3;

        /// <summary>Number of text labels drawn in the last update of the overlay.</summary>
        public int LabelCount => _labels?.Count ?? 0;

        // Set by each physics tick. The fan-out itself runs once per rendered frame in LateUpdate.
        // Drawing per tick made slow frames take more ticks, each drawing everything again.
        private bool _stateChanged;

        private void OnPostPhysicsTick(float deltaTime) => _stateChanged = true;

        private unsafe void FanOut()
        {
            if (_events == null || _renderer == null || !Jolt.IsInitialized)
                return;

            _labels.Clear();
            _ranges.Clear();
            _following = false;

            // Empties the native vertex buffers and resets Jolt's per-frame counters for some draw modes.
            _renderer.NextFrame();

            // Jolt picks the level of detail of spheres and capsules from the camera distance. Without a
            // camera position it always draws the most detailed level.
            Camera viewer = ViewingCamera();
            if (viewer)
                _renderer.SetCameraPos(JoltMath.ToRVec3(viewer.transform.position));

            PhysicsSystem ps = Jolt.PhysicsSystem;
            PhysicsWorld world = Jolt.PhysicsWorld;

            // Body ranges are recorded only when there are bodies with interpolation to follow.
            bool track = followInterpolation && world != null && world.InterpolatedBodyCount > 0;
            if (drawBodies)
            {
                BodyDrawSettings settings = bodySettings.ToSettings();
                _renderer.DrawBodies(ps, in settings, track);
            }

            // One constraint at a time, so each constraint's drawing can follow its body like the bodies above.
            if (drawConstraints || drawConstraintLimits || drawConstraintReferenceFrame)
                _renderer.DrawConstraints(ps, drawConstraints, drawConstraintLimits, drawConstraintReferenceFrame, track);

            uint lineCount, triCount;
            _lineVerts = _renderer.GetLineVertices(&lineCount);
            _triVerts = _renderer.GetTriangleVertices(&triCount);
            _lineVertCount = (int)lineCount;
            _triVertCount = (int)triCount;

            if (track)
                CollectInterpolatedRanges(world);

            _following = _ranges.Length > 0;
            if (_following)
            {
                CopyVertices(_lineShown, _lineVerts, _lineVertCount);
                CopyVertices(_triShown, _triVerts, _triVertCount);
                CorrectRanges();
            }

            DebugVertex* lines = _following ? (DebugVertex*)_lineShown.GetUnsafeReadOnlyPtr() : _lineVerts;
            DebugVertex* tris = _following ? (DebugVertex*)_triShown.GetUnsafeReadOnlyPtr() : _triVerts;
            Upload(_lineMesh, ref _lineVertCapacity, ref _lineIndices, lines, _lineVertCount, MeshTopology.Lines);
            Upload(_triMesh,  ref _triVertCapacity,  ref _triIndices,  tris,  _triVertCount,  MeshTopology.Triangles);
        }

        // The native renderer records a range for every body that is not static and for every constraint attached to
        // such a body. Only the ranges of bodies with interpolation are kept.
        private unsafe void CollectInterpolatedRanges(PhysicsWorld world)
        {
            uint count;
            DebugBodyRange* ranges = _renderer.GetBodyRanges(&count);
            for (int i = 0; i < count; i++)
            {
                if (world.IsInterpolated(ranges[i].BodyID))
                    _ranges.Add(ranges[i]);
            }
        }

        private static unsafe void CopyVertices(NativeList<DebugVertex> target, DebugVertex* source, int count)
        {
            target.ResizeUninitialized(count);
            if (count > 0)
                UnsafeUtility.MemCpy(target.GetUnsafePtr(), source, (long)count * UnsafeUtility.SizeOf<DebugVertex>());
        }

        // Moves the vertices of every recorded body range from its draw pose to its interpolated pose. Reads the
        // native vertex buffers and writes _lineShown and _triShown.
        private unsafe void CorrectRanges()
        {
            PhysicsWorld world = Jolt.PhysicsWorld;
            float alpha = PhysicsTransformSync.InterpolationAlpha;
            int count = _ranges.Length;
            _corrections.ResizeUninitialized(count);

            NativeArray<DebugBodyRange> ranges = _ranges.AsArray();
            NativeArray<Correction> corrections = _corrections.AsArray();
            for (int i = 0; i < count; i++)
            {
                DebugBodyRange r = ranges[i];
                Correction c = new Correction { From = r.Position, Rotation = quaternion.identity, To = r.Position };

                if (world != null && world.TryGetInterpolatedPose(r.BodyID, alpha, out float3 position, out quaternion rotation))
                {
                    c.Rotation = math.mul(rotation, math.conjugate(r.Rotation));
                    c.To = position;
                }

                corrections[i] = c;
            }

            new CorrectRangesJob
            {
                Ranges = ranges,
                Corrections = corrections,
                Lines = _lineVerts,
                Triangles = _triVerts,
                ShownLines = _lineShown.AsArray(),
                ShownTriangles = _triShown.AsArray(),
            }.Run();
        }

        [BurstCompile]
        private unsafe struct CorrectRangesJob : IJob
        {
            [ReadOnly] public NativeArray<DebugBodyRange> Ranges;
            [ReadOnly] public NativeArray<Correction> Corrections;
            [NativeDisableUnsafePtrRestriction] public DebugVertex* Lines;
            [NativeDisableUnsafePtrRestriction] public DebugVertex* Triangles;
            public NativeArray<DebugVertex> ShownLines;
            public NativeArray<DebugVertex> ShownTriangles;

            public void Execute()
            {
                for (int i = 0; i < Ranges.Length; i++)
                {
                    DebugBodyRange r = Ranges[i];
                    Correction c = Corrections[i];
                    Apply(Lines, ShownLines, (int)r.LineStart, (int)r.LineEnd, c);
                    Apply(Triangles, ShownTriangles, (int)r.TriangleStart, (int)r.TriangleEnd, c);
                }
            }

            private static void Apply(DebugVertex* source, NativeArray<DebugVertex> target, int start, int end, in Correction c)
            {
                for (int j = start; j < end; j++)
                {
                    DebugVertex v = source[j];
                    v.Position = c.To + math.rotate(c.Rotation, v.Position - c.From);
                    target[j] = v;
                }
            }
        }

        /// <summary>
        /// Centroid of the vertices shown for a body with interpolation in the current frame. False when the last
        /// fan-out recorded no range for the body. For tests and measurements.
        /// </summary>
        internal bool TryGetShownCentroid(BodyID bodyID, out Vector3 centroid)
        {
            centroid = default;
            if (!_following)
                return false;

            NativeArray<DebugVertex> lines = _lineShown.AsArray();
            NativeArray<DebugVertex> tris = _triShown.AsArray();
            foreach (DebugBodyRange r in _ranges)
            {
                if (r.BodyID.Id != bodyID.Id)
                    continue;

                float3 sum = float3.zero;
                for (int j = (int)r.LineStart; j < r.LineEnd; j++) sum += lines[j].Position;
                for (int j = (int)r.TriangleStart; j < r.TriangleEnd; j++) sum += tris[j].Position;

                int n = (int)(r.LineEnd - r.LineStart + r.TriangleEnd - r.TriangleStart);
                centroid = sum / n;
                return true;
            }

            return false;
        }

        // The camera the user is looking through. That is the Scene view while it has focus, else the main camera.
        private static Camera ViewingCamera()
        {
#if UNITY_EDITOR
            SceneView sceneView = SceneView.lastActiveSceneView;
            if (sceneView && sceneView.camera && EditorWindow.focusedWindow == sceneView)
                return sceneView.camera;
#endif

            return Camera.main;
        }

        private static unsafe void Upload(Mesh mesh, ref int capacity, ref int[] indices, DebugVertex* vertices, int vertexCount, MeshTopology topology)
        {
            if (vertexCount == 0)
            {
                // Mesh.Clear would shrink the GPU vertex buffer to zero, invalidating the cached capacity and
                // forcing a reallocation next frame. LateUpdate disables the renderer when there are no vertices,
                // so stale buffer contents are never drawn.
                return;
            }

            EnsureVertexCapacity(mesh, ref capacity, vertexCount);

            // A view of the vertices without copying them. The memory is either the native renderer's buffer or
            // one of the shown lists.
            NativeArray<DebugVertex> view = NativeArrayUnsafeUtility.ConvertExistingDataToNativeArray<DebugVertex>(vertices, vertexCount, Allocator.None);
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            NativeArrayUnsafeUtility.SetAtomicSafetyHandle(ref view, AtomicSafetyHandle.GetTempMemoryHandle());
#endif

            mesh.SetVertexBufferData(view, dataStart: 0, meshBufferStart: 0, count: vertexCount, stream: 0, MeshUpdateFlags.Default);

            EnsureIdentityIndices(ref indices, vertexCount);
            mesh.SetIndices(indices, 0, vertexCount, topology, submesh: 0, calculateBounds: false);

            // Wide static bounds so the mesh never gets frustum-culled when the camera is inside the world.
            mesh.bounds = HugeBounds;
        }

        // Uploads the vertices from start up to end again after CorrectRanges moved them. The index buffer is unchanged.
        private static void UploadSpan(Mesh mesh, NativeList<DebugVertex> vertices, int start, int end)
        {
            if (end <= start)
                return;

            mesh.SetVertexBufferData(vertices.AsArray(), dataStart: start, meshBufferStart: start, count: end - start, stream: 0,
                MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds);
        }

        private static readonly Bounds HugeBounds = new Bounds(Vector3.zero, Vector3.one * 1e9f);

        // Position as float3 followed by Color as 4 unsigned normalized bytes, 16 bytes in total. Matches the
        // DebugVertex struct exactly, so SetVertexBufferData<DebugVertex> copies the vertices straight into the GPU buffer.
        private static readonly VertexAttributeDescriptor[] _vertexLayout = new[]
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, dimension: 3),
            new VertexAttributeDescriptor(VertexAttribute.Color,    VertexAttributeFormat.UNorm8,  dimension: 4),
        };

        private static Mesh BuildDynamicMesh(string name)
        {
            Mesh m = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.MarkDynamic();
            m.indexFormat = IndexFormat.UInt32;
            return m;
        }

        // Grows the mesh's vertex buffer to at least required slots, in powers of two. SetVertexBufferParams
        // reallocates the GPU buffer and leaves its contents undefined, so it is only called when more space is
        // needed. SetVertexBufferData then fills the slots in use.
        private static void EnsureVertexCapacity(Mesh mesh, ref int capacity, int required)
        {
            if (capacity >= required)
                return;

            int newCap = capacity < 256 ? 256 : capacity;
            while (newCap < required) newCap *= 2;

            mesh.SetVertexBufferParams(newCap, _vertexLayout);
            capacity = newCap;
        }

        private static void EnsureIdentityIndices(ref int[] cache, int required)
        {
            if (cache.Length >= required)
                return;

            int newCap = cache.Length < 256 ? 256 : cache.Length;
            while (newCap < required) newCap *= 2;

            int[] grown = new int[newCap];
            for (int i = 0; i < newCap; i++) grown[i] = i;
            cache = grown;
        }

        #endregion

        #region Callbacks

        // Text labels are the only callback left. Jolt draws few of them, so converting the text is cheap enough.

        private unsafe void OnDrawText3D(JoltRVec3* position, byte* text, Color32 color, float height)
        {
            if (!drawText) return;

            _labels.Add(new Label
            {
                position = new Vector3((float)position->x, (float)position->y, (float)position->z),
                text = Utf8ToString(text),
                color = (Color)color,
                height = height,
            });
        }

        private static unsafe string Utf8ToString(byte* p)
        {
            if (p == null) return string.Empty;

            int len = 0;
            while (p[len] != 0) len++;

            if (len == 0) return string.Empty;

            return System.Text.Encoding.UTF8.GetString(p, len);
        }

        #endregion

        #region Material

        private Material EnsureMaterial()
        {
            // An assigned override wins unless it is a stale material with a missing shader, which Unity draws
            // pink or black. Such a material used to break the overlay silently, so warn and fall back to the
            // built-in shader instead.
            if (material)
            {
                if (material.shader)
                    return material;

                Debug.LogWarning(
                    $"[Jolt] {nameof(JoltDebugRenderer)} on '{name}' has a Material assigned with a null/missing shader. " +
                    "Clear the Material field (or fix that material) — falling back to Hidden/Internal-Colored for now.", this);
            }

            if (_fallbackMaterial) return _fallbackMaterial;

            // Hidden/Internal-Colored is Unity's vertex color shader used by Gizmos.DrawLine and GL.LINES.
            // It is always present and works in URP, HDRP and the built-in pipeline. Its blend, depth test and
            // cull state are material properties, set once below to suit an overlay.
            Shader shader = Shader.Find("Hidden/Internal-Colored");
            if (!shader)
            {
                Debug.LogError(
                    $"[Jolt] {nameof(JoltDebugRenderer)} could not find 'Hidden/Internal-Colored'. " +
                    "This is a Unity built-in and should always exist — your project may be broken.", this);

                return null;
            }

            _fallbackMaterial = new Material(shader)
            {
                name = "Jolt Debug (Internal-Colored)",
                hideFlags = HideFlags.HideAndDontSave,
            };

            // Alpha blend with no depth write and a depth test that always passes, so the overlay shows through
            // walls and the skybox. No backface culling, and it renders last so it sits on top of everything.
            _fallbackMaterial.SetInt(_SrcBlendId, (int)BlendMode.SrcAlpha);
            _fallbackMaterial.SetInt(_DstBlendId, (int)BlendMode.OneMinusSrcAlpha);
            _fallbackMaterial.SetInt(_ZWriteId,   0);
            _fallbackMaterial.SetInt(_ZTestId,    (int)CompareFunction.Always);
            _fallbackMaterial.SetInt(_CullId,     (int)CullMode.Off);
            _fallbackMaterial.renderQueue = (int)RenderQueue.Overlay;

            return _fallbackMaterial;
        }

        #endregion

        #region Body draw config

        /// <summary>
        /// Serializable mirror of the generated <see cref="BodyDrawSettings"/> struct, so the inspector can
        /// edit each toggle in a foldout. The generated struct is a P/Invoke layout type and not
        /// <c>[Serializable]</c>, so it is wrapped rather than embedded.
        ///
        /// <para>The field order matches the generated struct to keep diffs against future Jolt updates obvious.
        /// Jolt's own <c>BodyManager::DrawSettings</c> defaults only turn on <c>DrawShape</c>, color shapes by motion
        /// type and color soft body constraints by constraint type. <see cref="Default"/> also turns on wireframe.</para>
        /// </summary>
        [Serializable]
        public struct BodyDrawConfig
        {
            /// <summary>Draws the GetSupport function Jolt uses for convex collision detection.</summary>
            [Tooltip("Draw the GetSupport() function used for convex collision detection.")]
            public bool drawGetSupportFunction;
            /// <summary>With <see cref="drawGetSupportFunction"/> on, also draws the input direction that maps to each support point.</summary>
            [Tooltip("When drawing the support function, also draw the input direction that mapped to each support point.")]
            public bool drawSupportDirection;
            /// <summary>Draws the faces found colliding during collision detection.</summary>
            [Tooltip("Draw the faces that were found colliding during collision detection.")]
            public bool drawGetSupportingFace;

            /// <summary>Draws the shape of every body.</summary>
            [Tooltip("Draw the shapes of all bodies.")]
            public bool drawShape;
            /// <summary>Draws shapes as wireframes instead of solid triangles. Only used when <see cref="drawShape"/> is on.</summary>
            [Tooltip("When Draw Shape is on, render shapes in wireframe instead of solid.")]
            public bool drawShapeWireframe;
            /// <summary>How shapes are colored, for example by motion type, sleep state or island.</summary>
            [Tooltip("Color scheme used for shapes, for example by motion type, sleep state or island.")]
            public BodyShapeColor drawShapeColor;

            /// <summary>Draws the bounding box of each body.</summary>
            [Tooltip("Draw a bounding box per body.")]
            public bool drawBoundingBox;
            /// <summary>Draws the center of mass transform of each body.</summary>
            [Tooltip("Draw the center of mass transform for each body.")]
            public bool drawCenterOfMassTransform;
            /// <summary>Draws the world transform of each body, which can differ from the center of mass.</summary>
            [Tooltip("Draw the world transform of each body, which can differ from the center of mass.")]
            public bool drawWorldTransform;
            /// <summary>Draws the linear and angular velocity of each body.</summary>
            [Tooltip("Draw the linear/angular velocity vector for each body.")]
            public bool drawVelocity;
            /// <summary>Draws the mass and inertia of each body as a box with the same inertia.</summary>
            [Tooltip("Draw the mass and inertia of each body as the equivalent box.")]
            public bool drawMassAndInertia;
            /// <summary>Draws the stats the sleep test uses for each body.</summary>
            [Tooltip("Draw sleeping-algorithm stats for each body.")]
            public bool drawSleepStats;

            /// <summary>Draws the vertices of soft bodies.</summary>
            [Tooltip("Draw the vertices of soft bodies.")]
            public bool drawSoftBodyVertices;
            /// <summary>Draws the velocity of each soft body vertex.</summary>
            [Tooltip("Draw the velocity vector of each soft-body vertex.")]
            public bool drawSoftBodyVertexVelocities;
            /// <summary>Draws soft body edge constraints.</summary>
            [Tooltip("Draw soft-body edge constraints.")]
            public bool drawSoftBodyEdgeConstraints;
            /// <summary>Draws soft body bend constraints.</summary>
            [Tooltip("Draw soft-body bend constraints.")]
            public bool drawSoftBodyBendConstraints;
            /// <summary>Draws soft body volume constraints.</summary>
            [Tooltip("Draw soft-body volume constraints.")]
            public bool drawSoftBodyVolumeConstraints;
            /// <summary>Draws soft body skin constraints.</summary>
            [Tooltip("Draw soft-body skin constraints.")]
            public bool drawSoftBodySkinConstraints;
            /// <summary>Draws soft body long range attachment constraints.</summary>
            [Tooltip("Draw soft-body Long-Range Attachment constraints.")]
            public bool drawSoftBodyLRAConstraints;
            /// <summary>Draws soft body rods.</summary>
            [Tooltip("Draw soft-body rods.")]
            public bool drawSoftBodyRods;
            /// <summary>Draws the state of each soft body rod, its orientation and angular velocity.</summary>
            [Tooltip("Draw the rod states of soft bodies, their orientation and angular velocity.")]
            public bool drawSoftBodyRodStates;
            /// <summary>Draws soft body rod bend and twist constraints.</summary>
            [Tooltip("Draw rod bend-twist constraints for soft bodies.")]
            public bool drawSoftBodyRodBendTwistConstraints;
            /// <summary>Draws the predicted bounds of each soft body.</summary>
            [Tooltip("Draw the predicted bounds of each soft body.")]
            public bool drawSoftBodyPredictedBounds;
            /// <summary>How soft body constraints are colored.</summary>
            [Tooltip("Color scheme used for soft-body constraints.")]
            public SoftBodyConstraintColor drawSoftBodyConstraintColor;

            /// <summary>Defaults for a Unity overlay. Shapes are drawn as wireframes so the overlay doesn't paint
            /// solid triangles over the scene meshes, colored by motion type, and soft body constraints are
            /// colored by constraint type. Jolt's stock <c>BodyManager::DrawSettings</c> defaults assume a
            /// separate debug render target. Turn <c>drawShapeWireframe</c> off for filled shapes.</summary>
            public static BodyDrawConfig Default => new BodyDrawConfig
            {
                drawShape = true,
                drawShapeWireframe = true,
                drawShapeColor = BodyShapeColor.MotionTypeColor,
                drawSoftBodyConstraintColor = SoftBodyConstraintColor.ConstraintType,
            };

            /// <summary>Copies this config's fields into a fresh <see cref="BodyDrawSettings"/> for the native call.</summary>
            public BodyDrawSettings ToSettings()
            {
                return new BodyDrawSettings
                {
                    DrawGetSupportFunction = drawGetSupportFunction,
                    DrawSupportDirection = drawSupportDirection,
                    DrawGetSupportingFace = drawGetSupportingFace,
                    DrawShape = drawShape,
                    DrawShapeWireframe = drawShapeWireframe,
                    DrawShapeColor = drawShapeColor,
                    DrawBoundingBox = drawBoundingBox,
                    DrawCenterOfMassTransform = drawCenterOfMassTransform,
                    DrawWorldTransform = drawWorldTransform,
                    DrawVelocity = drawVelocity,
                    DrawMassAndInertia = drawMassAndInertia,
                    DrawSleepStats = drawSleepStats,
                    DrawSoftBodyVertices = drawSoftBodyVertices,
                    DrawSoftBodyVertexVelocities = drawSoftBodyVertexVelocities,
                    DrawSoftBodyEdgeConstraints = drawSoftBodyEdgeConstraints,
                    DrawSoftBodyBendConstraints = drawSoftBodyBendConstraints,
                    DrawSoftBodyVolumeConstraints = drawSoftBodyVolumeConstraints,
                    DrawSoftBodySkinConstraints = drawSoftBodySkinConstraints,
                    DrawSoftBodyLRAConstraints = drawSoftBodyLRAConstraints,
                    DrawSoftBodyRods = drawSoftBodyRods,
                    DrawSoftBodyRodStates = drawSoftBodyRodStates,
                    DrawSoftBodyRodBendTwistConstraints = drawSoftBodyRodBendTwistConstraints,
                    DrawSoftBodyPredictedBounds = drawSoftBodyPredictedBounds,
                    DrawSoftBodyConstraintColor = drawSoftBodyConstraintColor,
                };
            }
        }

        #endregion

        #region Text rendering

        // One reusable GUIStyle, so labels don't allocate every frame. Its color is set per label. It is created
        // lazily in OnGUI, where GUI.skin is always available.
        private GUIStyle _gameLabelStyle;

#if UNITY_EDITOR
        // Scene view labels use the editor-only Handles.Label, with their own style so the two views can be
        // sized differently.
        private GUIStyle _sceneLabelStyle;

        private void OnSceneGui(SceneView view)
        {
            if (!drawText || _labels == null || _labels.Count == 0)
                return;

            if (_sceneLabelStyle == null)
                _sceneLabelStyle = new GUIStyle(EditorStyles.miniLabel);

            for (int i = 0; i < _labels.Count; i++)
            {
                Label lbl = _labels[i];
                _sceneLabelStyle.normal.textColor = lbl.color;
                Handles.Label(lbl.position, lbl.text, _sceneLabelStyle);
            }
        }
#endif

        // Game view text. OnGUI runs outside camera render passes, so Camera.current is usually null and the
        // camera is found here. Camera.main is used, falling back to Camera.current when no camera has the
        // MainCamera tag. The projection is cheap. GUI.Label allocates per call, which is fine for a debug
        // overlay with a few dozen labels.
        private void OnGUI()
        {
            if (!drawText || _labels == null || _labels.Count == 0)
                return;

            if (Event.current.type != EventType.Repaint)
                return;

            Camera cam = Camera.main;
            if (!cam)
            {
                // No camera has the MainCamera tag. Camera.current avoids the per-frame allocation of
                // Camera.allCameras. It is set when OnGUI runs inside a SceneView's GUI and null in the game view.
                cam = Camera.current;
                if (!cam) return;
            }

#if UNITY_EDITOR
            // Inside a SceneView's GUI, Camera.current is the scene camera. OnSceneGui already drew the labels
            // there with Handles.Label.
            if (Camera.current
                && SceneView.currentDrawingSceneView
                && SceneView.currentDrawingSceneView.camera == Camera.current)
                return;
#endif

            if (_gameLabelStyle == null)
            {
                _gameLabelStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 11,
                };
            }

            float screenHeight = Screen.height;

            for (int i = 0; i < _labels.Count; i++)
            {
                Label lbl = _labels[i];
                Vector3 screen = cam.WorldToScreenPoint(lbl.position);

                if (screen.z <= 0f) continue; // Behind the camera.

                _gameLabelStyle.normal.textColor = lbl.color;
                // GUI Y runs top down, screen Y runs bottom up.
                Rect rect = new Rect(screen.x - 64f, screenHeight - screen.y - 8f, 128f, 16f);
                GUI.Label(rect, lbl.text, _gameLabelStyle);
            }
        }

        #endregion
    }
}
