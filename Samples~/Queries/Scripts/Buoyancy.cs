using UnityEngine;

namespace Jolt.Physics.Examples.Queries
{
    /// <summary>Per-body buoyancy for <see cref="WaterVolume"/>. 1 is neutral, above 1 floats and below 1 sinks.</summary>
    public class Buoyancy : MonoBehaviour
    {
        /// <summary>Buoyancy of this body. 1 is neutral, above 1 floats and below 1 sinks.</summary>
        public float factor = 1.5f;
    }
}
