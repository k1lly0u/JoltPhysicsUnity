using System;
using Jolt.Physics.Configuration;
using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Maps Unity's named GameObject layers onto Jolt object layers of a configuration. Each Unity layer gets one
    /// object layer with the same name, with collisions copied from Unity's Layer Collision Matrix.
    /// </summary>
    public static class JoltLayerMapping
    {
        /// <summary>Most object layers a configuration can hold.</summary>
        public const int MaxObjectLayers = 32;
        private const int UnityDefaultLayer = 0;

        /// <summary>
        /// Returns the object layer for <paramref name="unityLayer"/>. For Unity's Default layer this is <c>null</c>,
        /// so bodies keep the configuration's default layers. Otherwise it is the object layer with the same name,
        /// added when missing. Returns null when the configuration is full.
        /// </summary>
        public static uint? GetOrAddLayer(JoltConfiguration config, int unityLayer, bool moving)
        {
            if (!config || unityLayer == UnityDefaultLayer)
                return null;

            string name = LayerMask.LayerToName(unityLayer);
            if (string.IsNullOrEmpty(name))
                name = $"Layer {unityLayer}";

            PhysicsLayerMatrix matrix = config.PhysicsLayers;
            int existing = Array.FindIndex(matrix.objectLayers, l => l.Name == name);

            if (existing >= 0)
            {
                // A layer made for static objects that now also holds moving ones must use the moving broad phase.
                if (moving && matrix.objectLayers[existing].BroadPhaseLayer == BroadPhaseOf(config, config.DefaultStaticLayer)
                    && BroadPhaseOf(config, config.DefaultMovingLayer) != BroadPhaseOf(config, config.DefaultStaticLayer))
                {
                    Undo.RecordObject(config, "Map Unity layer to Jolt");
                    matrix.objectLayers[existing].BroadPhaseLayer = BroadPhaseOf(config, config.DefaultMovingLayer);
                    EditorUtility.SetDirty(config);
                }

                return (uint)existing;
            }

            int n = matrix.objectLayers.Length;
            if (n >= MaxObjectLayers)
            {
                Debug.LogWarning($"[Jolt] Cannot add an object layer for Unity layer '{name}': '{config.name}' already has {MaxObjectLayers} layers.", config);
                return null;
            }

            Undo.RecordObject(config, "Map Unity layer to Jolt");

            bool[] old = matrix.collisionMatrix ?? new bool[0];
            bool OldCollision(int a, int b) => a * n + b < old.Length && old[a * n + b];

            PhysicsObjectLayer[] layers = new PhysicsObjectLayer[n + 1];
            Array.Copy(matrix.objectLayers, layers, n);
            layers[n] = new PhysicsObjectLayer
            {
                Name = name,
                BroadPhaseLayer = BroadPhaseOf(config, moving ? config.DefaultMovingLayer : config.DefaultStaticLayer),
            };

            int size = n + 1;
            bool[] grid = new bool[size * size];
            for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                grid[i * size + j] = OldCollision(i, j);

            for (int other = 0; other < size; other++)
            {
                bool collide = CollidesWith(config, matrix, layers, unityLayer, other, n, OldCollision);
                grid[n * size + other] = collide;
                grid[other * size + n] = collide;
            }

            matrix.objectLayers = layers;
            matrix.collisionMatrix = grid;
            EditorUtility.SetDirty(config);
            return (uint)n;
        }

        /// <summary>Adds an object layer for every named Unity layer other than Default that has none. Returns how many were added.</summary>
        public static int AddLayersForAllUnityLayers(JoltConfiguration config)
        {
            if (!config)
                return 0;

            int added = 0;
            for (int layer = 1; layer < 32; layer++)
            {
                string name = LayerMask.LayerToName(layer);
                if (string.IsNullOrEmpty(name) || Array.FindIndex(config.PhysicsLayers.objectLayers, l => l.Name == name) >= 0)
                    continue;

                if (GetOrAddLayer(config, layer, moving: true) == null)
                    break;

                added++;
            }

            AssetDatabase.SaveAssetIfDirty(config);
            return added;
        }

        // Whether the new layer for unityLayer, at index newIndex, collides with object layer `other`.
        private static bool CollidesWith(JoltConfiguration config, PhysicsLayerMatrix matrix, PhysicsObjectLayer[] layers,
            int unityLayer, int other, int newIndex, Func<int, int, bool> oldCollision)
        {
            if (other == newIndex)
                return !UnityEngine.Physics.GetIgnoreLayerCollision(unityLayer, unityLayer);

            // The configuration's default layers stand for Unity's Default layer.
            if (other == config.DefaultStaticLayer || other == config.DefaultMovingLayer)
                return !UnityEngine.Physics.GetIgnoreLayerCollision(unityLayer, UnityDefaultLayer);

            int otherUnity = LayerMask.NameToLayer(layers[other].Name);
            if (otherUnity >= 0)
                return !UnityEngine.Physics.GetIgnoreLayerCollision(unityLayer, otherUnity);

            // A Jolt-only layer such as Sensor or Debris behaves like a moving object on the Default layer would.
            return !UnityEngine.Physics.GetIgnoreLayerCollision(unityLayer, UnityDefaultLayer)
                   && oldCollision((int)config.DefaultMovingLayer, other);
        }

        private static byte BroadPhaseOf(JoltConfiguration config, uint layer)
        {
            PhysicsObjectLayer[] layers = config.PhysicsLayers.objectLayers;
            return layer < layers.Length ? layers[layer].BroadPhaseLayer : (byte)0;
        }
    }
}
