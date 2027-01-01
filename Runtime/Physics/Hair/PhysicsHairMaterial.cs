using System;
using Unity.Mathematics;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// A value that changes along a hair strand. It is <see cref="min"/> up to <see cref="minFraction"/> of the strand
    /// length measured from the root, <see cref="max"/> from <see cref="maxFraction"/> on, and linear in between.
    /// </summary>
    [Serializable]
    public struct PhysicsHairGradient
    {
        /// <summary>Value at the root side of the gradient.</summary>
        [Tooltip("Value at the root side of the gradient.")]
        public float min;

        /// <summary>Value at the tip side of the gradient.</summary>
        [Tooltip("Value at the tip side of the gradient.")]
        public float max;

        /// <summary>Fraction along the strand, from 0 at the root to 1 at the tip, where the value starts to move away from <see cref="min"/>.</summary>
        [Tooltip("Fraction along the strand, from 0 at the root to 1 at the tip, where the gradient starts to move away from Min.")]
        public float minFraction;

        /// <summary>Fraction along the strand, from 0 at the root to 1 at the tip, where the value reaches <see cref="max"/>.</summary>
        [Tooltip("Fraction along the strand, from 0 at the root to 1 at the tip, where the gradient reaches Max.")]
        public float maxFraction;

        /// <summary>Creates a gradient from <paramref name="min"/> at the root to <paramref name="max"/> at the tip. By default it runs over the whole strand.</summary>
        public PhysicsHairGradient(float min, float max, float minFraction = 0f, float maxFraction = 1f)
        {
            this.min = min;
            this.max = max;
            this.minFraction = minFraction;
            this.maxFraction = maxFraction;
        }

        /// <summary>The same value along the whole strand.</summary>
        public static PhysicsHairGradient Constant(float value) => new(value, value);

        /// <summary>The value at <paramref name="fraction"/> along the strand, from 0 at the root to 1 at the tip.</summary>
        public float Evaluate(float fraction)
        {
            float range = Mathf.Max(maxFraction - minFraction, 1e-4f);
            return Mathf.Lerp(min, max, Mathf.Clamp01((fraction - minFraction) / range));
        }

        internal HairSettings_Gradient ToNative()
        {
            float from = Mathf.Clamp01(minFraction);
            float to = Mathf.Clamp01(maxFraction);

            if (to < from)
                (from, to) = (to, from);

            return new HairSettings_Gradient(min, max, from, to);
        }

        internal static PhysicsHairGradient FromNative(in HairSettings_Gradient g) => new(g.Min, g.Max, g.MinFraction, g.MaxFraction);
    }

    /// <summary>
    /// Simulation parameters of a hair strand, matching Jolt's <c>HairSettings::Material</c>. Defaults are Jolt's,
    /// except <see cref="simulatedStrandsFraction"/>, which is 1 so small grooms simulate every strand.
    /// Compliance is the inverse of stiffness. 0 is rigid, and larger values bend or stretch more easily.
    /// </summary>
    [Serializable]
    public class PhysicsHairMaterial
    {
        /// <summary>
        /// Collides the strands with rigid bodies whose layer collides with the hair's layer. On by default. Jolt 5.7 hair
        /// only collides with convex hull shapes, so boxes, spheres and meshes are ignored.
        /// </summary>
        [Tooltip("Collide the strands with the convex hull shapes of rigid bodies whose layer collides with the hair's layer. " +
                 "Jolt 5.7 hair collides with Convex Hull shapes only, so boxes, spheres and meshes are ignored.")]
        public bool enableCollision = true;

        /// <summary>Turns on long range attachments, which keep every vertex within its modeled distance of the root. This stops the hair from stretching when the root moves fast. On by default.</summary>
        [Tooltip("Long Range Attachments keep every vertex within its modeled distance of the root. Prevents excessive stretching when the root moves quickly.")]
        public bool enableLRA = true;

        /// <summary>Linear damping of the simulated rods in 1/s. Defaults to 2.</summary>
        [Min(0f), Tooltip("Linear damping of the simulated rods in 1/s.")]
        public float linearDamping = 2f;

        /// <summary>Angular damping of the simulated rods in 1/s. Defaults to 2.</summary>
        [Min(0f), Tooltip("Angular damping of the simulated rods in 1/s.")]
        public float angularDamping = 2f;

        /// <summary>Maximum linear velocity of a vertex in m/s. Defaults to 10.</summary>
        [Min(0f), Tooltip("Maximum linear velocity of a vertex in m/s.")]
        public float maxLinearVelocity = 10f;

        /// <summary>Maximum angular velocity of a vertex in rad/s. Defaults to 50.</summary>
        [Min(0f), Tooltip("Maximum angular velocity of a vertex in rad/s.")]
        public float maxAngularVelocity = 50f;

        /// <summary>How much gravity affects the hair along its length. 0 is no gravity and 1 is full gravity. The default goes from 0.1 near the root to 1 toward the tip.</summary>
        [Tooltip("How much gravity affects the hair along its length. 0 is no gravity and 1 is full gravity.")]
        public PhysicsHairGradient gravityFactor = new(0.1f, 1f, 0.2f, 0.8f);

        /// <summary>Collision friction, usually between 0 and 1. 0 is no friction. Defaults to 0.2.</summary>
        [Min(0f), Tooltip("Collision friction, usually between 0 and 1. 0 is no friction.")]
        public float friction = 0.2f;

        /// <summary>Bend compliance, the inverse of bend stiffness. 0 cannot bend and larger values give softer hair. Defaults to 1e-7.</summary>
        [Min(0f), Tooltip("Bend compliance, the inverse of bend stiffness. 0 cannot bend and larger values give softer hair. Jolt's default is 1e-7.")]
        public float bendCompliance = 1e-7f;

        /// <summary>Multiplier on <see cref="bendCompliance"/> at 0, 33, 66 and 100 percent of the strand length, stored in x, y, z and w.</summary>
        [Tooltip("Multiplier on Bend Compliance at 0%, 33%, 66% and 100% of the strand length.")]
        public Vector4 bendComplianceMultiplier = new(1f, 100f, 100f, 1f);

        /// <summary>Stretch compliance, the inverse of stretch stiffness. 0 cannot stretch. Defaults to 1e-8.</summary>
        [Min(0f), Tooltip("Stretch compliance, the inverse of stretch stiffness. 0 cannot stretch.")]
        public float stretchCompliance = 1e-8f;

        /// <summary>Multiplier on the mass of a rod to get its inertia. Defaults to 10.</summary>
        [Min(0f), Tooltip("Multiplier applied to the mass of a rod to calculate its inertia.")]
        public float inertiaMultiplier = 10f;

        /// <summary>Radius of a strand along its length in metres, used for collision. Defaults to 0.001 everywhere.</summary>
        [Tooltip("Radius of a strand along its length in meters, used for collision.")]
        public PhysicsHairGradient hairRadius = PhysicsHairGradient.Constant(0.001f);

        /// <summary>How much moving or rotating the root affects the hair. At 0 the hair moves rigidly with the root, and at 1 it lags behind and is fully simulated.</summary>
        [Tooltip("How much moving or rotating the root affects the hair. At 0 the hair moves rigidly with the root, and at 1 it lags behind and is fully simulated.")]
        public PhysicsHairGradient worldTransformInfluence = new(0f, 1f);

        /// <summary>Fraction of the grid velocity applied to a vertex every iteration, which makes strands interact through a shared velocity grid. 0 everywhere turns the grid off.</summary>
        [Tooltip("Fraction of the grid velocity applied to a vertex every iteration, for hair to hair interaction through a velocity grid. 0 everywhere turns the grid off.")]
        public PhysicsHairGradient gridVelocityFactor = new(0.05f, 0.01f);

        /// <summary>Pushes the hair density toward the density of the modeled pose. It can cause artifacts, so it defaults to 0.</summary>
        [Min(0f), Tooltip("Pushes the hair density towards the density of the modeled pose. Can cause artifacts, so Jolt defaults to 0.")]
        public float gridDensityForceFactor;

        /// <summary>Fraction of the modeled neutral pose applied to a vertex every iteration, which keeps the shape of the groom.</summary>
        [Tooltip("Fraction of the modeled neutral pose applied to a vertex every iteration. Keeps the shape of the groom.")]
        public PhysicsHairGradient globalPose = new(0.01f, 0f, 0f, 0.3f);

        /// <summary>How much the global pose follows the skin of the scalp, from 0 for not at all to 1 for fully. Only used with scalp skinning.</summary>
        [Tooltip("How much the global pose follows the skin of the scalp, from 0 for not at all to 1 for fully. Only used with scalp skinning.")]
        public PhysicsHairGradient skinGlobalPose = new(1f, 0f, 0f, 0.1f);

        /// <summary>Fraction of the strands that is simulated, from 0 to 1. The other strands follow the closest simulated strand. Read when the hair is built. Defaults to 1.</summary>
        [Range(0f, 1f), Tooltip("Fraction of the strands that is simulated. The other strands follow the closest simulated strand. Used when the hair is built.")]
        public float simulatedStrandsFraction = 1f;

        /// <summary>How much gravity is removed from the modeled pose so the hair does not sag at the start, from 0 to 1. Read when the hair is built. Not fully working in Jolt 5.7.</summary>
        [Range(0f, 1f), Tooltip("Not fully functional in Jolt 5.7. How much gravity is removed from the modeled pose so the hair does not sag at the start. Used when the hair is built.")]
        public float gravityPreloadFactor;

        /// <summary>Jolt's default material, with every strand simulated.</summary>
        public static PhysicsHairMaterial Default => new();

        internal void Validate()
        {
            linearDamping = Mathf.Max(0f, linearDamping);
            angularDamping = Mathf.Max(0f, angularDamping);
            maxLinearVelocity = Mathf.Max(0f, maxLinearVelocity);
            maxAngularVelocity = Mathf.Max(0f, maxAngularVelocity);
            friction = Mathf.Max(0f, friction);
            bendCompliance = Mathf.Max(0f, bendCompliance);
            stretchCompliance = Mathf.Max(0f, stretchCompliance);
            inertiaMultiplier = Mathf.Max(0f, inertiaMultiplier);
            gridDensityForceFactor = Mathf.Max(0f, gridDensityForceFactor);
            simulatedStrandsFraction = Mathf.Clamp01(simulatedStrandsFraction);
            gravityPreloadFactor = Mathf.Clamp01(gravityPreloadFactor);
        }

        internal HairSettings_Material ToNative()
        {
            HairSettings_Material m = new HairSettings_Material();
            m.Init();
            m.EnableCollision = enableCollision;
            m.EnableLRA = enableLRA;
            m.LinearDamping = linearDamping;
            m.AngularDamping = angularDamping;
            m.MaxLinearVelocity = maxLinearVelocity;
            m.MaxAngularVelocity = maxAngularVelocity;
            m.GravityFactor = gravityFactor.ToNative();
            m.Friction = friction;
            m.BendCompliance = bendCompliance;
            m.BendComplianceMultiplier = new float4(bendComplianceMultiplier.x, bendComplianceMultiplier.y, bendComplianceMultiplier.z, bendComplianceMultiplier.w);
            m.StretchCompliance = stretchCompliance;
            m.InertiaMultiplier = inertiaMultiplier;
            m.HairRadius = hairRadius.ToNative();
            m.WorldTransformInfluence = worldTransformInfluence.ToNative();
            m.GridVelocityFactor = gridVelocityFactor.ToNative();
            m.GridDensityForceFactor = gridDensityForceFactor;
            m.GlobalPose = globalPose.ToNative();
            m.SkinGlobalPose = skinGlobalPose.ToNative();
            m.SimulationStrandsFraction = Mathf.Max(simulatedStrandsFraction, 1e-4f);
            m.GravityPreloadFactor = gravityPreloadFactor;
            return m;
        }
    }
}
