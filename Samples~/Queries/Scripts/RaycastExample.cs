using UnityEngine;
using UnityEngine.Serialization;

namespace Jolt.Physics.Examples.Queries
{
    /// <summary>
    /// Casts a ray along this object's forward axis with <see cref="JoltPhysics.Raycast(Vector3, Vector3, out JoltRaycastHit, float, JoltLayerMask, JoltQueryTriggerInteraction)"/>,
    /// or collects every hit with <see cref="JoltPhysics.RaycastNonAlloc(Vector3, Vector3, JoltRaycastHit[], float, JoltLayerMask, JoltQueryTriggerInteraction)"/>.
    /// The code is the same as with Unity's Physics.Raycast, with a <see cref="JoltLayerMask"/> in place of a LayerMask.
    /// </summary>
    public class RaycastExample : QueryExample, ISerializationCallbackReceiver
    {
        /// <summary>Length of the ray in metres.</summary>
        public float maxDistance = 20f;

        /// <summary>The Jolt object layers the ray can hit.</summary>
        [Tooltip("The Jolt object layers the ray can hit.")]
        public JoltLayerMask layerMask = JoltLayerMask.Everything;

        // Scenes saved before layerMask became a JoltLayerMask hold it as an int under the same name.
        [SerializeField, HideInInspector, FormerlySerializedAs("layerMask")]
        private int legacyLayerMask = ~0;

        /// <summary>
        /// Whether the ray hits sensors. UseGlobal follows JoltPhysics.queriesHitTriggers, which is true by default as
        /// in Unity.
        /// </summary>
        [Tooltip("UseGlobal follows JoltPhysics.queriesHitTriggers, which is true by default like in Unity.")]
        public JoltQueryTriggerInteraction triggerInteraction = JoltQueryTriggerInteraction.UseGlobal;

        /// <summary>Report every hit along the ray instead of only the closest one.</summary>
        [Tooltip("Report every hit along the ray instead of the closest one.")]
        public bool allHits;

        private readonly JoltRaycastHit[] _results = new JoltRaycastHit[16];

        protected override void RunQuery()
        {
            Vector3 origin = transform.position;
            Vector3 direction = transform.forward;

            if (allHits)
            {
                int count = JoltPhysics.RaycastNonAlloc(origin, direction, _results, maxDistance, layerMask, triggerInteraction);
                for (int i = 0; i < count; i++)
                    hits.Add(_results[i].gameObject);

                ShowBeam(origin, origin + direction * maxDistance);
                ShowMarker(count > 0 ? _results[count - 1].point : origin, count > 0);
                Result = $"{count} hits: {string.Join(", ", hits.ConvertAll(NameOf))}";
                return;
            }

            if (JoltPhysics.Raycast(origin, direction, out JoltRaycastHit hit, maxDistance, layerMask, triggerInteraction))
            {
                hits.Add(hit.gameObject);
                ShowBeam(origin, hit.point);
                ShowMarker(hit.point);
                Result = $"{NameOf(hit.gameObject)} at {hit.distance:0.0} m";
            }
            else
            {
                ShowBeam(origin, origin + direction * maxDistance);
                ShowMarker(origin, false);
                Result = "no hit";
            }
        }

        void ISerializationCallbackReceiver.OnBeforeSerialize()
        {
        }

        void ISerializationCallbackReceiver.OnAfterDeserialize()
        {
            if (legacyLayerMask == ~0)
                return;

            layerMask = legacyLayerMask;
            legacyLayerMask = ~0;
        }
    }
}
