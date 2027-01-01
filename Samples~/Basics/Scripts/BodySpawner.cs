using System.Collections.Generic;
using UnityEngine;

namespace Jolt.Physics.Examples.Basics
{
    /// <summary>
    /// Creates bodies at runtime the way a game would. It makes a primitive GameObject, adds a shape component and
    /// then a <see cref="RigidPhysicsBody"/>, which creates the body and adds it to the world inside AddComponent.
    /// Every few steps it drops a layer of boxes and spheres above <see cref="transform"/>, and it tints each body
    /// orange while awake and blue while asleep. Press W to wake every body up.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Basics/Body Spawner")]
    public class BodySpawner : StepBehaviour
    {
        /// <summary>How many bodies to create in total.</summary>
        [Min(1)] public int total = 300;

        /// <summary>How many bodies each batch drops.</summary>
        [Min(1)] public int perBatch = 25;

        /// <summary>Physics steps between two batches.</summary>
        [Min(1)] public int everySteps = 12;

        /// <summary>Size of the spawn area in X and Z around this object, in metres.</summary>
        [Tooltip("Spawn area size in X and Z around this object, and the height above it.")]
        public Vector2 area = new(5f, 5f);

        /// <summary>Height above this object that bodies spawn at, in metres.</summary>
        public float height = 8f;

        /// <summary>Edge length of a box and diameter of a sphere, in metres.</summary>
        public float size = 0.5f;

        /// <summary>
        /// Every n-th body is a sphere, and 0 spawns boxes only. Spheres keep rolling over a pile, which keeps it awake
        /// longer.
        /// </summary>
        [Tooltip("Every n-th body is a sphere, and 0 spawns boxes only. Spheres keep rolling over a pile, which keeps it awake longer.")]
        [Min(0)] public int sphereEvery = 3;

        /// <summary>Seed for the random jitter and rotations, so every run spawns the same bodies.</summary>
        public int seed = 1;

        /// <summary>Tint of a body while it is awake.</summary>
        public Color awakeColor = new(0.95f, 0.55f, 0.2f);

        /// <summary>Tint of a body while it sleeps.</summary>
        public Color asleepColor = new(0.35f, 0.5f, 0.8f);

        private readonly List<RigidPhysicsBody> _bodies = new();
        private readonly List<bool> _shownAsleep = new();
        private System.Random _random;

        /// <summary>The bodies created so far, in spawn order.</summary>
        public IReadOnlyList<RigidPhysicsBody> Bodies => _bodies;

        private void Awake() => _random = new System.Random(seed);

        protected override void OnStep(int completedSteps)
        {
            if (_bodies.Count >= total || completedSteps % everySteps != 0)
                return;

            // Every layer moves its grid by a random part of a cell. Dropping each layer on the same grid points stacks
            // the bodies into columns, and a column that happens not to topple can stand as high as the walls of a bin.
            int side = Mathf.CeilToInt(Mathf.Sqrt(perBatch));
            float shiftU = ((float)_random.NextDouble() - 0.5f) / side;
            float shiftV = ((float)_random.NextDouble() - 0.5f) / side;

            // Each body also moves randomly inside its cell, but never so far that it overlaps a neighbour.
            float radius = size * 0.87f;
            float jitterX = Mathf.Max(0f, area.x / side - 2f * radius);
            float jitterZ = Mathf.Max(0f, area.y / side - 2f * radius);

            for (int i = 0; i < perBatch && _bodies.Count < total; i++)
            {
                float u = (i % side + 0.5f) / side - 0.5f + shiftU;
                float v = (i / side + 0.5f) / side - 0.5f + shiftV;
                float dx = ((float)_random.NextDouble() - 0.5f) * jitterX;
                float dz = ((float)_random.NextDouble() - 0.5f) * jitterZ;
                Vector3 position = transform.position + new Vector3(u * area.x + dx, height, v * area.y + dz);
                Spawn(position, sphereEvery > 0 && _bodies.Count % sphereEvery == 0);
            }
        }

        private void Spawn(Vector3 position, bool sphere)
        {
            GameObject go = GameObject.CreatePrimitive(sphere ? PrimitiveType.Sphere : PrimitiveType.Cube);
            go.name = $"{(sphere ? "Sphere" : "Box")} {_bodies.Count + 1}";
            Destroy(go.GetComponent<Collider>());   // The PhysX collider of the primitive is not used.
            go.transform.SetParent(transform, true);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(_random.Next(360), _random.Next(360), _random.Next(360)));
            go.transform.localScale = Vector3.one * size;

            // Shape first, then the body, because the body gathers the shape when it is created.
            if (sphere)
                go.AddComponent<SpherePhysicsShape>();
            else
                go.AddComponent<BoxPhysicsShape>();

            RigidPhysicsBody body = go.AddComponent<RigidPhysicsBody>();

            go.AddComponent<ExampleTint>().color = awakeColor;
            _bodies.Add(body);
            _shownAsleep.Add(false);
        }

        private void Update()
        {
            if (ExampleInput.GetKeyDown(KeyCode.W))
                foreach (RigidPhysicsBody body in _bodies)
                    body.WakeUp();

            for (int i = 0; i < _bodies.Count; i++)
            {
                bool asleep = _bodies[i].IsSleeping();
                if (asleep == _shownAsleep[i])
                    continue;

                _shownAsleep[i] = asleep;
                ExampleTint tint = _bodies[i].GetComponent<ExampleTint>();
                tint.color = asleep ? asleepColor : awakeColor;
                tint.Apply();
            }
        }
    }
}
