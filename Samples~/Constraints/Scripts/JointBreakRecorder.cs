using UnityEngine;

namespace Jolt.Physics.Examples.Constraints
{
    /// <summary>
    /// Receives <c>OnJointBreak(float)</c>, the message a breaking joint sends to its GameObject just like Unity's
    /// joints do, records it and turns the label on this GameObject red.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Constraints/Joint Break Recorder")]
    public class JointBreakRecorder : MonoBehaviour
    {
        /// <summary>Number of OnJointBreak messages received.</summary>
        public int Count { get; private set; }

        /// <summary>Force or torque passed with the last message.</summary>
        public float Force { get; private set; }

        /// <summary>Physics step of the last message, counted from 1, or 0 when there was none.</summary>
        public int Step { get; private set; }

        private int _fixedUpdates;

        // Jolt steps at the end of the FixedUpdate phase, so the n-th FixedUpdate is followed by the n-th step.
        private void FixedUpdate() => _fixedUpdates++;

        private void OnJointBreak(float breakForce)
        {
            Count++;
            Force = breakForce;
            Step = _fixedUpdates;

            if (TryGetComponent(out ExampleLabel label))
            {
                label.text = $"Broke ({breakForce:0})";
                label.color = new Color(1f, 0.4f, 0.35f);
            }
        }
    }
}
