using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Jolt.Physics.Examples.Shapes
{
    /// <summary>
    /// Digs a pit into a <see cref="HeightFieldPhysicsShape"/> while the scene runs, like Jolt's DeformedHeightFieldShapeTest.
    /// It calls <c>HeightFieldShape.SetHeights</c> on the live shape and <c>BodyInterface.NotifyShapeChanged</c> so the
    /// broad phase sees the new bounds, then wakes the bodies around the pit because a height change does not wake them.
    /// The <see cref="Terrain"/> shows a runtime copy of the TerrainData, so the asset itself is never modified.
    /// </summary>
    public class HeightFieldDeformer : MonoBehaviour
    {
        /// <summary>The height field to dig into.</summary>
        public HeightFieldPhysicsShape shape;

        /// <summary>Optional Terrain that shows the height field. It gets a runtime copy of its TerrainData.</summary>
        public Terrain terrain;

        /// <summary>Pit center in metres from the terrain's corner, in local X and Z.</summary>
        [Tooltip("Pit center in metres from the terrain's corner, in local X and Z.")]
        public Vector2 center = new(12f, 12f);

        /// <summary>Pit radius in metres.</summary>
        public float radius = 3f;

        /// <summary>Final depth of the pit in metres.</summary>
        [Tooltip("Final depth of the pit in metres.")]
        public float depth = 1.5f;

        /// <summary>Physics steps over which the pit is dug.</summary>
        [Tooltip("Physics steps over which the pit is dug.")]
        public int startStep = 50, endStep = 150;

        private float[,] _original;
        private TerrainData _visual;
        private int _step;
        private readonly List<RigidPhysicsBody> _bodies = new();

        private void Start()
        {
            TerrainData data = shape ? shape.TerrainData : null;
            if (!data)
            {
                enabled = false;
                return;
            }

            int res = data.heightmapResolution;
            _original = data.GetHeights(0, 0, res, res);

            if (terrain && terrain.terrainData)
            {
                _visual = Instantiate(terrain.terrainData);
                terrain.terrainData = _visual;
            }

            _bodies.AddRange(FindObjectsByType<RigidPhysicsBody>(FindObjectsSortMode.None));
        }

        private void OnDestroy()
        {
            if (_visual)
                Destroy(_visual);
        }

        private void FixedUpdate()
        {
            if (!Jolt.IsInitialized || !shape.HasStaticBody)
                return;

            _step++;
            if (_step < startStep || _step > endStep)
                return;

            float t = Mathf.Clamp01((_step - startStep) / (float)Mathf.Max(1, endStep - startStep));
            Dig(depth * t);
        }

        private void Dig(float currentDepth)
        {
            TerrainData data = shape.TerrainData;
            int res = data.heightmapResolution;
            Vector3 size = data.size;
            float cellX = size.x / (res - 1), cellZ = size.z / (res - 1);

            // SetHeights needs the start on a block boundary, and the block size is 2.
            int sx = Mathf.Max(0, Mathf.FloorToInt((center.x - radius) / cellX)) & ~1;
            int sz = Mathf.Max(0, Mathf.FloorToInt((center.y - radius) / cellZ)) & ~1;
            int ex = Mathf.Min(res, Mathf.CeilToInt((center.x + radius) / cellX) + 1);
            int ez = Mathf.Min(res, Mathf.CeilToInt((center.y + radius) / cellZ) + 1);

            int cx = ex - sx, cz = ez - sz;
            if (cx <= 0 || cz <= 0)
                return;

            float[] local = new float[cx * cz];
            float[,] normalized = new float[cz, cx];
            for (int z = 0; z < cz; z++)
            for (int x = 0; x < cx; x++)
            {
                float dx = (sx + x) * cellX - center.x, dz = (sz + z) * cellZ - center.y;
                float falloff = Mathf.Cos(Mathf.Min(Mathf.Sqrt(dx * dx + dz * dz) * Mathf.PI * 0.5f / radius, Mathf.PI * 0.5f));
                float h = Mathf.Max(0f, _original[sz + z, sx + x] * size.y - falloff * currentDepth);
                local[z * cx + x] = h;
                normalized[z, x] = h / size.y;
            }

            HeightFieldShape heightField = (HeightFieldShape)shape.GetOrCreateShape();
            float3 previousCom = heightField.GetCenterOfMass();
            // Rows are packed, so the index is z * cx + x.
            heightField.SetHeights((uint)sx, (uint)sz, (uint)cx, (uint)cz, local, Jolt.TempAllocator, 0.9961947f);

            BodyInterface bi = Jolt.PhysicsSystem.BodyInterface;
            bi.NotifyShapeChanged(shape.StaticBodyID, previousCom, false, Activation.DontActivate);

            if (_visual)
                _visual.SetHeightsDelayLOD(sx, sz, normalized);

            // Wake what rests on or near the pit.
            Vector3 pitWorld = shape.transform.TransformPoint(new Vector3(center.x, 0f, center.y));
            foreach (RigidPhysicsBody body in _bodies)
            {
                if (!body || !body.IsValid)
                    continue;

                Vector3 p = body.position;
                if (new Vector2(p.x - pitWorld.x, p.z - pitWorld.z).sqrMagnitude <= (radius + 1f) * (radius + 1f))
                    body.WakeUp();
            }
        }
    }
}
