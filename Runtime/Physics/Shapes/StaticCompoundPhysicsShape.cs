using System.Collections.Generic;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Compound shape assembled once at creation. Cheaper to query than a mutable compound,
    /// but its children cannot be added or removed afterwards.
    /// </summary>
    [AddComponentMenu("Jolt/Shapes/Static Compound Shape")]
    [JoltDocs("class_static_compound_shape.html")]
    [JoltSource("Physics/Collision/Shape/StaticCompoundShape.h")]
    [JoltWraps("StaticCompoundShape", "StaticCompoundShapeSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "StaticCompoundPhysicsShape.html")]
    public class StaticCompoundPhysicsShape : CompoundPhysicsShape
    {
        protected override Shape CreateCompound(List<ChildEntry> children)
        {
            using StaticCompoundShapeSettings settings = StaticCompoundShapeSettings.Create();
            foreach (ChildEntry child in children)
                settings.AddShape(child.Position, child.Rotation, PhysicsShapeBuilder.ApplyScale(child.Shape, child.Scale, child.Source), 0);

            StaticCompoundShape shape = settings.CreateShape(out string error);

            if (shape != null && string.IsNullOrEmpty(error))
                return shape;

            Debug.LogError($"{nameof(StaticCompoundPhysicsShape)} on '{name}' creation failed: {error}");

            shape?.Dispose();
            return null;
        }
    }
}
