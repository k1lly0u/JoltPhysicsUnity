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
    public partial class SoftPhysicsBody
    {
        #region Skinning State

        // Joints the skin constraints follow, either the SkinnedMeshRenderer bones or the pin anchor. Null without skinning.
        private Transform[] _skinJoints;
        private float4x4[] _jointMatrices;

        /// <summary>True when this body has skin constraints from a Skin Source, or from pinned vertices with a Pin Anchor.</summary>
        public bool HasSkinning => _skinJoints != null && _skinJoints.Length > 0;

        #endregion

        #region Build

        /// <summary>
        /// Called after the mesh topology, generated constraints, volume and skin constraints were added and before
        /// <see cref="SoftBodySharedSettings.Optimize"/>. Override it to add your own constraints, such as rods, extra
        /// edges or per-vertex compliance. Particle indices are those of <see cref="GetParticleIndex"/>.
        /// </summary>
        protected virtual void OnBuildSharedSettings(SoftBodySharedSettings settings) { }

        private Mesh ResolveSourceMesh(bool throwIfMissing)
        {
            if (sourceMesh)
                return sourceMesh;

            if (skinSource && skinSource.sharedMesh)
                return skinSource.sharedMesh;

            MeshFilter meshFilter = GetComponent<MeshFilter>();
            Mesh mesh = meshFilter ? meshFilter.sharedMesh : null;

            // After the live mesh is set up the MeshFilter holds our clone. The original is what we built from.
            if (mesh && mesh == _renderMeshInstance)
                mesh = _originalMeshForRestore;

            if (!mesh && throwIfMissing)
            {
                throw new InvalidOperationException(
                    $"SoftPhysicsBody on '{name}': no source mesh. Assign Source Mesh, a Skin Source, or a mesh on the MeshFilter.");
            }

            return mesh;
        }

        private SoftBodySharedSettings BuildSharedSettings()
        {
            Mesh mesh = ResolveSourceMesh(throwIfMissing: true);

            if (!mesh.isReadable)
            {
                throw new InvalidOperationException(
                    $"SoftPhysicsBody on '{name}': source mesh '{mesh.name}' is not readable. " +
                    "Enable Read/Write in the mesh's import settings (Model tab → Read/Write).");
            }

            Vector3[] meshVertices = mesh.vertices;
            int[] triangles = mesh.triangles;

            if (triangles.Length == 0 || triangles.Length % 3 != 0)
            {
                throw new InvalidOperationException(
                    $"SoftPhysicsBody on '{name}': source mesh '{mesh.name}' must contain triangles.");
            }

            if (mesh.subMeshCount > 1)
            {
                Debug.LogWarning(
                    $"[Jolt] SoftPhysicsBody on '{name}': source mesh '{mesh.name}' has {mesh.subMeshCount} submeshes; " +
                    "they are welded into one soft body.", this);
            }

            // The body sits at this transform's position and rotation without scale. Scale is baked into the particles.
            Matrix4x4 meshToWorld = skinSource ? skinSource.transform.localToWorldMatrix : transform.localToWorldMatrix;
            Matrix4x4 bodyToWorld = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
            Matrix4x4 meshToBody = bodyToWorld.inverse * meshToWorld;

            // Weld coincident vertices into particles.
            int renderCount = meshVertices.Length;
            int[] renderToSim = new int[renderCount];
            List<Vector3> particles = new(renderCount);
            List<int> particleSource = new(renderCount); // First mesh vertex of each particle.

            if (weldVertices)
            {
                float cell = Mathf.Max(weldTolerance, 1e-7f);
                Dictionary<(long, long, long), int> lookup = new(renderCount);
                for (int i = 0; i < renderCount; i++)
                {
                    Vector3 p = meshToBody.MultiplyPoint3x4(meshVertices[i]);
                    (long, long, long) key = ((long)Math.Round(p.x / cell), (long)Math.Round(p.y / cell), (long)Math.Round(p.z / cell));

                    if (!lookup.TryGetValue(key, out int sim))
                    {
                        sim = particles.Count;
                        lookup.Add(key, sim);
                        particles.Add(p);
                        particleSource.Add(i);
                    }

                    renderToSim[i] = sim;
                }
            }
            else
            {
                for (int i = 0; i < renderCount; i++)
                {
                    renderToSim[i] = i;
                    particles.Add(meshToBody.MultiplyPoint3x4(meshVertices[i]));
                    particleSource.Add(i);
                }
            }

            int simCount = particles.Count;

            // Pinning is evaluated on mesh vertices. A particle is pinned if any of its welded vertices is.
            bool[] pinned = new bool[simCount];
            HashSet<int> pinnedRender = ResolvePinnedIndices(mesh, meshVertices, meshToWorld);
            int pinnedCount = 0;

            if (pinnedRender != null)
            {
                foreach (int r in pinnedRender)
                {
                    int s = renderToSim[r];
                    if (!pinned[s])
                    {
                        pinned[s] = true;
                        pinnedCount++;
                    }
                }
            }

            SoftBodySharedSettings settings = SoftBodySharedSettings.Create();

            float[] invMasses = new float[simCount];
            for (int s = 0; s < simCount; s++)
            {
                invMasses[s] = pinned[s] ? 0f : vertexInverseMass;
                settings.AddVertex(particles[s], invMasses[s]);
            }

            List<int3> faces = new(triangles.Length / 3);
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = renderToSim[triangles[i]];
                int b = renderToSim[triangles[i + 1]];
                int c = renderToSim[triangles[i + 2]];

                if (a == b || b == c || a == c)
                    continue; // Collapsed by welding.

                faces.Add(new int3(a, b, c));
                settings.AddFace((uint)a, (uint)b, (uint)c, 0);
            }

            if (createConstraints)
            {
                SoftBodySharedSettings_VertexAttributes attributes = new(
                    constraintCompliance,
                    shearCompliance,
                    bendType == BendType.None ? float.MaxValue : bendCompliance,
                    lraType,
                    lraMaxDistanceMultiplier);

                settings.CreateConstraintsUniform(attributes, bendType, shearAngleTolerance * Mathf.Deg2Rad);

                if (lraType != LRAType.None && pinnedCount == 0)
                    Debug.LogWarning($"[Jolt] SoftPhysicsBody on '{name}': LRA constraints need pinned vertices; none are pinned.", this);
            }

            int totalCount = simCount;
            if (volumeConstraints)
            {
                // One tetrahedron per face against a particle at the mesh center.
                Vector3 center = Vector3.zero;
                for (int s = 0; s < simCount; s++)
                    center += particles[s];
                center /= Mathf.Max(1, simCount);

                uint centerIndex = (uint)simCount;
                settings.AddVertex(center, vertexInverseMass);
                totalCount++;

                // Jolt's volume gradient assumes a positively oriented tetrahedron. Swap two corners otherwise.
                for (int f = 0; f < faces.Count; f++)
                {
                    int a = faces[f].x, b = faces[f].y, c = faces[f].z;
                    Vector3 p1 = particles[a];

                    float sixVolume = Vector3.Dot(Vector3.Cross(particles[b] - p1, particles[c] - p1), center - p1);
                    if (sixVolume < 0f)
                        (b, c) = (c, b);

                    settings.AddVolumeConstraint((uint)a, (uint)b, (uint)c, centerIndex, volumeCompliance);
                }

                settings.CalculateVolumeConstraintVolumes();
            }

            BuildSkinning(settings, mesh, meshToWorld, bodyToWorld, renderToSim, particleSource, pinned, simCount);

            OnBuildSharedSettings(settings);

            settings.Optimize();

            _renderToSim = renderToSim;
            _simVertexCount = simCount;
            _totalVertexCount = totalCount;
            _initialInvMass = new float[totalCount];
            Array.Copy(invMasses, _initialInvMass, simCount);

            if (totalCount > simCount)
                _initialInvMass[simCount] = vertexInverseMass;

            return settings;
        }

        private void BuildSkinning(SoftBodySharedSettings settings, Mesh mesh, Matrix4x4 meshToWorld, Matrix4x4 bodyToWorld,
            int[] renderToSim, List<int> particleSource, bool[] pinned, int simCount)
        {
            _skinJoints = null;
            _jointMatrices = null;

            if (skinSource)
            {
                Transform[] bones = skinSource.bones;
                Matrix4x4[] bindposes = mesh.bindposes;
                BoneWeight[] boneWeights = mesh.boneWeights;

                if (bones == null || bones.Length == 0 || bindposes.Length != bones.Length || boneWeights.Length != mesh.vertexCount)
                {
                    Debug.LogWarning($"[Jolt] SoftPhysicsBody on '{name}': Skin Source '{skinSource.name}' has no usable bones, bind poses " +
                                     "or bone weights. The cloth is not skinned.", this);

                    return;
                }

                // Unity skins as boneToWorld * bindpose * meshVertex. Jolt skins jointMatrix * invBind * particle, with
                // joint matrices relative to the center of mass, so invBind is bindpose * worldToMesh * bodyToWorld.
                Matrix4x4 bindToBody = meshToWorld.inverse * bodyToWorld;
                for (int j = 0; j < bones.Length; j++)
                    settings.AddInvBindMatrix((uint)j, bindposes[j] * bindToBody);

                Color[] colors = maxDistanceFromVertexColor ? mesh.colors : null;
                if (maxDistanceFromVertexColor && (colors == null || colors.Length != mesh.vertexCount))
                {
                    Debug.LogWarning($"[Jolt] SoftPhysicsBody on '{name}': Max Distance From Vertex Color is on but the mesh has no vertex colors.", this);
                    colors = null;
                }

                float backStop = enableBackStop ? backStopDistance : float.MaxValue;

                for (int s = 0; s < simCount; s++)
                {
                    int r = particleSource[s];
                    float maxDistance = pinned[s] ? 0f : skinMaxDistance * (colors != null ? Mathf.Clamp01(colors[r].a) : 1f);
                    uint index = settings.AddSkinnedConstraint((uint)s, maxDistance, backStop, backStopRadius);

                    BoneWeight bw = boneWeights[r];
                    AddNormalizedWeights(settings, index, bw, bones.Length);
                }

                settings.CalculateSkinnedConstraintNormals();

                _skinJoints = bones;
                _jointMatrices = new float4x4[bones.Length];
                return;
            }

            if (pinAnchor)
            {
                int pinnedCount = 0;
                for (int s = 0; s < simCount; s++)
                    if (pinned[s]) pinnedCount++;

                if (pinnedCount == 0)
                {
                    Debug.LogWarning($"[Jolt] SoftPhysicsBody on '{name}': Pin Anchor is set but no vertices are pinned.", this);
                    return;
                }

                settings.AddInvBindMatrix(0, pinAnchor.worldToLocalMatrix * bodyToWorld);
                for (int s = 0; s < simCount; s++)
                {
                    if (!pinned[s])
                        continue;

                    uint index = settings.AddSkinnedConstraint((uint)s, 0f, float.MaxValue, backStopRadius);
                    settings.AddSkinWeight(index, 0, 0, 1f);
                }

                settings.CalculateSkinnedConstraintNormals();

                _skinJoints = new[] { pinAnchor };
                _jointMatrices = new float4x4[1];
            }
        }

        private static void AddNormalizedWeights(SoftBodySharedSettings settings, uint skinnedIndex, BoneWeight bw, int boneCount)
        {
            Span<int> idx = stackalloc int[4] { bw.boneIndex0, bw.boneIndex1, bw.boneIndex2, bw.boneIndex3 };
            Span<float> w = stackalloc float[4] { bw.weight0, bw.weight1, bw.weight2, bw.weight3 };

            float sum = 0f;
            for (int k = 0; k < 4; k++)
            {
                if (idx[k] < 0 || idx[k] >= boneCount || w[k] <= 0f)
                    w[k] = 0f;

                sum += w[k];
            }

            if (sum <= 0f)
            {
                // An unweighted vertex follows the first bone.
                settings.AddSkinWeight(skinnedIndex, 0, 0, 1f);
                return;
            }

            // Jolt stops at the first zero weight, so pack the non-zero weights first.
            uint slot = 0;
            for (int k = 0; k < 4; k++)
            {
                if (w[k] <= 0f)
                    continue;

                settings.AddSkinWeight(skinnedIndex, slot++, (uint)idx[k], w[k] / sum);
            }
        }

        /// <summary>Mesh vertex indices to pin for the current <see cref="PinMode"/>, or null for none.</summary>
        private HashSet<int> ResolvePinnedIndices(Mesh mesh, Vector3[] vertices, Matrix4x4 meshToWorld)
        {
            switch (pinMode)
            {
                case PinMode.VertexColorAlpha:
                {
                    Color[] colors = mesh.colors;
                    if (colors == null || colors.Length == 0)
                    {
                        Debug.LogWarning($"[Jolt] SoftPhysicsBody on '{name}': Pin Mode is VertexColorAlpha but mesh '{mesh.name}' has no vertex colors.", this);
                        return null;
                    }

                    HashSet<int> result = new();
                    int count = Mathf.Min(colors.Length, vertices.Length);
                    for (int i = 0; i < count; i++)
                        if (colors[i].a <= pinColorAlphaThreshold)
                            result.Add(i);
                    return result;
                }

                case PinMode.WorldBounds:
                {
                    HashSet<int> result = new();
                    for (int i = 0; i < vertices.Length; i++)
                        if (pinWorldBounds.Contains(meshToWorld.MultiplyPoint3x4(vertices[i])))
                            result.Add(i);
                    return result;
                }

                case PinMode.LocalBoxes:
                {
                    if (pinLocalBoxes == null || pinLocalBoxes.Length == 0)
                        return null;

                    Matrix4x4 meshToLocal = transform.worldToLocalMatrix * meshToWorld;
                    HashSet<int> result = new();
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        Vector3 local = meshToLocal.MultiplyPoint3x4(vertices[i]);
                        for (int b = 0; b < pinLocalBoxes.Length; b++)
                        {
                            if (pinLocalBoxes[b].Contains(local))
                            {
                                result.Add(i);
                                break;
                            }
                        }
                    }
                    return result;
                }

                case PinMode.Explicit:
                {
                    if (pinExplicitIndices == null || pinExplicitIndices.Length == 0)
                        return null;

                    HashSet<int> result = new(pinExplicitIndices.Length);
                    foreach (int index in pinExplicitIndices)
                    {
                        if (index < 0 || index >= vertices.Length)
                        {
                            Debug.LogWarning($"[Jolt] SoftPhysicsBody on '{name}': pin index {index} is out of range ({vertices.Length} vertices).", this);
                            continue;
                        }

                        result.Add(index);
                    }
                    return result;
                }

                default:
                    return null;
            }
        }

        #endregion

        #region Skinning

        /// <summary>
        /// Moves the skin targets to the current joint poses. Called before every physics step. With
        /// <paramref name="hardSkinAll"/> every skinned vertex is snapped onto its target and its velocity cleared.
        /// </summary>
        private void ApplySkinning(bool hardSkinAll)
        {
            SoftBodyMotionProperties mp = MotionProperties;
            if (mp == null || !HasSkinning || !Jolt.IsInitialized)
                return;

            JoltRMat44 com = GetCenterOfMassTransform();
            float4x4 comInverse = math.inverse(ToFloat4x4(com));

            for (int j = 0; j < _skinJoints.Length; j++)
            {
                Transform joint = _skinJoints[j];
                if (joint)
                    _jointMatrices[j] = math.mul(comInverse, (float4x4)joint.localToWorldMatrix);
                else if (hardSkinAll)
                    _jointMatrices[j] = comInverse;
            }

            mp.SkinVertices(com, _jointMatrices, hardSkinAll, Jolt.PhysicsWorld.TempAllocator);

            if (hardSkinAll)
            {
                Jolt.PhysicsSystem.BodyInterface.ActivateBody(BodyID);
                _meshDirty = true;
            }
        }

        /// <summary>Snaps every skinned or anchored vertex onto its target and clears its velocity. Use it after teleporting a character.</summary>
        public void ResetToSkinnedPose() => ApplySkinning(hardSkinAll: true);

        #endregion
    }
}
