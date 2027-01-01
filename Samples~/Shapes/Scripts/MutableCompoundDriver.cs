using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Jolt.Physics.Examples.Shapes
{
    /// <summary>
    /// Adds and removes parts of a <see cref="MutableCompoundPhysicsShape"/> while the body exists, through the native
    /// <see cref="MutableCompoundShape"/> API like Jolt's MutableCompoundShapeTest. It calls RemoveShape or AddShape, then
    /// AdjustCenterOfMass for a dynamic body and <c>BodyInterface.NotifyShapeChanged</c> so the body picks up the new
    /// bounds and mass. Authored child parts are hidden or shown with their shape. New parts are created in code.
    /// </summary>
    public class MutableCompoundDriver : MonoBehaviour
    {
        /// <summary>What a <see cref="TimedAction"/> does to the compound.</summary>
        public enum ActionKind
        {
            /// <summary>Removes the part of an authored child and hides the child.</summary>
            RemoveChild,

            /// <summary>Adds a removed authored child back and shows it again.</summary>
            AddChildBack,

            /// <summary>Creates a new box part in code.</summary>
            AddNewBox,
        }

        /// <summary>One change to the compound at a given physics step.</summary>
        [Serializable]
        public struct TimedAction
        {
            /// <summary>Physics step at which the action runs.</summary>
            [Tooltip("Physics step at which the action runs.")]
            public int step;

            /// <summary>What the action does.</summary>
            public ActionKind kind;

            /// <summary>For RemoveChild and AddChildBack, the child GameObject holding the part's shape.</summary>
            [Tooltip("For RemoveChild and AddChildBack, the child GameObject holding the part's shape.")]
            public GameObject child;

            /// <summary>For AddNewBox, the position in the compound's local space.</summary>
            [Tooltip("For AddNewBox, the position in the compound's local space.")]
            public Vector3 position;

            /// <summary>For AddNewBox, the full size of the box in metres.</summary>
            [Tooltip("For AddNewBox, the full size of the box.")]
            public Vector3 size;
        }

        /// <summary>The mutable compound to change.</summary>
        public MutableCompoundPhysicsShape compound;

        /// <summary>The body that uses the compound.</summary>
        public RigidPhysicsBody body;

        /// <summary>Tint of parts created in code.</summary>
        public Color newPartColor = new(0.95f, 0.75f, 0.3f);

        /// <summary>
        /// Bodies within this distance of the compound, in metres, are woken after a change, because a shape change
        /// does not wake what rests on it.
        /// </summary>
        [Tooltip("Bodies within this distance of the compound are woken after a change, because a shape change does not wake what rests on it.")]
        public float wakeRadius = 5f;

        /// <summary>The changes to make, each at its own step.</summary>
        public List<TimedAction> actions = new();

        // Mirrors the native sub-shape order. Each entry is an authored child or the visual of a part created in code.
        private readonly List<GameObject> _order = new();
        private int _step;

        private void Start()
        {
            // Same order the compound gathered its children in, which is the direct children carrying a shape.
            foreach (Transform child in compound.transform)
                if (PhysicsShape.GetOutermostShape(child.gameObject))
                    _order.Add(child.gameObject);
        }

        private void FixedUpdate()
        {
            if (!Jolt.IsInitialized || !body || !body.IsValid)
                return;

            _step++;
            foreach (TimedAction action in actions)
            {
                if (action.step == _step)
                    Run(action);
            }
        }

        private void Run(TimedAction action)
        {
            if (compound.GetOrCreateShape() is not MutableCompoundShape shape)
                return;

            float3 previousCom = shape.GetCenterOfMass();

            switch (action.kind)
            {
                case ActionKind.RemoveChild:
                {
                    int index = _order.IndexOf(action.child);
                    if (index < 0 || _order.Count <= 1)
                        return;

                    shape.RemoveShape((uint)index);
                    _order.RemoveAt(index);
                    action.child.SetActive(false);
                    break;
                }
                case ActionKind.AddChildBack:
                {
                    PhysicsShape part = action.child ? PhysicsShape.GetOutermostShape(action.child) : null;
                    if (!part || _order.Contains(action.child))
                        return;

                    Transform t = action.child.transform;
                    Shape inner = part.GetOrCreateShape();
                    Shape scaled = PhysicsShapeBuilder.ApplyScale(inner, t.localScale, part);
                    shape.AddShape(t.localPosition, t.localRotation, scaled, 0);

                    if (!ReferenceEquals(scaled, inner))
                        scaled.Dispose(); // The compound holds its own reference.

                    _order.Add(action.child);
                    action.child.SetActive(true);
                    break;
                }
                case ActionKind.AddNewBox:
                {
                    using (BoxShape box = BoxShape.Create(action.size * 0.5f, 0.02f))
                        shape.AddShape(action.position, quaternion.identity, box, 0); // The compound holds its own reference.

                    _order.Add(CreateVisual(action));
                    break;
                }
            }

            bool dynamic = body.MotionType == MotionType.Dynamic;
            if (dynamic)
                shape.AdjustCenterOfMass();

            Jolt.PhysicsSystem.BodyInterface.NotifyShapeChanged(body.BodyID, previousCom, dynamic, Activation.Activate);
            WakeNearby();
        }

        private void WakeNearby()
        {
            if (wakeRadius <= 0f)
                return;

            Vector3 center = compound.transform.position;
            foreach (RigidPhysicsBody other in FindObjectsByType<RigidPhysicsBody>(FindObjectsSortMode.None))
            {
                if (other != body && other.IsValid && (other.position - center).sqrMagnitude <= wakeRadius * wakeRadius)
                    other.WakeUp();
            }
        }

        private GameObject CreateVisual(TimedAction action)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = $"Added part {_order.Count}";

            if (go.TryGetComponent(out Collider unityCollider))
                DestroyImmediate(unityCollider);

            go.transform.SetParent(compound.transform, false);
            go.transform.localPosition = action.position;
            go.transform.localScale = action.size;
            go.AddComponent<ExampleTint>().color = newPartColor;
            go.GetComponent<ExampleTint>().Apply();
            return go;
        }
    }
}
