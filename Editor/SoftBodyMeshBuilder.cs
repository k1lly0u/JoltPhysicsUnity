using System.Collections.Generic;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Generates runtime <see cref="Mesh"/>es with welded vertices, so every shared corner or edge vertex is
    /// exactly one entry in the vertex buffer. <see cref="SoftPhysicsBody"/> needs this because Jolt's
    /// <c>CreateConstraintsSimple</c> builds edge constraints from triangle indices. Duplicated vertices, like the
    /// ones Unity's built-in primitives use for hard edge normals, would leave the soft body as a set of
    /// disconnected faces instead of one surface.
    ///
    /// <para>
    /// Every factory method returns a runtime mesh you own, so call <see cref="Object.Destroy(Object)"/> on it
    /// when you are done. Meshes are marked dynamic, normals and bounds are recalculated, and the result is
    /// readable right away. You can hand it to <see cref="SoftPhysicsBody.sourceMesh"/> without enabling
    /// Read/Write in the import settings.
    /// </para>
    /// </summary>
    public static class SoftBodyMeshBuilder
    {
        // Grid size used when welding vertices. Vertices closer than this are treated as the same point.
        // 1e-4 m is 0.1 mm, well below any useful authoring resolution.
        private const float WeldEpsilon = 1.0e-4f;

        #region Plane

        /// <summary>
        /// Flat XZ plane centred on the origin at y = 0, with normals pointing along +Y. Good for cloth, flag and
        /// banner demos. It has (subdivisionsX + 1) * (subdivisionsZ + 1) vertices.
        /// </summary>
        /// <param name="size">Width along X and depth along Z in metres.</param>
        /// <param name="subdivisionsX">Number of quad columns along X. Must be &gt;= 1.</param>
        /// <param name="subdivisionsZ">Number of quad rows along Z. Must be &gt;= 1.</param>
        public static Mesh CreatePlane(Vector2 size, int subdivisionsX = 16, int subdivisionsZ = 16)
        {
            subdivisionsX = Mathf.Max(1, subdivisionsX);
            subdivisionsZ = Mathf.Max(1, subdivisionsZ);

            int vx = subdivisionsX + 1;
            int vz = subdivisionsZ + 1;

            Vector3[] vertices = new Vector3[vx * vz];
            Vector2[] uvs = new Vector2[vx * vz];
            int[] triangles = new int[subdivisionsX * subdivisionsZ * 6];

            Vector2 half = size * 0.5f;
            for (int z = 0; z < vz; z++)
            {
                float fz = (float)z / subdivisionsZ;
                for (int x = 0; x < vx; x++)
                {
                    float fx = (float)x / subdivisionsX;
                    int i = z * vx + x;
                    vertices[i] = new Vector3(Mathf.Lerp(-half.x, half.x, fx), 0f, Mathf.Lerp(-half.y, half.y, fz));
                    uvs[i] = new Vector2(fx, fz);
                }
            }

            int t = 0;
            for (int z = 0; z < subdivisionsZ; z++)
            {
                for (int x = 0; x < subdivisionsX; x++)
                {
                    int i0 = z * vx + x;
                    int i1 = i0 + 1;
                    int i2 = i0 + vx;
                    int i3 = i2 + 1;

                    triangles[t++] = i0; triangles[t++] = i2; triangles[t++] = i1;
                    triangles[t++] = i1; triangles[t++] = i2; triangles[t++] = i3;
                }
            }

            return BuildMesh("SoftBody Plane", vertices, triangles, uvs);
        }

        #endregion

        #region Box

        /// <summary>
        /// Axis-aligned box centred on the origin. Faces are subdivided into a grid, and vertices on shared
        /// edges and corners are welded so the whole box is one connected surface, which soft body
        /// constraints need.
        /// </summary>
        /// <param name="size">Full extent along each axis, not the half extent.</param>
        /// <param name="subdivisions">Cuts per edge. 0 gives only the corners, 8 vertices and 12 triangles. Higher values
        /// greatly improve deformation quality. 4 to 8 is a good range for a typical soft cube.</param>
        public static Mesh CreateBox(Vector3 size, int subdivisions = 4)
        {
            subdivisions = Mathf.Max(0, subdivisions);
            int n = subdivisions + 1; // Segments per edge.

            List<Vector3> vertices = new();
            List<int> triangles = new();
            Dictionary<long, int> weld = new();

            Vector3 h = size * 0.5f;

            // Each face is a grid over two parameters u and v in the range 0 to 1. The lambda maps them to a
            // position, and shared corner and edge vertices are welded through the quantized position key.
            // Triangles wind so they face outward.
            AppendFace(vertices, triangles, weld, n, (u, v) => new Vector3( h.x, Mathf.Lerp(-h.y, h.y, v), Mathf.Lerp(-h.z, h.z, u))); // +X
            AppendFace(vertices, triangles, weld, n, (u, v) => new Vector3(-h.x, Mathf.Lerp(-h.y, h.y, v), Mathf.Lerp( h.z,-h.z, u))); // -X
            AppendFace(vertices, triangles, weld, n, (u, v) => new Vector3(Mathf.Lerp(-h.x, h.x, u),  h.y, Mathf.Lerp(-h.z, h.z, v))); // +Y
            AppendFace(vertices, triangles, weld, n, (u, v) => new Vector3(Mathf.Lerp(-h.x, h.x, u), -h.y, Mathf.Lerp( h.z,-h.z, v))); // -Y
            AppendFace(vertices, triangles, weld, n, (u, v) => new Vector3(Mathf.Lerp( h.x,-h.x, u), Mathf.Lerp(-h.y, h.y, v),  h.z)); // +Z
            AppendFace(vertices, triangles, weld, n, (u, v) => new Vector3(Mathf.Lerp(-h.x, h.x, u), Mathf.Lerp(-h.y, h.y, v), -h.z)); // -Z

            return BuildMesh("SoftBody Box", vertices.ToArray(), triangles.ToArray(), null);
        }

        private static void AppendFace(List<Vector3> vertices, List<int> triangles, Dictionary<long, int> weld,
                                       int segments, System.Func<float, float, Vector3> uvToPosition)
        {
            int vSide = segments + 1;
            int[] localIndices = new int[vSide * vSide];

            for (int iv = 0; iv < vSide; iv++)
            {
                float v = (float)iv / segments;
                for (int iu = 0; iu < vSide; iu++)
                {
                    float u = (float)iu / segments;
                    Vector3 p = uvToPosition(u, v);
                    localIndices[iv * vSide + iu] = WeldVertex(vertices, weld, p);
                }
            }

            for (int iv = 0; iv < segments; iv++)
            {
                for (int iu = 0; iu < segments; iu++)
                {
                    int i0 = localIndices[iv * vSide + iu];
                    int i1 = localIndices[iv * vSide + iu + 1];
                    int i2 = localIndices[(iv + 1) * vSide + iu];
                    int i3 = localIndices[(iv + 1) * vSide + iu + 1];

                    triangles.Add(i0); triangles.Add(i2); triangles.Add(i1);
                    triangles.Add(i1); triangles.Add(i2); triangles.Add(i3);
                }
            }
        }

        private static int WeldVertex(List<Vector3> vertices, Dictionary<long, int> weld, Vector3 p)
        {
            // Quantize each axis to an int in steps of WeldEpsilon and pack the low 20 bits of each into one long.
            // That covers about 52 m either side of the origin at 0.1 mm resolution.
            int qx = Mathf.RoundToInt(p.x / WeldEpsilon);
            int qy = Mathf.RoundToInt(p.y / WeldEpsilon);
            int qz = Mathf.RoundToInt(p.z / WeldEpsilon);
            long key = ((long)(qx & 0xFFFFF) << 40) | ((long)(qy & 0xFFFFF) << 20) | (long)(qz & 0xFFFFF);

            if (weld.TryGetValue(key, out int existing))
                return existing;

            int idx = vertices.Count;
            vertices.Add(p);
            weld.Add(key, idx);
            return idx;
        }

        #endregion

        #region Sphere (Icosphere)

        /// <summary>
        /// Evenly subdivided sphere built from an icosahedron. It has 10 * 4^n + 2 vertices, so 0 subdivisions give
        /// 12, 1 gives 42, 2 gives 162 and 3 gives 642. It is welded by construction.
        /// </summary>
        /// <param name="radius">Radius in metres.</param>
        /// <param name="subdivisions">Number of times each triangle is split into four. 2 or 3 suits soft body demos.</param>
        public static Mesh CreateSphere(float radius = 0.5f, int subdivisions = 2)
        {
            subdivisions = Mathf.Clamp(subdivisions, 0, 6);

            // The 12 icosahedron vertices lie on three orthogonal golden ratio rectangles.
            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
            Vector3[] init =
            {
                new(-1f,  t, 0f), new( 1f,  t, 0f), new(-1f, -t, 0f), new( 1f, -t, 0f),
                new(0f, -1f,  t), new(0f,  1f,  t), new(0f, -1f, -t), new(0f,  1f, -t),
                new( t, 0f, -1f), new( t, 0f,  1f), new(-t, 0f, -1f), new(-t, 0f,  1f),
            };

            List<Vector3> vertices = new(init.Length);
            for (int i = 0; i < init.Length; i++)
                vertices.Add(init[i].normalized);

            int[] initTriangles =
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11,
                1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9,
                4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
            };

            List<int> triangles = new(initTriangles);

            // Split every triangle into four. Edge midpoints are keyed on the unordered vertex pair, so two
            // triangles sharing an edge get one midpoint and the mesh stays welded.
            for (int s = 0; s < subdivisions; s++)
            {
                Dictionary<long, int> midpointCache = new();
                List<int> next = new(triangles.Count * 4);

                for (int i = 0; i < triangles.Count; i += 3)
                {
                    int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                    int ab = GetMidpoint(vertices, midpointCache, a, b);
                    int bc = GetMidpoint(vertices, midpointCache, b, c);
                    int ca = GetMidpoint(vertices, midpointCache, c, a);

                    next.Add(a);  next.Add(ab); next.Add(ca);
                    next.Add(b);  next.Add(bc); next.Add(ab);
                    next.Add(c);  next.Add(ca); next.Add(bc);
                    next.Add(ab); next.Add(bc); next.Add(ca);
                }

                triangles = next;
            }

            // The vertices are on the unit sphere, so scale them to the radius.
            Vector3[] outVerts = new Vector3[vertices.Count];
            for (int i = 0; i < vertices.Count; i++)
                outVerts[i] = vertices[i] * radius;

            return BuildMesh($"SoftBody Sphere (sub {subdivisions})", outVerts, triangles.ToArray(), null);
        }

        private static int GetMidpoint(List<Vector3> vertices, Dictionary<long, int> cache, int a, int b)
        {
            long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            if (cache.TryGetValue(key, out int existing))
                return existing;

            Vector3 mid = ((vertices[a] + vertices[b]) * 0.5f).normalized;
            int idx = vertices.Count;
            vertices.Add(mid);
            cache.Add(key, idx);
            return idx;
        }

        #endregion

        #region Cylinder

        /// <summary>
        /// Y-axis cylinder centred on the origin. Side wall has <paramref name="heightSegments"/> rings, each
        /// with <paramref name="radialSegments"/> vertices welded into a closed loop. Each end cap is a fan of
        /// triangles around a single centre vertex.
        /// </summary>
        /// <param name="radius">Cylinder radius.</param>
        /// <param name="height">Cylinder height along Y.</param>
        /// <param name="radialSegments">Number of vertices around the circumference. Use 12 or more for round caps.</param>
        /// <param name="heightSegments">Number of quad rings along the height. 1 means only the top and bottom rings.</param>
        public static Mesh CreateCylinder(float radius = 0.5f, float height = 1f, int radialSegments = 16, int heightSegments = 4)
        {
            radialSegments = Mathf.Max(3, radialSegments);
            heightSegments = Mathf.Max(1, heightSegments);

            int ringCount = heightSegments + 1;
            int sideVerts = radialSegments * ringCount;

            // The side rings come first, then the bottom centre and the top centre.
            Vector3[] vertices = new Vector3[sideVerts + 2];
            int bottomCentre = sideVerts;
            int topCentre = sideVerts + 1;

            float halfH = height * 0.5f;
            for (int r = 0; r < ringCount; r++)
            {
                float y = Mathf.Lerp(-halfH, halfH, (float)r / heightSegments);
                for (int i = 0; i < radialSegments; i++)
                {
                    float a = (float)i / radialSegments * Mathf.PI * 2f;
                    vertices[r * radialSegments + i] = new Vector3(Mathf.Cos(a) * radius, y, Mathf.Sin(a) * radius);
                }
            }

            vertices[bottomCentre] = new Vector3(0f, -halfH, 0f);
            vertices[topCentre]    = new Vector3(0f,  halfH, 0f);

            // Side wall quads plus the two end cap fans.
            int sideTriCount = radialSegments * heightSegments * 6;
            int capTriCount  = radialSegments * 3 * 2;
            int[] triangles = new int[sideTriCount + capTriCount];
            int t = 0;

            for (int r = 0; r < heightSegments; r++)
            {
                int row0 = r * radialSegments;
                int row1 = (r + 1) * radialSegments;

                for (int i = 0; i < radialSegments; i++)
                {
                    int i1 = (i + 1) % radialSegments;
                    int a = row0 + i;
                    int b = row0 + i1;
                    int c = row1 + i;
                    int d = row1 + i1;

                    triangles[t++] = a; triangles[t++] = c; triangles[t++] = b;
                    triangles[t++] = b; triangles[t++] = c; triangles[t++] = d;
                }
            }

            // The bottom fan winds the other way so that cap faces -Y.
            int bottomRow = 0;
            int topRow = heightSegments * radialSegments;
            for (int i = 0; i < radialSegments; i++)
            {
                int i1 = (i + 1) % radialSegments;
                triangles[t++] = bottomCentre; triangles[t++] = bottomRow + i;  triangles[t++] = bottomRow + i1;
                triangles[t++] = topCentre;    triangles[t++] = topRow + i1;    triangles[t++] = topRow + i;
            }

            return BuildMesh("SoftBody Cylinder", vertices, triangles, null);
        }

        #endregion

        #region Torus

        /// <summary>
        /// Torus centred on the origin with its hole along the Y axis. Both segment loops wrap around, so it is
        /// welded by construction.
        /// </summary>
        /// <param name="majorRadius">Distance from origin to the centre of the tube.</param>
        /// <param name="minorRadius">Tube radius.</param>
        /// <param name="majorSegments">Vertices around the donut hole.</param>
        /// <param name="minorSegments">Vertices around the tube cross-section.</param>
        public static Mesh CreateTorus(float majorRadius = 0.5f, float minorRadius = 0.15f,
                                       int majorSegments = 24, int minorSegments = 12)
        {
            majorSegments = Mathf.Max(3, majorSegments);
            minorSegments = Mathf.Max(3, minorSegments);

            Vector3[] vertices = new Vector3[majorSegments * minorSegments];
            int[] triangles = new int[majorSegments * minorSegments * 6];

            for (int i = 0; i < majorSegments; i++)
            {
                float u = (float)i / majorSegments * Mathf.PI * 2f;
                float cu = Mathf.Cos(u);
                float su = Mathf.Sin(u);

                for (int j = 0; j < minorSegments; j++)
                {
                    float v = (float)j / minorSegments * Mathf.PI * 2f;
                    float cv = Mathf.Cos(v);
                    float sv = Mathf.Sin(v);

                    float r = majorRadius + minorRadius * cv;
                    vertices[i * minorSegments + j] = new Vector3(r * cu, minorRadius * sv, r * su);
                }
            }

            int t = 0;
            for (int i = 0; i < majorSegments; i++)
            {
                int i1 = (i + 1) % majorSegments;
                for (int j = 0; j < minorSegments; j++)
                {
                    int j1 = (j + 1) % minorSegments;
                    int a = i  * minorSegments + j;
                    int b = i  * minorSegments + j1;
                    int c = i1 * minorSegments + j;
                    int d = i1 * minorSegments + j1;

                    triangles[t++] = a; triangles[t++] = c; triangles[t++] = b;
                    triangles[t++] = b; triangles[t++] = c; triangles[t++] = d;
                }
            }

            return BuildMesh("SoftBody Torus", vertices, triangles, null);
        }

        #endregion

        #region Common

        private static Mesh BuildMesh(string name, Vector3[] vertices, int[] triangles, Vector2[] uvs)
        {
            Mesh mesh = new Mesh { name = name };

            // More than about 64k vertices needs 32-bit indices.
            mesh.indexFormat = vertices.Length > 65000
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;

            mesh.vertices = vertices;
            mesh.triangles = triangles;

            if (uvs != null) mesh.uv = uvs;

            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.MarkDynamic();
            return mesh;
        }

        #endregion
    }
}
