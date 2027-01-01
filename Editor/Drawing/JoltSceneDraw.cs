using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Line and triangle drawing for the scene view only. It is the editor counterpart to
    /// <see cref="JoltDebugRenderer"/> and uses the same packed position and color vertex stream, the
    /// Hidden/Internal-Colored material and geometric mesh capacity growth. It draws immediately with
    /// <see cref="Graphics.DrawMeshNow"/> inside an editor's <c>OnSceneGUI</c> instead of through a MeshRenderer.
    ///
    /// <para><see cref="Gizmos"/> has one global color, no batching control, no custom blend states and no
    /// triangles. Its built-in primitives such as <c>DrawWireSphere</c> have fixed segment counts that look
    /// chunky, and it can't easily draw through walls. This class covers all of that with a small API.</para>
    ///
    /// <para>Override <c>DrawSceneOverlay</c> on JoltEditorBase and call the drawing methods.
    /// JoltEditorBase opens and closes the <see cref="Scope"/> for you. A standalone editor can call
    /// <c>using (JoltSceneDraw.Begin()) { ... }</c> itself.</para>
    /// <code>
    /// public override void DrawSceneOverlay()
    /// {
    ///     TaperedCylinderPhysicsShape shape = (TaperedCylinderPhysicsShape)target;
    ///     JoltSceneDraw.WireTaperedCylinder(shape.transform.localToWorldMatrix,
    ///         shape.TopRadius, shape.BottomRadius, shape.HalfHeight, Color.cyan);
    /// }
    /// </code>
    ///
    /// <para>The two meshes and the material are created on first use and destroyed on assembly reload. The hot
    /// path makes no garbage. Primitives append into pooled <see cref="List{T}"/>s and uploads use
    /// <see cref="Mesh.SetVertexBufferData{T}(List{T},int,int,int,int,MeshUpdateFlags)"/>.</para>
    /// </summary>
    [InitializeOnLoad]
    public static class JoltSceneDraw
    {
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct Vertex
        {
            /// <summary>World space position.</summary>
            public Vector3 position;

            /// <summary>Vertex color.</summary>
            public Color32 color;
        }

        // Matches Vertex byte for byte. Position then color in a single interleaved stream.
        private static readonly VertexAttributeDescriptor[] Layout = new[]
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color,    VertexAttributeFormat.UNorm8,  4),
        };

        private static readonly List<Vertex> LineVerts = new(1024);
        private static readonly List<Vertex> TriVerts  = new(1024);

        private static Mesh _lineMesh;
        private static Mesh _triMesh;
        private static int _lineCap;
        private static int _triCap;
        private static int[] _identityIndices = Array.Empty<int>();
        private static Material _material;

        // Bounds larger than any camera view, so frustum culling never drops the mesh wherever the
        // scene camera is.
        private static readonly Bounds _hugeBounds = new(Vector3.zero, Vector3.one * 1e9f);

        static JoltSceneDraw()
        {
            AssemblyReloadEvents.beforeAssemblyReload += DestroyResources;
            EditorApplication.quitting += DestroyResources;
        }

        private static void DestroyResources()
        {
            if (_lineMesh) UnityEngine.Object.DestroyImmediate(_lineMesh);

            if (_triMesh)  UnityEngine.Object.DestroyImmediate(_triMesh);

            if (_material) UnityEngine.Object.DestroyImmediate(_material);

            _lineMesh = null;
            _triMesh = null;
            _material = null;
            _lineCap = 0;
            _triCap = 0;
            LineVerts.Clear();
            TriVerts.Clear();
        }

        /// <summary>
        /// Batch handle. Open one at the start of your <c>OnSceneGUI</c> drawing, add primitives and let it
        /// dispose. <see cref="Dispose"/> calls <see cref="Flush"/>.
        ///
        /// <para>Several scopes per frame work, but each issues its own draw calls. Group everything into one
        /// scope for the fewest GPU calls.</para>
        /// </summary>
        public readonly struct Scope : IDisposable
        {
            /// <summary>Draws everything added since the scope opened. Same as <see cref="Flush"/>.</summary>
            public void Dispose() => Flush();
        }

        /// <summary>Opens a new batch. Pair with <c>using</c>.</summary>
        public static Scope Begin() => default;

        /// <summary>
        /// Uploads the accumulated lines and triangles to the GPU and submits one <c>DrawMeshNow</c> per
        /// non-empty topology. Events other than Repaint skip the render but still clear the buffers, so
        /// Layout and MouseMove passes don't pile up stale vertices.
        /// </summary>
        public static void Flush()
        {
            bool isRepaint = Event.current != null && Event.current.type == EventType.Repaint;

            if (isRepaint && (LineVerts.Count > 0 || TriVerts.Count > 0))
            {
                EnsureResources();
                _material.SetPass(0);
                FlushOne(_lineMesh, LineVerts, ref _lineCap, MeshTopology.Lines);
                FlushOne(_triMesh,  TriVerts,  ref _triCap,  MeshTopology.Triangles);
            }

            LineVerts.Clear();
            TriVerts.Clear();
        }

        private static void FlushOne(Mesh mesh, List<Vertex> verts, ref int cap, MeshTopology topology)
        {
            int count = verts.Count;
            if (count == 0) return;

            EnsureVertexCapacity(mesh, ref cap, count);
            mesh.SetVertexBufferData(verts, dataStart: 0, meshBufferStart: 0, count: count, stream: 0, MeshUpdateFlags.Default);

            EnsureIdentityIndices(count);
            mesh.SetIndices(_identityIndices, 0, count, topology, submesh: 0, calculateBounds: false);
            mesh.bounds = _hugeBounds;

            Graphics.DrawMeshNow(mesh, Matrix4x4.identity);
        }

        private static void EnsureResources()
        {
            if (!_material)
            {
                Shader shader = Shader.Find("Hidden/Internal-Colored");
                _material = new Material(shader)
                {
                    name = "Jolt Scene Draw",
                    hideFlags = HideFlags.HideAndDontSave,
                };

                // Alpha blend, no depth write and always on top. Matches JoltDebugRenderer so the editor
                // and runtime drawing look the same.
                _material.SetInt(Shader.PropertyToID("_SrcBlend"), (int)BlendMode.SrcAlpha);
                _material.SetInt(Shader.PropertyToID("_DstBlend"), (int)BlendMode.OneMinusSrcAlpha);
                _material.SetInt(Shader.PropertyToID("_ZWrite"),   0);
                _material.SetInt(Shader.PropertyToID("_ZTest"),    (int)CompareFunction.Always);
                _material.SetInt(Shader.PropertyToID("_Cull"),     (int)CullMode.Off);
                _material.renderQueue = (int)RenderQueue.Overlay;
            }

            if (!_lineMesh) _lineMesh = BuildMesh("Jolt Scene Draw Lines");

            if (!_triMesh)  _triMesh  = BuildMesh("Jolt Scene Draw Triangles");
        }

        private static Mesh BuildMesh(string name)
        {
            Mesh m = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.MarkDynamic();
            m.indexFormat = IndexFormat.UInt32;
            return m;
        }

        private static void EnsureVertexCapacity(Mesh mesh, ref int cap, int required)
        {
            if (cap >= required) return;

            int newCap = cap < 256 ? 256 : cap;
            while (newCap < required) newCap *= 2;
            mesh.SetVertexBufferParams(newCap, Layout);
            cap = newCap;
        }

        private static void EnsureIdentityIndices(int required)
        {
            if (_identityIndices.Length >= required) return;

            int newCap = _identityIndices.Length < 256 ? 256 : _identityIndices.Length;
            while (newCap < required) newCap *= 2;
            int[] grown = new int[newCap];
            for (int i = 0; i < newCap; i++) grown[i] = i;
            _identityIndices = grown;
        }

        // Primitive append. These are the only two methods that touch the buffers.

        /// <summary>Appends a single line segment with one colour applied to both endpoints.</summary>
        public static void Line(Vector3 a, Vector3 b, Color color)
        {
            Color32 c = color;
            LineVerts.Add(new Vertex { position = a, color = c });
            LineVerts.Add(new Vertex { position = b, color = c });
        }

        /// <summary>Appends a single triangle with one colour applied to all three vertices.</summary>
        public static void Triangle(Vector3 a, Vector3 b, Vector3 c, Color color)
        {
            Color32 col = color;
            TriVerts.Add(new Vertex { position = a, color = col });
            TriVerts.Add(new Vertex { position = b, color = col });
            TriVerts.Add(new Vertex { position = c, color = col });
        }

        /// <summary>
        /// Wire disc in world space. <paramref name="normal"/> need not be normalised. The default of
        /// 32 segments is smooth enough for shape outlines at normal scales without huge line counts on
        /// large compound bodies.
        /// </summary>
        public static void WireDisc(Vector3 center, Vector3 normal, float radius, Color color, int segments = 32)
        {
            if (radius <= 0f || segments < 3) return;

            // Pick any two orthogonal vectors in the plane perpendicular to normal.
            Vector3 n = normal.sqrMagnitude > 1e-8f ? normal.normalized : Vector3.up;
            Vector3 tangent = Vector3.Cross(n, Vector3.right);

            if (tangent.sqrMagnitude < 1e-6f) tangent = Vector3.Cross(n, Vector3.forward);

            tangent.Normalize();
            Vector3 bitangent = Vector3.Cross(n, tangent);

            float step = 2f * Mathf.PI / segments;
            Vector3 prev = center + tangent * radius;
            for (int i = 1; i <= segments; i++)
            {
                float a = step * i;
                Vector3 next = center + (Mathf.Cos(a) * tangent + Mathf.Sin(a) * bitangent) * radius;
                Line(prev, next, color);
                prev = next;
            }
        }

        /// <summary>Wire box centered at the origin of <paramref name="localToWorld"/>, drawn as the 12 edges
        /// of a box with the given local half extents, as Jolt stores them.</summary>
        public static void WireBox(Matrix4x4 localToWorld, Vector3 halfExtents, Color color)
        {
            Vector3 h = halfExtents;
            Span<Vector3> c = stackalloc Vector3[8];
            c[0] = localToWorld.MultiplyPoint3x4(new Vector3(-h.x, -h.y, -h.z));
            c[1] = localToWorld.MultiplyPoint3x4(new Vector3( h.x, -h.y, -h.z));
            c[2] = localToWorld.MultiplyPoint3x4(new Vector3( h.x, -h.y,  h.z));
            c[3] = localToWorld.MultiplyPoint3x4(new Vector3(-h.x, -h.y,  h.z));
            c[4] = localToWorld.MultiplyPoint3x4(new Vector3(-h.x,  h.y, -h.z));
            c[5] = localToWorld.MultiplyPoint3x4(new Vector3( h.x,  h.y, -h.z));
            c[6] = localToWorld.MultiplyPoint3x4(new Vector3( h.x,  h.y,  h.z));
            c[7] = localToWorld.MultiplyPoint3x4(new Vector3(-h.x,  h.y,  h.z));

            // Bottom and top rings.
            Line(c[0], c[1], color); Line(c[1], c[2], color); Line(c[2], c[3], color); Line(c[3], c[0], color);
            Line(c[4], c[5], color); Line(c[5], c[6], color); Line(c[6], c[7], color); Line(c[7], c[4], color);
            // Verticals.
            Line(c[0], c[4], color); Line(c[1], c[5], color); Line(c[2], c[6], color); Line(c[3], c[7], color);
        }

        /// <summary>
        /// Wireframe sphere drawn as three orthogonal great circles, the outline seen from each axis. It costs
        /// 3 times <paramref name="segments"/> lines and reads as a sphere from any angle without the chunky look
        /// of <see cref="Gizmos.DrawWireSphere"/>.
        /// </summary>
        public static void WireSphere(Vector3 center, float radius, Color color, int segments = 32)
        {
            if (radius <= 0f) return;

            WireDisc(center, Vector3.right,   radius, color, segments);
            WireDisc(center, Vector3.up,      radius, color, segments);
            WireDisc(center, Vector3.forward, radius, color, segments);
        }

        /// <summary>Wire cylinder centred at the origin with its axis along local Y and a height of
        /// <c>2 * halfHeight</c>. Every segment gets a side line, so the cylinder reads as a tube.</summary>
        public static void WireCylinder(Matrix4x4 localToWorld, float radius, float halfHeight, Color color, int segments = 24)
        {
            WireTaperedCylinder(localToWorld, radius, radius, halfHeight, color, segments);
        }

        /// <summary>
        /// Wire tapered cylinder centred at the origin with its axis along local Y. The top cap sits at
        /// +<paramref name="halfHeight"/> with radius <paramref name="topRadius"/> and the bottom cap at
        /// -<paramref name="halfHeight"/> with radius <paramref name="bottomRadius"/>.
        ///
        /// <para>Every segment gets a side line. With only 4 side lines the taper is hard to see when the
        /// camera isn't aligned with one of them.</para>
        /// </summary>
        public static void WireTaperedCylinder(Matrix4x4 localToWorld, float topRadius, float bottomRadius, float halfHeight, Color color, int segments = 24)
        {
            if (segments < 3) segments = 3;

            float topR = Mathf.Max(0f, topRadius);
            float botR = Mathf.Max(0f, bottomRadius);
            float h = Mathf.Max(0f, halfHeight);

            Vector3 topLocal = new(0f, h, 0f);
            Vector3 botLocal = new(0f, -h, 0f);

            float step = 2f * Mathf.PI / segments;

            // Start with the spoke at angle 0, so each step connects to the previous one without a wrap-around branch.
            Vector3 prevTop = localToWorld.MultiplyPoint3x4(topLocal + new Vector3(topR, 0f, 0f));
            Vector3 prevBot = localToWorld.MultiplyPoint3x4(botLocal + new Vector3(botR, 0f, 0f));

            for (int i = 1; i <= segments; i++)
            {
                float a = step * i;
                float ca = Mathf.Cos(a);
                float sa = Mathf.Sin(a);

                Vector3 currTop = localToWorld.MultiplyPoint3x4(topLocal + new Vector3(ca * topR, 0f, sa * topR));
                Vector3 currBot = localToWorld.MultiplyPoint3x4(botLocal + new Vector3(ca * botR, 0f, sa * botR));

                Line(prevTop, currTop, color);  // Top cap edge.
                Line(prevBot, currBot, color);  // Bottom cap edge.
                Line(currTop, currBot, color);  // Side line, one per segment.

                prevTop = currTop;
                prevBot = currBot;
            }
        }

        /// <summary>
        /// Wire capsule centred at the origin with its axis along local Y. A cylinder of length
        /// <c>2 * halfHeightOfCylinder</c> capped by two hemispheres of <paramref name="radius"/>.
        /// </summary>
        public static void WireCapsule(Matrix4x4 localToWorld, float radius, float halfHeightOfCylinder, Color color, int segments = 24)
        {
            if (segments < 3) segments = 3;

            float r = Mathf.Max(0f, radius);
            float h = Mathf.Max(0f, halfHeightOfCylinder);

            WireCylinder(localToWorld, r, h, color, segments);

            // Each hemisphere is a cap ring and two side arcs.
            Vector3 topLocal = new(0f, h, 0f);
            Vector3 botLocal = new(0f, -h, 0f);
            HemisphereArc(localToWorld, topLocal, r, color, segments, Vector3.up);
            HemisphereArc(localToWorld, botLocal, r, color, segments, Vector3.down);
        }

        // Draws three arcs centred on center. One is the ring at the cap edge in local XZ. The other two are
        // half circles that bulge along direction, the dome outline seen from the X and Z axes.
        private static void HemisphereArc(Matrix4x4 localToWorld, Vector3 center, float radius, Color color, int segments, Vector3 direction)
        {
            WireArcLocal(localToWorld, center, Vector3.right, Vector3.forward, radius, color, segments, 0f, 2f * Mathf.PI);
            float start = direction.y > 0 ? 0f : Mathf.PI;
            float end   = direction.y > 0 ? Mathf.PI : 2f * Mathf.PI;
            WireArcLocal(localToWorld, center, Vector3.right,   Vector3.up,      radius, color, Mathf.Max(3, segments / 2), start, end);
            WireArcLocal(localToWorld, center, Vector3.forward, Vector3.up,      radius, color, Mathf.Max(3, segments / 2), start, end);
        }

        // Local space arc in the plane spanned by axisU and axisV, centred on center and swept from
        // startAngle to endAngle in radians. Used by the capsule hemispheres.
        private static void WireArcLocal(Matrix4x4 localToWorld, Vector3 center, Vector3 axisU, Vector3 axisV, float radius, Color color, int segments, float startAngle, float endAngle)
        {
            float span = endAngle - startAngle;
            float step = span / segments;
            Vector3 prev = localToWorld.MultiplyPoint3x4(center + (Mathf.Cos(startAngle) * axisU + Mathf.Sin(startAngle) * axisV) * radius);
            for (int i = 1; i <= segments; i++)
            {
                float a = startAngle + step * i;
                Vector3 curr = localToWorld.MultiplyPoint3x4(center + (Mathf.Cos(a) * axisU + Mathf.Sin(a) * axisV) * radius);
                Line(prev, curr, color);
                prev = curr;
            }
        }

        /// <summary>
        /// Arrow from <paramref name="from"/> to <paramref name="to"/>. The head is two small lines flaring
        /// back from the tip. <paramref name="headSize"/> is in world units and defaults to 10% of the
        /// arrow length.
        /// </summary>
        public static void Arrow(Vector3 from, Vector3 to, Color color, float headSize = -1f)
        {
            Line(from, to, color);
            Vector3 dir = to - from;
            float len = dir.magnitude;

            if (len < 1e-6f) return;

            dir /= len;
            float h = headSize > 0f ? headSize : len * 0.1f;

            // Pick any non-parallel reference vector for the head flares.
            Vector3 up = Mathf.Abs(Vector3.Dot(dir, Vector3.up)) < 0.95f ? Vector3.up : Vector3.right;
            Vector3 side = Vector3.Cross(dir, up).normalized;
            Vector3 back = -dir * h;

            Line(to, to + back +  side * h * 0.5f, color);
            Line(to, to + back + -side * h * 0.5f, color);
        }

        /// <summary>
        /// XYZ axis triad at the origin of <paramref name="localToWorld"/>, in Unity's usual colors with X red,
        /// Y green and Z blue. Useful for constraint reference frames, body axes and joint pivots.
        /// </summary>
        public static void Axes(Matrix4x4 localToWorld, float scale = 1f)
        {
            Vector3 o = localToWorld.MultiplyPoint3x4(Vector3.zero);
            Arrow(o, localToWorld.MultiplyPoint3x4(new Vector3(scale, 0f, 0f)), Color.red);
            Arrow(o, localToWorld.MultiplyPoint3x4(new Vector3(0f, scale, 0f)), Color.green);
            Arrow(o, localToWorld.MultiplyPoint3x4(new Vector3(0f, 0f, scale)), Color.blue);
        }
    }
}
