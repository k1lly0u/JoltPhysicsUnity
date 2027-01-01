using System;
using System.Collections.Generic;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>Where <see cref="PhysicsHair"/> takes its strands from.</summary>
    public enum HairStrandSource
    {
        /// <summary>
        /// A grid of straight strands on a flat patch in the local XZ plane growing along local +Y, or on a patch of a
        /// sphere centred on the local origin growing along the sphere normal.
        /// </summary>
        GridPatch,

        /// <summary>One straight strand per vertex of a mesh, growing along the vertex normal.</summary>
        MeshVertices,

        /// <summary>Hand-authored guide curves of local space points from root to tip, resampled to the vertex count.</summary>
        GuideCurves,
    }

    /// <summary>One authored hair strand, given as points in the hair's local space from the root to the tip.</summary>
    [Serializable]
    public class HairGuideCurve
    {
        /// <summary>Points from the root to the tip, in the local space of the PhysicsHair's GameObject.</summary>
        [Tooltip("Points from the root to the tip, in the local space of the PhysicsHair's GameObject.")]
        public List<Vector3> points = new();
    }

    /// <summary>Builds strand polylines in the local space of the PhysicsHair GameObject from the authored sources.</summary>
    internal static class PhysicsHairStrands
    {
        /// <summary>
        /// Appends <paramref name="verticesPerStrand"/> points per strand to <paramref name="points"/> and returns the
        /// number of strands.
        /// </summary>
        public static int BuildGrid(List<Vector3> points, Vector2 size, Vector2Int count, float sphereRadius, float length, int verticesPerStrand)
        {
            int nx = Mathf.Max(1, count.x), nz = Mathf.Max(1, count.y);
            int strands = 0;
            for (int iz = 0; iz < nz; iz++)
            {
                for (int ix = 0; ix < nx; ix++)
                {
                    float x = nx == 1 ? 0f : (ix / (float)(nx - 1) - 0.5f) * size.x;
                    float z = nz == 1 ? 0f : (iz / (float)(nz - 1) - 0.5f) * size.y;

                    Vector3 root, direction;
                    if (sphereRadius > 0f)
                    {
                        direction = new Vector3(x, sphereRadius, z).normalized;
                        root = direction * sphereRadius;
                    }
                    else
                    {
                        root = new Vector3(x, 0f, z);
                        direction = Vector3.up;
                    }

                    AddStraight(points, root, direction, length, verticesPerStrand);
                    strands++;
                }
            }
            return strands;
        }

        public static int BuildFromMesh(List<Vector3> points, Mesh mesh, Vector3 normalFilter, float minNormalDot, int maxStrands, float length, int verticesPerStrand, out string error)
        {
            error = null;
            if (!mesh)
            {
                error = "no mesh (assign Source Mesh or add a MeshFilter)";
                return 0;
            }

            if (!mesh.isReadable)
            {
                error = $"mesh '{mesh.name}' is not Read/Write enabled";
                return 0;
            }

            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;

            if (normals == null || normals.Length != vertices.Length)
            {
                error = $"mesh '{mesh.name}' has no normals";
                return 0;
            }

            // Weld seam duplicates into one strand per distinct position, along the averaged normal.
            Dictionary<Vector3Int, int> welded = new Dictionary<Vector3Int, int>();
            List<Vector3> roots = new List<Vector3>();
            List<Vector3> directions = new List<Vector3>();
            Vector3 filter = normalFilter.sqrMagnitude > 1e-8f ? normalFilter.normalized : Vector3.up;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3Int key = Vector3Int.RoundToInt(vertices[i] * 10000f);
                if (welded.TryGetValue(key, out int index))
                {
                    directions[index] += normals[i];
                    continue;
                }

                welded.Add(key, roots.Count);
                roots.Add(vertices[i]);
                directions.Add(normals[i]);
            }

            List<int> candidates = new List<int>();
            for (int i = 0; i < roots.Count; i++)
            {
                Vector3 n = directions[i];
                if (n.sqrMagnitude < 1e-12f)
                    continue;

                if (Vector3.Dot(n.normalized, filter) >= minNormalDot)
                    candidates.Add(i);
            }

            // Thin out evenly when there are more candidates than allowed.
            int take = maxStrands > 0 ? Mathf.Min(maxStrands, candidates.Count) : candidates.Count;
            for (int k = 0; k < take; k++)
            {
                int i = candidates[(int)((long)k * candidates.Count / take)];
                AddStraight(points, roots[i], directions[i].normalized, length, verticesPerStrand);
            }

            if (take == 0)
                error = "no vertex passes the normal filter";

            return take;
        }

        public static int BuildFromCurves(List<Vector3> points, List<HairGuideCurve> curves, int verticesPerStrand)
        {
            int strands = 0;
            if (curves == null)
                return 0;

            foreach (HairGuideCurve curve in curves)
            {
                if (curve?.points == null || curve.points.Count < 2)
                    continue;

                float total = 0f;
                for (int i = 1; i < curve.points.Count; i++)
                    total += Vector3.Distance(curve.points[i - 1], curve.points[i]);

                if (total < 1e-5f)
                    continue;

                // Resample at equal arc length so every rod has the same length. Jolt rejects zero-length rods.
                int segment = 1;
                float segmentStart = 0f;
                for (int v = 0; v < verticesPerStrand; v++)
                {
                    float target = total * v / (verticesPerStrand - 1);
                    while (segment < curve.points.Count - 1 && segmentStart + Vector3.Distance(curve.points[segment - 1], curve.points[segment]) < target)
                    {
                        segmentStart += Vector3.Distance(curve.points[segment - 1], curve.points[segment]);
                        segment++;
                    }
                    Vector3 a = curve.points[segment - 1], b = curve.points[segment];
                    float length = Vector3.Distance(a, b);
                    float t = length > 0f ? Mathf.Clamp01((target - segmentStart) / length) : 0f;
                    points.Add(Vector3.Lerp(a, b, t));
                }
                strands++;
            }
            return strands;
        }

        private static void AddStraight(List<Vector3> points, Vector3 root, Vector3 direction, float length, int verticesPerStrand)
        {
            for (int v = 0; v < verticesPerStrand; v++)
                points.Add(root + direction * (length * v / (verticesPerStrand - 1)));
        }
    }
}
