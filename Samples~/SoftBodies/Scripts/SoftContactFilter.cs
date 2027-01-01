using UnityEngine;

namespace Jolt.Physics.Examples.SoftBodies
{
    /// <summary>
    /// Decides the soft body's contacts in <see cref="SoftPhysicsBody.ContactValidate"/>, which runs on a Jolt worker
    /// thread, and draws the particle contacts of the last step. It also counts the main-thread contact events for the
    /// checks.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Soft Bodies/Soft Contact Filter")]
    [RequireComponent(typeof(SoftPhysicsBody))]
    public class SoftContactFilter : MonoBehaviour
    {
        /// <summary>What the filter does with each contact.</summary>
        public enum Mode
        {
            /// <summary>Keeps every contact.</summary>
            Accept,

            /// <summary>Drops every contact, so the soft body passes through other bodies.</summary>
            Reject,
        }

        /// <summary>What the filter does with each contact. Read when the component is enabled.</summary>
        public Mode mode;

        /// <summary>BodyContactEnter events received.</summary>
        public int EnterCount { get; private set; }

        /// <summary>ContactsUpdated events received.</summary>
        public int UpdateCount { get; private set; }

        private SoftPhysicsBody _body;
        private volatile Mode _mode;

        private void Awake() => _body = GetComponent<SoftPhysicsBody>();

        private void OnEnable()
        {
            _mode = mode;
            _body.ContactValidate += ValidateContact;
            _body.BodyContactEnter += OnEnter;
            _body.ContactsUpdated += OnUpdated;
        }

        private void OnDisable()
        {
            _body.ContactValidate -= ValidateContact;
            _body.BodyContactEnter -= OnEnter;
            _body.ContactsUpdated -= OnUpdated;
        }

        // Runs on a worker thread, so it only reads plain data.
        private SoftBodyValidateResult ValidateContact(SoftPhysicsBody soft, BodyID other, ref SoftBodyContactSettings settings)
            => _mode == Mode.Reject ? SoftBodyValidateResult.RejectContact : SoftBodyValidateResult.AcceptContact;

        private void OnEnter(SoftPhysicsBody soft, BodyID other) => EnterCount++;

        private void OnUpdated(SoftPhysicsBody soft)
        {
            UpdateCount++;
            foreach (SoftBodyContact c in soft.Contacts)
                Debug.DrawRay(c.Point, c.Normal * 0.3f, Color.red, Time.fixedDeltaTime);
        }
    }
}
