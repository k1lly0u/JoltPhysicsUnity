using UnityEngine;

namespace Jolt.Physics.Examples.SoftBodies
{
    /// <summary>Raises a soft body's <see cref="SoftPhysicsBody.Pressure"/> at runtime, from <see cref="from"/> to <see cref="to"/>.</summary>
    [AddComponentMenu("Jolt/Examples/Soft Bodies/Balloon Pump")]
    [RequireComponent(typeof(SoftPhysicsBody))]
    public class BalloonPump : MonoBehaviour
    {
        /// <summary>Pressure at the start.</summary>
        public float from;

        /// <summary>Pressure at the end.</summary>
        public float to = 4000f;

        /// <summary>Seconds to wait before pumping.</summary>
        public float delay = 1.5f;

        /// <summary>Seconds the pressure takes to go from <see cref="from"/> to <see cref="to"/>.</summary>
        public float duration = 2f;

        private SoftPhysicsBody _body;
        private float _time;

        private void Awake() => _body = GetComponent<SoftPhysicsBody>();

        private void FixedUpdate()
        {
            if (!_body.IsValid)
                return;

            _time += Time.fixedDeltaTime;
            float t = Mathf.Clamp01((_time - delay) / Mathf.Max(0.01f, duration));

            float pressure = Mathf.Lerp(from, to, t);
            if (!Mathf.Approximately(pressure, _body.Pressure))
                _body.Pressure = pressure;
        }
    }
}
