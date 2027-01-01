using System.Collections.Generic;
using UnityEngine;

namespace Jolt.Physics.Examples.Queries
{
    /// <summary>
    /// Base of the query examples. It runs its query every physics step, keeps the objects it hit with the nearest
    /// first, and shows the result with an optional beam, marker and label.
    /// </summary>
    public abstract class QueryExample : MonoBehaviour
    {
        /// <summary>Shown on the label above the result.</summary>
        [Tooltip("Shown on the label above the result.")]
        public string title;

        /// <summary>Optional thin box stretched from the query start to the hit, or to the end of the query.</summary>
        [Tooltip("Optional thin box stretched from the query start to the hit, or to the end of the query.")]
        public Transform beam;

        /// <summary>
        /// Optional object moved to the hit point. For shape casts it moves to where the shape stopped.
        /// </summary>
        [Tooltip("Optional object moved to the hit point. For shape casts it moves to where the shape stopped.")]
        public Transform marker;

        /// <summary>Optional label that shows <see cref="title"/> and <see cref="Result"/>.</summary>
        public ExampleLabel label;

        /// <summary>The objects the last query hit, nearest first.</summary>
        public readonly List<GameObject> hits = new();

        /// <summary>One line describing the last result.</summary>
        public string Result { get; protected set; } = "";

        private void FixedUpdate()
        {
            hits.Clear();
            RunQuery();

            if (label)
                label.text = string.IsNullOrEmpty(title) ? Result : $"{title}\n{Result}";
        }

        /// <summary>Runs the query, fills <see cref="hits"/> and <see cref="Result"/>.</summary>
        protected abstract void RunQuery();

        /// <summary>Stretches the beam between two points, or hides it when they are the same.</summary>
        protected void ShowBeam(Vector3 from, Vector3 to)
        {
            if (!beam)
                return;

            Vector3 delta = to - from;
            beam.gameObject.SetActive(delta.sqrMagnitude > 1e-6f);

            if (!beam.gameObject.activeSelf)
                return;

            beam.SetPositionAndRotation(from + delta * 0.5f, Quaternion.LookRotation(delta));
            Vector3 scale = beam.localScale;
            beam.localScale = new Vector3(scale.x, scale.y, delta.magnitude);
        }

        /// <summary>Moves the marker to <paramref name="position"/> and shows or hides it.</summary>
        protected void ShowMarker(Vector3 position, bool visible = true)
        {
            if (!marker)
                return;

            marker.gameObject.SetActive(visible);
            marker.position = position;
        }

        /// <summary>Returns the object's name, or a placeholder for a missing object.</summary>
        protected static string NameOf(GameObject go) => go ? go.name : "(no object)";
    }
}
