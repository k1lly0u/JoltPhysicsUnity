using UnityEngine;
using UnityEngine.Serialization;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Jolt.Physics.Configuration
{
    /// <summary>
    /// Project-wide Jolt settings, the counterpart of Unity's Physics project settings. Holds the layers and
    /// collision matrix, world capacity, solver settings, gravity, thread pool and scratch memory size. Assign one
    /// to a <see cref="Jolt"/> component, or put one named JoltConfiguration in a Resources folder to make it the
    /// project default. Changes take effect the next time a world starts.
    /// </summary>
    [CreateAssetMenu(fileName = "JoltConfiguration", menuName = "Jolt/Configuration", order = 2)]
    [HelpURL(JoltDocumentation.ComponentsUrl + "JoltConfiguration.html")]
    public unsafe class JoltConfiguration : ScriptableObject
    {
        #region Physics System Settings

        [FormerlySerializedAs("physicsLayerMatrix")]
        [SerializeField]
        private PhysicsLayerMatrix physicsLayers = new PhysicsLayerMatrix();

        [SerializeField, Tooltip("Start the physics world automatically when a scene has no Jolt component.")]
        private bool autoCreateWorld = true;

        /// <summary>True to start the physics world automatically when a scene has no Jolt component.</summary>
        public bool AutoCreateWorld => autoCreateWorld;

        [Header("Default Layers")]
        [SerializeField, ObjectLayer, Tooltip("Object layer for static bodies and for shapes without a body, which act as implicit static colliders, when no layer is chosen on the body. Should map to the non-moving broad phase layer.")]
        private uint defaultStaticLayer = 0;

        [SerializeField, ObjectLayer, Tooltip("Object layer for kinematic and dynamic bodies when no layer is chosen on the body. Should map to a moving broad phase layer and collide with the default static layer.")]
        private uint defaultMovingLayer = 1;

        /// <summary>Object layer used by static bodies and implicit static colliders that do not choose one.</summary>
        public uint DefaultStaticLayer => ClampLayer(defaultStaticLayer, 0);

        /// <summary>Object layer used by kinematic and dynamic bodies that do not choose one.</summary>
        public uint DefaultMovingLayer => ClampLayer(defaultMovingLayer, 1);

        /// <summary>The default object layer for a body of <paramref name="motionType"/>.</summary>
        public uint GetDefaultObjectLayer(MotionType motionType)
            => motionType == MotionType.Static ? DefaultStaticLayer : DefaultMovingLayer;

        /// <summary>Number of object layers defined in <see cref="PhysicsLayers"/>.</summary>
        public int ObjectLayerCount => physicsLayers?.objectLayers?.Length ?? 0;

        // An out-of-range layer trips Jolt's layer table asserts, so fall back to a layer that exists.
        private uint ClampLayer(uint layer, uint fallback)
        {
            int count = ObjectLayerCount;
            if (count <= 0) return 0;

            if (layer < count) return layer;

            return fallback < count ? fallback : 0;
        }

        [Header("Physics System Settings")]
        [SerializeField, Tooltip("Maximum number of bodies to support.")]
        private uint maxBodies = 10240;

        [SerializeField, Range(0, 64), Tooltip("Number of body mutexes to use. Should be a power of 2 from 1 to 64. Use 0 to detect it automatically.")]
        private uint numBodyMutexes = 0;

        [SerializeField, Tooltip("Maximum number of body pairs to process. Anything beyond it falls through the world. This should generally be much higher than the maximum number of contact points, because many bodies are close without actually touching.")]
        private uint maxBodyPairs = 65536;

        [SerializeField, Tooltip("Maximum number of contact constraints to process. Anything beyond it falls through the world.")]
        private uint maxContactConstraints = 10240;

        /// <summary>The object layers, broad phase layers and collision matrix.</summary>
        public PhysicsLayerMatrix PhysicsLayers => physicsLayers;

        /// <summary>The most bodies the world can hold. Default 10240.</summary>
        public uint MaxBodies => maxBodies;

        /// <summary>Number of mutexes that guard body access. 0, the default, lets Jolt pick.</summary>
        public uint NumBodyMutexes => numBodyMutexes;

        /// <summary>
        /// The most body pairs the broad phase can report in one step. Pairs beyond it are dropped and those bodies
        /// fall through each other. Default 65536.
        /// </summary>
        public uint MaxBodyPairs => maxBodyPairs;

        /// <summary>
        /// The most contact constraints the solver handles in one step. Contacts beyond it are dropped. Default 10240.
        /// </summary>
        public uint MaxContactConstraints => maxContactConstraints;

        #endregion

        #region Physics Settings

        [Header("Physics Settings")]
        [SerializeField, Min(1)]
        private int maxInFlightBodyPairs = 16384;

        [SerializeField, Min(1), Tooltip("How many PhysicsStepListeners to notify in 1 batch.")]
        private int stepListenersBatchSize = 8;

        [SerializeField, Min(1), Tooltip("How many step listener batches are needed before spawning another job. Set it to int.MaxValue if no parallelism is desired.")]
        private int stepListenerBatchesPerJob = 1;

        [SerializeField, Range(0f, 1f), Tooltip("Baumgarte stabilization factor, the dimensionless fraction of the position error to fix in one update. 0 fixes nothing and 1 fixes all of it.")]
        private float baumgarte = 0.2f;

        [SerializeField, Min(0f)]
        private float speculativeContactDistance = 0.02f;

        [SerializeField, Min(0f), Tooltip("How far bodies are allowed to sink into each other, in meters.")]
        private float penetrationSlop = 0.02f;

        [SerializeField, Range(0f, 1f), Tooltip("Fraction of its inner radius a body must move per step to enable casting for the LinearCast motion quality.")]
        private float linearCastThreshold = 0.75f;

        [SerializeField, Range(0f, 1f), Tooltip("Fraction of its inner radius a body may penetrate another body for the LinearCast motion quality.")]
        private float linearCastMaxPenetration = 0.25f;

        [SerializeField, Min(0f), Tooltip("Maximum distance in meters at which two points count as lying on the same plane when building the contact manifold between two shape faces.")]
        private float manifoldTolerance = 1.0e-3f;

        [SerializeField, Min(0f), Tooltip("Maximum distance in meters to correct in a single iteration when solving position constraints.")]
        private float maxPenetrationDistance = 0.2f;

        [SerializeField, Min(0f), Tooltip("Maximum squared relative position change, in square meters, for a body pair to reuse the collision results from last frame.")]
        private float bodyPairCacheMaxDeltaPositionSq = 0.000001f; // Square(0.001f)

        [SerializeField, Range(0f, 1f), Tooltip("Maximum relative orientation change for a body pair to reuse the collision results from last frame, stored as the cosine of half the maximum angle.")]
        private float bodyPairCacheCosMaxDeltaRotationDiv2 = 0.99984769515639123915701155881391f;

        [SerializeField, Range(0f, 1f), Tooltip("Maximum angle between normals that allows manifolds between different sub shapes of the same body pair to be combined.")]
        private float contactNormalCosMaxDeltaRotation = 0.99619469809174553229501040247389f;

        [SerializeField, Min(0f), Tooltip("Maximum squared distance, in square meters, between the old and new contact point that still preserves contact forces for warm starting.")]
        private float contactPointPreserveLambdaMaxDistSq = 0.0001f; // Square(0.01f)

        [SerializeField, Min(0f), Tooltip("Maximum squared distance, in square meters, at which a vertex counts as the same as another vertex. The internal edge removal algorithm uses it to decide if two edges are shared.")]
        private float internalEdgeRemovalVertexToleranceSq = 1.0e-8f;

        [SerializeField, Min(1), Tooltip("Number of solver velocity iterations to run.")]
        private uint numVelocitySteps = 10;

        [SerializeField, Min(1), Tooltip("Number of solver position iterations to run.")]
        private uint numPositionSteps = 2;

        [SerializeField, Min(0f), Tooltip("Minimum velocity in m/s needed before a collision can be elastic.")]
        private float minVelocityForRestitution = 1.0f;

        [SerializeField, Min(0f), Tooltip("Time in seconds before an object is allowed to go to sleep.")]
        private float timeBeforeSleep = 0.5f;

        [SerializeField, Min(0f), Tooltip("A body is considered sleeping when all points on it move slower than this, in m/s.")]
        private float pointVelocitySleepThreshold = 0.03f;

        [Header("Debug Settings")]
        [SerializeField, Tooltip("Whether to use warm starting for constraints, which first applies the previous frame's impulses.")]
        private bool constraintWarmStart = true;

        [SerializeField, Tooltip("Whether to use the body pair cache, which removes the need for narrow phase collision detection when the orientation between two bodies didn't change.")]
        private bool useBodyPairContactCache = true;

        [SerializeField, Tooltip("Whether or not to reduce manifolds with similar contact normals into one contact manifold.")]
        private bool useManifoldReduction = true;

        [SerializeField, Tooltip("Whether to split large islands into smaller parallel batches of work to improve performance.")]
        private bool useLargeIslandSplitter = true;

        [SerializeField, Tooltip("Whether objects can go to sleep.")]
        private bool allowSleeping = true;

        [SerializeField, Tooltip("When false, collisions against non-active shared edges are prevented. Mainly for debugging the algorithm.")]
        private bool checkActiveEdges = true;

        [SerializeField, Min(1), Tooltip("Number of sub steps to perform for collision detection. Higher values can improve stability when simulating stacked bodies.")]
        private int collisionSteps = 1;

        [SerializeField]
        private Vector3 gravity = new Vector3(0, -9.81f, 0);

        /// <summary>
        /// Number of collision sub steps in each physics update. Raise it for better stability with fast or stacked
        /// bodies, at extra cost. Default 1.
        /// </summary>
        public int CollisionSteps => collisionSteps;

        /// <summary>World gravity in m/s², like Physics.gravity. Default (0, -9.81, 0).</summary>
        public Vector3 Gravity => gravity;

        /// <summary>Copies the solver, sleep and debug settings of this asset into a Jolt PhysicsSettings struct.</summary>
        public void BuildPhysicsSettings(PhysicsSettings* settings)
        {
            settings->MaxInFlightBodyPairs = maxInFlightBodyPairs;
            settings->StepListenersBatchSize = stepListenersBatchSize;
            settings->StepListenerBatchesPerJob = stepListenerBatchesPerJob;
            settings->Baumgarte = baumgarte;
            settings->SpeculativeContactDistance = speculativeContactDistance;
            settings->PenetrationSlop = penetrationSlop;
            settings->LinearCastThreshold = linearCastThreshold;
            settings->LinearCastMaxPenetration = linearCastMaxPenetration;
            settings->ManifoldTolerance = manifoldTolerance;
            settings->MaxPenetrationDistance = maxPenetrationDistance;
            settings->BodyPairCacheMaxDeltaPositionSq = bodyPairCacheMaxDeltaPositionSq;
            settings->BodyPairCacheCosMaxDeltaRotationDiv2 = bodyPairCacheCosMaxDeltaRotationDiv2;
            settings->ContactNormalCosMaxDeltaRotation = contactNormalCosMaxDeltaRotation;
            settings->ContactPointPreserveLambdaMaxDistSq = contactPointPreserveLambdaMaxDistSq;
            settings->InternalEdgeRemovalVertexToleranceSq = internalEdgeRemovalVertexToleranceSq;
            settings->NumVelocitySteps = numVelocitySteps;
            settings->NumPositionSteps = numPositionSteps;
            settings->MinVelocityForRestitution = minVelocityForRestitution;
            settings->TimeBeforeSleep = timeBeforeSleep;
            settings->PointVelocitySleepThreshold = pointVelocitySleepThreshold;
            settings->ConstraintWarmStart = constraintWarmStart;
            settings->UseBodyPairContactCache = useBodyPairContactCache;
            settings->UseManifoldReduction = useManifoldReduction;
            settings->UseLargeIslandSplitter = useLargeIslandSplitter;
            settings->AllowSleeping = allowSleeping;
            settings->CheckActiveEdges = checkActiveEdges;
        }

        #endregion

        #region Job System Thread Pool Settings

        [Header("Job System Thread Pool Settings")]
        [SerializeField, Min(1), Tooltip("Max number of jobs that can be allocated at any time")]
        private uint maxJobs = 2048;

        [SerializeField, Min(1), Tooltip("Max number of barriers that can be allocated at any time")]
        private uint maxBarriers = 8;

        /// <summary>The most job barriers Jolt's job system can have at once. Default 8.</summary>
        public uint MaxBarriers => maxBarriers;

        /// <summary>The most jobs Jolt's job system can have at once. Default 2048.</summary>
        public uint MaxJobs => maxJobs;

        #endregion

        #region Temp Allocator Settings

        [Header("Temp Allocator Settings")]
        [SerializeField, Min(1), Tooltip("Size in bytes of the temporary allocator used for physics queries and other temporary allocations.")]
        // 16 MB is plenty for typical scenes. A step that needs more uses malloc for the rest, which is slower.
        // Raise it to 32 or 64 MB for very large scenes.
        private uint tempAllocatorSize = 16 * 1024 * 1024;

        /// <summary>
        /// Size in bytes of the scratch memory used while stepping and querying. Default 16 MB. A step that needs
        /// more uses slower heap memory for the rest, so raise it for very large scenes.
        /// </summary>
        public uint TempAllocatorSize => tempAllocatorSize;

        #endregion

        #region Loading

        /// <summary>
        /// Finds the project configuration. Looks for Resources/JoltConfiguration first, then in the Editor for any
        /// JoltConfiguration asset in the project. When there is none it returns a new temporary instance with
        /// default settings.
        /// </summary>
        /// <param name="silent">True to skip the log messages about where the configuration came from.</param>
        public static JoltConfiguration LoadOrDefault(bool silent = false)
        {
            JoltConfiguration configuration = Resources.Load<JoltConfiguration>("JoltConfiguration");
            if (configuration)
            {
                return configuration;
            }

            #if UNITY_EDITOR
            string[] guids = AssetDatabase.FindAssets("t:JoltConfiguration");
            if (guids.Length > 0)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[0]);
                configuration = AssetDatabase.LoadAssetAtPath<JoltConfiguration>(path);

                if (configuration)
                {
                    if (!silent)
                        Debug.Log($"[Jolt] Loaded JoltConfiguration from project: {path}");

                    return configuration;
                }
            }
            #endif

            if (!silent)
                Debug.LogWarning("[Jolt] No JoltConfiguration asset found. Using a temporary default configuration instance.");

            return CreateInstance<JoltConfiguration>();
        }

        #endregion
    }
}