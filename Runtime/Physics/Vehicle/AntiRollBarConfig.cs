using System;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// An anti-roll bar that links the suspension of a left and a right wheel so the vehicle leans less in corners.
    /// Add these to <see cref="VehiclePhysicsConstraint"/> in the inspector.
    /// </summary>
    [Serializable]
    public class AntiRollBarConfig
    {
        /// <summary>The left wheel of this anti-roll bar. It must belong to the same vehicle.</summary>
        [Tooltip("The left wheel of this anti-roll bar.")]
        public VehicleWheel leftWheel;

        /// <summary>The right wheel of this anti-roll bar. It must belong to the same vehicle.</summary>
        [Tooltip("The right wheel of this anti-roll bar.")]
        public VehicleWheel rightWheel;

        /// <summary>How hard the bar resists one wheel compressing more than the other, in Nm per radian. Defaults to 1000.</summary>
        [Tooltip("Anti-roll bar stiffness in Nm/rad.")]
        public float stiffness = 1000;
    }
}