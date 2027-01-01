using System.Collections.Generic;
using UnityEngine;

namespace Jolt.Physics.Examples.Queries
{
    /// <summary>
    /// Put this on a body with Is Sensor on. It counts the objects inside with OnJoltTriggerEnter, Stay and Exit, which
    /// arrive on the main thread after each physics step like Unity's OnTriggerEnter, Stay and Exit.
    /// </summary>
    public class TriggerZone : MonoBehaviour
    {
        /// <summary>Optional tint that shows whether something is inside.</summary>
        public ExampleTint visual;

        /// <summary>Optional label that shows the counts.</summary>
        public ExampleLabel label;

        /// <summary>Tint while the zone is empty.</summary>
        public Color emptyColor = new(0.3f, 0.85f, 0.4f);

        /// <summary>Tint while something is inside.</summary>
        public Color occupiedColor = new(1f, 0.6f, 0.2f);

        /// <summary>Number of OnJoltTriggerEnter messages.</summary>
        public int enterCount;

        /// <summary>Number of OnJoltTriggerStay messages.</summary>
        public int stayCount;

        /// <summary>Number of OnJoltTriggerExit messages.</summary>
        public int exitCount;

        private readonly HashSet<GameObject> _inside = new();

        /// <summary>Number of objects inside the zone right now.</summary>
        public int InsideCount => _inside.Count;

        private void Start() => Refresh();

        private void OnJoltTriggerEnter(JoltCollision other)
        {
            enterCount++;
            _inside.Add(other.gameObject);
            Refresh();
        }

        private void OnJoltTriggerStay(JoltCollision other)
        {
            stayCount++;
        }

        private void OnJoltTriggerExit(JoltCollision other)
        {
            exitCount++;
            _inside.Remove(other.gameObject);
            Refresh();
        }

        private void Refresh()
        {
            if (visual)
            {
                visual.color = _inside.Count > 0 ? occupiedColor : emptyColor;
                visual.Apply();
            }

            if (label)
                label.text = $"{name}\ninside {_inside.Count}   enter {enterCount}   exit {exitCount}";
        }
    }
}
