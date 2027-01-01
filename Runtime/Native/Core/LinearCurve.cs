using System;
using UnityEngine;

namespace Jolt.Physics
{
    public partial struct LinearCurve
    {
        /// <summary>
        /// Replaces this curve's points with uniformly spaced samples of a Unity
        /// <see cref="AnimationCurve"/> from <paramref name="minX"/> to <paramref name="maxX"/>.
        /// Jolt's <c>LinearCurve</c> is piecewise linear and cannot represent Unity's cubic
        /// Hermite segments exactly, so the shape between keyframes is rebuilt from the samples.
        /// </summary>
        /// <param name="curve">Source curve. Must be non-null and have at least one key.</param>
        /// <param name="samples">
        /// Number of samples, at least 2. The default of 32 suits typical vehicle torque and
        /// friction curves. Raise it toward 64 or more if the source has sharp features such as
        /// sudden drops or narrow notches. 16 is fine for tame curves.
        /// </param>
        /// <param name="minX">Inclusive domain start. Defaults to the first key's time.</param>
        /// <param name="maxX">Inclusive domain end. Defaults to the last key's time.</param>
        /// <remarks>
        /// Must be called through a borrowed pointer such as <c>engineSettings.GetNormalizedTorque()</c>.
        /// See the contract on the generated <c>LinearCurve</c> type. Each <c>AddPoint</c> is one
        /// P/Invoke, so 32 samples cost 33 transitions with the <c>Clear</c> call. That is a setup cost
        /// only and not on the simulation hot path.
        /// </remarks>
        public void FromAnimationCurve(AnimationCurve curve, int samples = 32, float? minX = null, float? maxX = null)
        {
            if (curve == null) 
                throw new ArgumentNullException(nameof(curve));

            if (curve.length == 0) 
                throw new ArgumentException("AnimationCurve has no keys.", nameof(curve));

            if (samples < 2) 
                throw new ArgumentOutOfRangeException(nameof(samples), "Need at least 2 samples.");

            float a = minX ?? curve[0].time;
            float b = maxX ?? curve[curve.length - 1].time;

            if (!(b > a)) 
                throw new ArgumentException($"Empty or inverted domain ({a}..{b}).");

            Clear();

            // The endpoints land exactly on a and b, so float drift cannot build up across the steps.
            float step = (b - a) / (samples - 1);
            for (int i = 0; i < samples; i++)
            {
                float x = (i == 0) ? a : (i == samples - 1) ? b : a + step * i;
                float y = curve.Evaluate(x); // Respects tangents, weighted modes and wrap modes.
                AddPoint(x, y);
            }
        }
    }
}