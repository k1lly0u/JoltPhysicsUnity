using System;
using System.Linq;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Holds the Jolt physics layer definitions and their collision matrix together as one serializable unit.
    /// </summary>
    [Serializable]
    public class PhysicsLayerMatrix
    {
        /// <summary>The broad phase layers. The defaults are NonMoving and Moving.</summary>
        [SerializeField]
        public PhysicsBroadphaseLayer[] broadPhaseLayers = BuildDefaultBroadphaseLayers();

        /// <summary>
        /// The object layers, indexed by layer number. The defaults are NonMoving, Moving, Sensor and Debris.
        /// </summary>
        [SerializeField]
        public PhysicsObjectLayer[] objectLayers = BuildDefaultObjectLayers();

        /// <summary>
        /// Which object layers collide, stored as a flat row-major n by n array where n is the number of object
        /// layers. Entry <c>a * n + b</c> is true when layer a collides with layer b. Like Unity's Layer Collision
        /// Matrix. Read it with <see cref="GetCollision"/>.
        /// </summary>
        [SerializeField]
        public bool[] collisionMatrix = BuildDefaultMatrix();

        /// <summary>
        /// Builds the three Jolt layer tables a PhysicsSystem needs from these layers and the collision matrix.
        /// Only the upper triangle of the matrix is read, so keep it symmetric. The caller owns the returned tables.
        /// </summary>
        /// <param name="broadPhaseLayerInterface">Maps each object layer to its broad phase layer.</param>
        /// <param name="objectLayerPairFilter">Says which object layer pairs collide.</param>
        /// <param name="objectVsBroadPhaseLayerFilter">Says which broad phase layers each object layer can touch.</param>
        public void BuildPhysicsLayerMatrix(
            out BroadPhaseLayerInterfaceTable broadPhaseLayerInterface, 
            out ObjectLayerPairFilterTable objectLayerPairFilter, 
            out ObjectVsBroadPhaseLayerFilterTable objectVsBroadPhaseLayerFilter)
        {
            int numObjectLayers = objectLayers.Length;
            int numBroadPhaseLayers = broadPhaseLayers.Length;

            objectLayerPairFilter = ObjectLayerPairFilterTable.Create((uint)numObjectLayers);
            for (int i = 0; i < numObjectLayers; i++)
            for (int j = i; j < numObjectLayers; j++)
            {
                if (GetCollision(i, j))
                    objectLayerPairFilter.EnableCollision((uint)i, (uint)j);
            }

            broadPhaseLayerInterface = BroadPhaseLayerInterfaceTable.Create((uint)numObjectLayers, (uint)numBroadPhaseLayers);

            for (int i = 0; i < numObjectLayers; i++)
                broadPhaseLayerInterface.MapObjectToBroadPhaseLayer((uint)i, objectLayers[i].BroadPhaseLayer);

            objectVsBroadPhaseLayerFilter = ObjectVsBroadPhaseLayerFilterTable.Create(
                broadPhaseLayerInterface, (uint)numBroadPhaseLayers,
                objectLayerPairFilter,    (uint)numObjectLayers);
        }

        /// <summary>
        /// True when object layers <paramref name="layerA"/> and <paramref name="layerB"/> collide. Does no range
        /// checks. Like Physics.GetIgnoreLayerCollision, but with the opposite meaning.
        /// </summary>
        public bool GetCollision(int layerA, int layerB)
            => collisionMatrix[layerA * objectLayers.Length + layerB];

        /// <summary>True when <paramref name="layer"/> is a defined object layer.</summary>
        public bool IsValidLayer(uint layer) => objectLayers != null && layer < objectLayers.Length;

        /// <summary>True when <paramref name="layer"/> is defined and collides with at least one layer.</summary>
        public bool CollidesWithAnything(uint layer)
        {
            if (!IsValidLayer(layer) || collisionMatrix == null)
                return false;

            int n = objectLayers.Length;
            if (collisionMatrix.Length < n * n)
                return false;

            for (int i = 0; i < n; i++)
                if (GetCollision((int)layer, i))
                    return true;

            return false;
        }

        #region Default Values

        private static PhysicsBroadphaseLayer[] BuildDefaultBroadphaseLayers()
        {
            return new PhysicsBroadphaseLayer[]
            {
                new PhysicsBroadphaseLayer() { Name = "NonMoving" },
                new PhysicsBroadphaseLayer() { Name = "Moving" },
            };
        }
        private static PhysicsObjectLayer[] BuildDefaultObjectLayers()
        {
            return new PhysicsObjectLayer[]
            {
                new() { Name = "NonMoving", BroadPhaseLayer = 0 },
                new() { Name = "Moving", BroadPhaseLayer = 1 },
                new() { Name = "Sensor", BroadPhaseLayer = 1 },
                new() { Name = "Debris", BroadPhaseLayer = 1 },
            };
        }

        private static bool[] BuildDefaultMatrix()
        {
            // Default collision rules. Statics never need to collide with each other. Moving objects land on and
            // slide along the world, and debris settles on it. Sensors are triggered by movers, not by static
            // geometry. Moving objects such as characters and vehicles push each other, are the main trigger source
            // for sensors and interact with debris. Sensors don't need to detect each other. Debris is too cheap and
            // numerous to trigger sensors, and debris against debris is skipped for performance.

            const int n = 4;
            bool[] m = new bool[n * n];

            void Enable(int a, int b)
            {
                m[a * n + b] = true;
                m[b * n + a] = true;
            }

            // Layer indices match the order in BuildDefaultObjectLayers.
            const int NonMoving = 0, Moving = 1, Sensor = 2, Debris = 3;

            Enable(NonMoving, Moving);
            Enable(NonMoving, Debris);
            Enable(Moving,    Moving);
            Enable(Moving,    Sensor);
            Enable(Moving,    Debris);

            return m;
        }

        #endregion
    }
}