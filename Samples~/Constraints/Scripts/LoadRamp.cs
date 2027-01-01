using UnityEngine;

namespace Jolt.Physics.Examples.Constraints
{
    /// <summary>
    /// Pulls a body with a force that grows steadily from <see cref="startStep"/> on, so the joint holding it carries
    /// more and more load until it breaks. The label on the body shows the extra load.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Constraints/Load Ramp")]
    public class LoadRamp : MonoBehaviour
    {
        /// <summary>The body to pull.</summary>
        public RigidPhysicsBody body;

        /// <summary>World space direction of the pull.</summary>
        public Vector3 direction = Vector3.down;

        /// <summary>Force added per second, in N/s.</summary>
        [Tooltip("Force added per second, in N/s.")]
        public float rate = 100f;

        /// <summary>Physics steps to wait before the force starts to grow.</summary>
        public int startStep = 25;

        /// <summary>The force stops growing at this value, in N.</summary>
        public float maxForce = 1000f;

        /// <summary>Extra force applied in the last step, in N.</summary>
        public float CurrentLoad { get; private set; }

        private int _steps;
        private ExampleLabel _label;
        private JointBreakRecorder _recorder;

        private void Start()
        {
            if (!body)
                return;

            _label = body.GetComponent<ExampleLabel>();
            _recorder = body.GetComponent<JointBreakRecorder>();
        }

        private void FixedUpdate()
        {
            if (!body || !body.IsValid)
                return;

            _steps++;
            CurrentLoad = Mathf.Min(maxForce, Mathf.Max(0, _steps - startStep) * Time.fixedDeltaTime * rate);

            if (CurrentLoad <= 0f)
                return;

            body.AddForce(direction.normalized * CurrentLoad);
            // After a break the recorder owns the label.
            if (_label && (!_recorder || _recorder.Count == 0))
                _label.text = $"Extra load {CurrentLoad:0} N";
        }
    }
}
