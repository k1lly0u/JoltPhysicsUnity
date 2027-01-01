using System;
using System.Collections.Generic;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Base class for compound shapes.
    ///
    /// A compound is assembled from the GameObject hierarchy. It takes every <see cref="PhysicsShape"/>
    /// on this GameObject and the first <see cref="PhysicsShape"/> found on each descendant branch. The walk
    /// stops descending once it hits a shape, so a nested compound is gathered as a single entry. Each child's
    /// transform relative to this compound becomes its offset, and non-uniform scale is wrapped per child
    /// with <see cref="ScaledShape"/>.
    ///
    /// A compound of a single child collapses to that child, placed at its offset. A native
    /// StaticCompoundShape needs at least two sub-shapes in any case.
    /// </summary>
    [JoltDocs("class_compound_shape.html")]
    [JoltSource("Physics/Collision/Shape/CompoundShape.h")]
    [JoltWraps("CompoundShape", "CompoundShapeSettings")]
    public abstract class CompoundPhysicsShape : PhysicsShape
    {
        /// <summary>One gathered child, a raw shape with its transform relative to the compound.</summary>
        protected readonly struct ChildEntry
        {
            /// <summary>The child's native shape, without its scale applied.</summary>
            public readonly Shape Shape;

            /// <summary>The child's position relative to the compound.</summary>
            public readonly Vector3 Position;

            /// <summary>The child's rotation relative to the compound.</summary>
            public readonly Quaternion Rotation;

            /// <summary>The child's scale relative to the compound, applied when the compound is built.</summary>
            public readonly Vector3 Scale;

            /// <summary>The component the shape came from, used for warnings. Can be null.</summary>
            public readonly PhysicsShape Source;

            /// <summary>Creates an entry from a shape and its transform relative to the compound.</summary>
            public ChildEntry(Shape shape, Vector3 position, Quaternion rotation, Vector3 scale, PhysicsShape source = null)
            {
                Shape = shape;
                Position = position;
                Rotation = rotation;
                Scale = scale;
                Source = source;
            }
        }

        protected sealed override Shape CreateShape()
        {
            List<ChildEntry> children = CollectChildEntries();

            if (children.Count == 0)
                throw new InvalidOperationException(
                    $"Compound shape on '{name}' has no child shapes. Add PhysicsShape components on child GameObjects.");

            // A compound of one is just that shape, placed.
            if (children.Count == 1)
            {
                ChildEntry only = children[0];
                return PhysicsShapeBuilder.BakeTransform(only.Shape, only.Position, only.Rotation, only.Scale, only.Source);
            }

            return CreateCompound(children);
        }

        /// <summary>Builds the static or mutable native compound from two or more children.</summary>
        protected abstract Shape CreateCompound(List<ChildEntry> children);

        private List<ChildEntry> CollectChildEntries()
        {
            List<ChildEntry> entries = new();
            Matrix4x4 worldToCompound = transform.worldToLocalMatrix;

            // Shapes on this GameObject, other than the compound itself. Skip any that a decorator sibling
            // wraps. The outer decorator already reaches them through its inner shape chain, so taking both
            // would create duplicate sub-shapes.
            foreach (PhysicsShape shape in GetComponents<PhysicsShape>())
            {
                if (shape == this) continue;

                if (shape.IsConsumedByDecoratorSibling()) continue;

                entries.Add(MakeEntry(shape, worldToCompound));
            }

            // Descendants. Stop descending at the first GameObject that has any PhysicsShape.
            for (int i = 0; i < transform.childCount; i++)
                Descend(transform.GetChild(i), entries, worldToCompound);

            return entries;
        }

        private static void Descend(Transform t, List<ChildEntry> entries, Matrix4x4 worldToCompound)
        {
            // Gather every outermost shape on this GameObject. One branch can carry several unrelated
            // leaf shapes or a single decorator chain, and the consumed check picks the right entries in
            // either case. A nested compound is one entry, since it gathers its own subtree in GetOrCreateShape.
            PhysicsShape[] shapes = t.GetComponents<PhysicsShape>();
            if (shapes.Length > 0)
            {
                foreach (PhysicsShape s in shapes)
                {
                    if (s.IsConsumedByDecoratorSibling()) continue;

                    entries.Add(MakeEntry(s, worldToCompound));
                }
                return;
            }

            for (int i = 0; i < t.childCount; i++)
                Descend(t.GetChild(i), entries, worldToCompound);
        }

        private static ChildEntry MakeEntry(PhysicsShape shape, Matrix4x4 worldToCompound)
        {
            Shape inner = shape.GetOrCreateShape()
                ?? throw new InvalidOperationException($"Compound child '{shape.name}' failed to create its shape.");

            Matrix4x4 relative = worldToCompound * shape.transform.localToWorldMatrix;
            PhysicsShapeBuilder.DecomposeTRS(relative, out Vector3 pos, out Quaternion rot, out Vector3 scale);
            return new ChildEntry(inner, pos, rot, scale, shape);
        }

    }
}
