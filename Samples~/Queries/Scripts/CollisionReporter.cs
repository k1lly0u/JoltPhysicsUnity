using UnityEngine;

namespace Jolt.Physics.Examples.Queries
{
    /// <summary>
    /// Receives OnJoltCollisionEnter, Stay and Exit through the handler interfaces, keeps a few numbers about them and
    /// shows the contact points with markers. Like Unity's OnCollisionEnter, they arrive on the main thread after each
    /// step.
    /// </summary>
    public class CollisionReporter : MonoBehaviour, IJoltCollisionEnterHandler, IJoltCollisionStayHandler, IJoltCollisionExitHandler
    {
        /// <summary>Optional label that shows the counts.</summary>
        public ExampleLabel label;

        /// <summary>Small objects moved to the contact points of the last Enter or Stay.</summary>
        [Tooltip("Small objects moved to the contact points of the last Enter or Stay.")]
        public Transform[] contactMarkers = new Transform[0];

        /// <summary>Number of OnJoltCollisionEnter calls.</summary>
        public int enterCount;

        /// <summary>Number of OnJoltCollisionStay calls.</summary>
        public int stayCount;

        /// <summary>Number of OnJoltCollisionExit calls.</summary>
        public int exitCount;

        /// <summary>Largest impulse of an Enter, in N·s.</summary>
        [Tooltip("Largest impulse of an Enter in N·s.")]
        public float maxImpulse;

        /// <summary>Most contact points seen in one callback.</summary>
        [Tooltip("Most contact points seen in one callback.")]
        public int maxContacts;

        /// <summary>Contact normal of the last Enter or Stay, pointing from the other object toward this one.</summary>
        [Tooltip("Contact normal of the last Enter or Stay, pointing from the other object toward this one.")]
        public Vector3 lastNormal;

        /// <summary>Called when another collider starts touching this one, like OnCollisionEnter.</summary>
        public void OnJoltCollisionEnter(JoltCollision collision)
        {
            enterCount++;
            maxImpulse = Mathf.Max(maxImpulse, collision.impulse.magnitude);
            Record(collision);
        }

        /// <summary>Called every step while the colliders keep touching, like OnCollisionStay.</summary>
        public void OnJoltCollisionStay(JoltCollision collision)
        {
            stayCount++;
            Record(collision);
        }

        /// <summary>Called when the colliders stop touching, like OnCollisionExit. Hides the markers.</summary>
        public void OnJoltCollisionExit(JoltCollision collision)
        {
            exitCount++;
            foreach (Transform marker in contactMarkers)
                marker.gameObject.SetActive(false);
            UpdateLabel();
        }

        private void Record(JoltCollision collision)
        {
            lastNormal = collision.normal;
            maxContacts = Mathf.Max(maxContacts, collision.contactCount);

            for (int i = 0; i < contactMarkers.Length; i++)
            {
                bool used = i < collision.contactCount;
                contactMarkers[i].gameObject.SetActive(used);

                if (used)
                    contactMarkers[i].position = collision.GetContact(i).point;
            }
            UpdateLabel();
        }

        private void Start()
        {
            foreach (Transform marker in contactMarkers)
                marker.gameObject.SetActive(false);
            UpdateLabel();
        }

        private void UpdateLabel()
        {
            if (label)
                label.text = $"{name}\nenter {enterCount}  stay {stayCount}  exit {exitCount}\nimpulse {maxImpulse:0.0} N·s  points {maxContacts}";
        }
    }
}
