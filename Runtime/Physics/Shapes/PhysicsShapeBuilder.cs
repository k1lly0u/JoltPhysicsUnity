using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Jolt.Physics
{
    /// <summary>
    /// Math helpers for placing Jolt shapes. Shapes themselves are raw geometry at the origin. These helpers
    /// wrap a shape in <see cref="ScaledShape"/> and <see cref="RotatedTranslatedShape"/> decorators so a
    /// caller can give it a position, rotation and scale.
    /// </summary>
    public static class PhysicsShapeBuilder
    {
        // Tolerances for treating a transform as identity, so a 1e-7 deviation does not create a wrapper.
        private const float ScaleEpsilon = 1e-5f;
        private const float RotationEpsilon = 1e-5f;
        private const float PositionEpsilon = 1e-5f;

        // Objects already warned about an invalid scale, so a scale warning is logged once per object.
        private static readonly HashSet<int> ScaleWarned = new();

        static PhysicsShapeBuilder()
        {
            Jolt.OnShutdown += () => ScaleWarned.Clear();
        }

        /// <summary>
        /// Wraps <paramref name="inner"/> in a <see cref="ScaledShape"/> when <paramref name="scale"/>
        /// is not one on every axis, and otherwise returns <paramref name="inner"/> unchanged. Jolt bodies and
        /// compound entries carry no scale of their own, so this is how a caller's scale reaches a shape.
        /// The scale first goes through <see cref="Shape.MakeScaleValid"/>. Spheres and capsules need a
        /// uniform scale and cylinders the same X and Z, for example. When the scale had to change, one
        /// warning is logged per <paramref name="context"/>.
        /// </summary>
        public static Shape ApplyScale(Shape inner, Vector3 scale, Object context = null)
        {
            if (inner == null)
                return null;

            if (IsIdentityScale(scale))
                return inner;

            float3 valid = inner.MakeScaleValid(scale);
            if (math.any(math.abs(valid - (float3)scale) > ScaleEpsilon * math.max(1f, math.cmax(math.abs((float3)scale)))))
            {
                WarnInvalidScale(context, scale, valid);
                scale = valid;

                if (IsIdentityScale(scale))
                    return inner;
            }

            using ScaledShapeSettings settings = ScaledShapeSettings.Create(inner, scale);

            ScaledShape scaled = settings.CreateShape(out string error);
            if (scaled != null && string.IsNullOrEmpty(error))
                return scaled;

            Debug.LogError($"PhysicsShapeBuilder.ApplyScale: ScaledShape creation failed: {error}", context);
            scaled?.Dispose();
            return inner;
        }

        /// <summary>A shape placed in a parent frame, for <see cref="CreateStaticCompound"/>.</summary>
        public readonly struct ShapePlacement
        {
            /// <summary>The native shape to place, without its scale applied.</summary>
            public readonly Shape Shape;

            /// <summary>The shape's position in the parent frame.</summary>
            public readonly Vector3 Position;

            /// <summary>The shape's rotation in the parent frame.</summary>
            public readonly Quaternion Rotation;

            /// <summary>The shape's scale, applied with <see cref="ApplyScale"/> when the compound is built.</summary>
            public readonly Vector3 Scale;

            /// <summary>The object scale warnings are reported on.</summary>
            public readonly Object Context;

            /// <summary>Creates a placement from a shape and its transform in the parent frame.</summary>
            public ShapePlacement(Shape shape, Vector3 position, Quaternion rotation, Vector3 scale, Object context = null)
            {
                Shape = shape;
                Position = position;
                Rotation = rotation;
                Scale = scale;
                Context = context;
            }
        }

        /// <summary>
        /// Builds a <see cref="StaticCompoundShape"/> from two or more placed shapes. Each scale goes through
        /// <see cref="ApplyScale"/>. Returns null and logs an error when Jolt rejects it.
        /// </summary>
        public static Shape CreateStaticCompound(IReadOnlyList<ShapePlacement> parts, Object context = null)
        {
            using StaticCompoundShapeSettings settings = StaticCompoundShapeSettings.Create();
            List<Shape> temporaries = new(parts.Count);

            foreach (ShapePlacement part in parts)
            {
                Shape scaled = ApplyScale(part.Shape, part.Scale, part.Context ? part.Context : context);
                if (!ReferenceEquals(scaled, part.Shape))
                    temporaries.Add(scaled);

                settings.AddShape(part.Position, part.Rotation, scaled, 0);
            }

            StaticCompoundShape shape = settings.CreateShape(out string error);

            // The settings and the compound hold their own references.
            foreach (Shape temporary in temporaries)
                temporary.Dispose();

            if (shape != null && string.IsNullOrEmpty(error))
                return shape;

            Debug.LogError($"[Jolt] Building the compound shape for '{(context ? context.name : "?")}' failed: {error}", context);
            shape?.Dispose();
            return null;
        }

        private static bool IsIdentityScale(Vector3 scale)
            => math.all(math.abs((float3)scale - new float3(1f, 1f, 1f)) <= ScaleEpsilon);

        private static void WarnInvalidScale(Object context, Vector3 requested, float3 used)
        {
            int key = context ? context.GetInstanceID() : 0;
            if (!ScaleWarned.Add(key))
                return;

            string who = context ? $"'{context.name}'" : "a shape";
            Debug.LogWarning($"[Jolt] The scale {Format(requested)} on {who} is not valid for its shape (spheres, capsules and triangles with a " +
                             $"convex radius need a uniform scale, cylinders the same X and Z scale). Jolt uses {Format(used)} instead.", context);
        }

        private static string Format(float3 v) => $"({v.x:0.###}, {v.y:0.###}, {v.z:0.###})";

        /// <summary>
        /// Wraps <paramref name="inner"/> with a ScaledShape, a RotatedTranslatedShape or both so the
        /// result carries the given local transform.
        ///
        /// From the inside out the order is the inner shape, then the ScaledShape with the scale, then the
        /// RotatedTranslatedShape with position and rotation. This matches Unity's TRS order, which scales in
        /// the inner shape's own frame, then rotates, then translates. Returns <paramref name="inner"/> unchanged
        /// when the transform is effectively identity.
        /// </summary>
        public static Shape BakeTransform(Shape inner, Vector3 position, Quaternion rotation, Vector3 scale, Object context = null)
        {
            if (inner == null)
                return null;

            Shape current = ApplyScale(inner, scale, context);

            bool rotIsIdentity =
                math.abs(rotation.x) < RotationEpsilon &&
                math.abs(rotation.y) < RotationEpsilon &&
                math.abs(rotation.z) < RotationEpsilon &&
                math.abs(rotation.w - 1f) < RotationEpsilon;

            bool posIsZero = math.all(math.abs((float3)position) < PositionEpsilon);

            if (!rotIsIdentity || !posIsZero)
                current = RotatedTranslatedShape.Create(position, rotation, current);

            return current;
        }

        /// <summary>
        /// Decomposes a 4×4 affine matrix into translation, rotation and scale.
        ///
        /// The result is exact for any pure composition of translation, rotation and per-axis scale. If an
        /// ancestor chain mixes non-uniform scale with rotation, the matrix can carry shear, which TRS cannot
        /// represent. The rotation is then approximated from an orthonormalized basis.
        /// </summary>
        public static void DecomposeTRS(Matrix4x4 m, out Vector3 position, out Quaternion rotation, out Vector3 scale)
        {
            position = m.GetColumn(3);

            Vector3 col0 = new Vector3(m.m00, m.m10, m.m20);
            Vector3 col1 = new Vector3(m.m01, m.m11, m.m21);
            Vector3 col2 = new Vector3(m.m02, m.m12, m.m22);

            scale = new Vector3(col0.magnitude, col1.magnitude, col2.magnitude);

            // A negative determinant means the matrix flips handedness. Push that into one scale axis
            // so the extracted rotation stays a proper rotation with a determinant of +1.
            if (m.determinant < 0f)
                scale.x = -scale.x;

            Vector3 r0 = scale.x != 0f ? col0 / scale.x : Vector3.right;
            Vector3 r1 = scale.y != 0f ? col1 / scale.y : Vector3.up;
            Vector3 r2 = scale.z != 0f ? col2 / scale.z : Vector3.forward;

            Matrix4x4 rotOnly = Matrix4x4.identity;
            rotOnly.SetColumn(0, r0);
            rotOnly.SetColumn(1, r1);
            rotOnly.SetColumn(2, r2);
            rotation = rotOnly.rotation;
        }
    }
}
