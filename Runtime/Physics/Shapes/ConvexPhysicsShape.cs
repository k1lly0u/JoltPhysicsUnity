using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Base class for convex shape components. A convex shape has one surface material,
    /// <see cref="PhysicsShape.Material"/>, which is passed to Jolt through <see cref="ConvexShapeSettings.Material"/>.
    /// </summary>
    public abstract class ConvexPhysicsShape : PhysicsShape
    {
        public override bool SupportsMaterial => true;

        /// <summary>Sets the shape's material on <paramref name="settings"/> when one is assigned.</summary>
        protected void ApplyMaterial(ConvexShapeSettings settings)
        {
            CustomPhysicsMaterial native = NativeMaterial;
            if (native != null)
                settings.Material = native;
        }
    }
}
