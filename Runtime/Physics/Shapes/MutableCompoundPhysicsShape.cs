using System.Collections.Generic;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Compound shape whose children can be added, removed and moved at runtime through the native
    /// <see cref="MutableCompoundShape"/> API. Slightly more expensive to query than a static compound.
    /// </summary>
    [AddComponentMenu("Jolt/Shapes/Mutable Compound Shape")]
    [JoltDocs("class_mutable_compound_shape.html")]
    [JoltSource("Physics/Collision/Shape/MutableCompoundShape.h")]
    [JoltWraps("MutableCompoundShape", "MutableCompoundShapeSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "MutableCompoundPhysicsShape.html")]
    public class MutableCompoundPhysicsShape : CompoundPhysicsShape
    {
        protected override Shape CreateCompound(List<ChildEntry> children)
        {
            using MutableCompoundShapeSettings settings = MutableCompoundShapeSettings.Create();
            foreach (ChildEntry child in children)
                settings.AddShape(child.Position, child.Rotation, PhysicsShapeBuilder.ApplyScale(child.Shape, child.Scale, child.Source), 0);

            MutableCompoundShape shape = settings.CreateShape(out string error);

            if (shape != null && string.IsNullOrEmpty(error))
                return shape;

            Debug.LogError($"{nameof(MutableCompoundPhysicsShape)} on '{name}' creation failed: {error}");

            shape?.Dispose();
            return null;
        }
    }
}
