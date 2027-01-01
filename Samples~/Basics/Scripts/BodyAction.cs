using UnityEngine;

namespace Jolt.Physics.Examples.Basics
{
    /// <summary>What a <see cref="BodyAction"/> does.</summary>
    public enum BodyActionKind
    {
        /// <summary>Calls <c>body.AddForce(vector, forceMode)</c>.</summary>
        AddForce,
        /// <summary>Calls <c>body.AddForceAtPosition(vector, body.position + point, forceMode)</c>, where point is an offset from the body.</summary>
        AddForceAtPosition,
        /// <summary>Calls <c>body.AddTorque(vector, forceMode)</c>.</summary>
        AddTorque,
        /// <summary>Sets <c>body.velocity = vector</c>.</summary>
        SetVelocity,
        /// <summary>Sets <c>body.angularVelocity = vector</c>.</summary>
        SetAngularVelocity,
        /// <summary>Sets <c>body.isKinematic = flag</c>.</summary>
        SetKinematic,
        /// <summary>Sets <c>body.MotionType = motionType</c>. This also works from Static to Dynamic.</summary>
        SetMotionType,
        /// <summary>Sets <c>body.mass = value</c>.</summary>
        SetMass,
        /// <summary>Sets <c>body.centerOfMass = vector</c> in local space.</summary>
        SetCenterOfMass,
        /// <summary>Sets <c>body.constraints = constraints</c>. The RigidbodyConstraints map to Jolt's allowed DOFs.</summary>
        SetConstraints,
        /// <summary>Sets <c>body.useGravity = flag</c>.</summary>
        SetUseGravity,
        /// <summary>Sets <c>body.GravityFactor = value</c>.</summary>
        SetGravityFactor,
        /// <summary>Sets <c>body.ObjectLayerIndex</c> to the object layer named <see cref="BodyAction.layerName"/>.</summary>
        SetObjectLayer,
        /// <summary>Calls the native <c>Jolt.PhysicsSystem.BodyInterface.SetMotionQuality(body.BodyID, motionQuality)</c>.</summary>
        SetMotionQuality,
        /// <summary>Calls <c>target.SetActive(flag)</c>. Switching a child shape on or off rebuilds the body's compound.</summary>
        SetTargetActive,
        /// <summary>Calls <c>body.WakeUp()</c>.</summary>
        WakeUp,
    }

    /// <summary>
    /// Does one thing to a rigid body before physics step <see cref="atStep"/> + 1, using the Rigidbody-style API of
    /// <see cref="RigidPhysicsBody"/>. Each case of <see cref="Apply"/> is the one line a game script would write.
    /// Add several to one GameObject for a sequence.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Basics/Body Action")]
    public class BodyAction : StepBehaviour
    {
        /// <summary>The body to act on. When empty, the RigidPhysicsBody on this GameObject is used.</summary>
        [Tooltip("Body to act on. When empty, the RigidPhysicsBody on this GameObject is used.")]
        public RigidPhysicsBody body;

        /// <summary>Acts once this many physics steps have completed. 0 acts before the first step.</summary>
        [Tooltip("Act once this many physics steps have completed. 0 acts before the first step.")]
        [Min(0)] public int atStep;

        /// <summary>What to do to the body.</summary>
        public BodyActionKind action;

        /// <summary>The force, torque, velocity or local center of mass, depending on <see cref="action"/>.</summary>
        [Header("Arguments (used by some actions)")]
        public Vector3 vector;

        /// <summary>For AddForceAtPosition, where the force is applied as an offset from the body position.</summary>
        public Vector3 point;

        /// <summary>
        /// How AddForce, AddForceAtPosition and AddTorque apply <see cref="vector"/>. Default Impulse.
        /// </summary>
        public ForceMode forceMode = ForceMode.Impulse;

        /// <summary>The new mass in kg for SetMass, or the gravity factor for SetGravityFactor.</summary>
        public float value;

        /// <summary>The on or off value for SetKinematic, SetUseGravity and SetTargetActive.</summary>
        public bool flag;

        /// <summary>The motion type SetMotionType switches to.</summary>
        public MotionType motionType = MotionType.Dynamic;

        /// <summary>The motion quality SetMotionQuality switches to.</summary>
        public MotionQuality motionQuality = MotionQuality.LinearCast;

        /// <summary>The axes SetConstraints locks, like Rigidbody.constraints.</summary>
        public RigidbodyConstraints constraints;

        /// <summary>
        /// Name of the object layer SetObjectLayer moves the body to, as listed in the Jolt configuration.
        /// </summary>
        public string layerName = "Debris";

        /// <summary>The GameObject SetTargetActive switches on or off.</summary>
        public GameObject target;

        /// <summary>True once the action ran.</summary>
        public bool Done { get; private set; }

        private void Awake()
        {
            if (!body)
                body = GetComponent<RigidPhysicsBody>();
        }

        protected override void OnStep(int completedSteps)
        {
            if (Done || completedSteps < atStep)
                return;

            Done = true;
            Apply();
        }

        /// <summary>Runs the action now.</summary>
        public void Apply()
        {
            switch (action)
            {
                case BodyActionKind.AddForce:           body.AddForce(vector, forceMode); break;
                case BodyActionKind.AddForceAtPosition: body.AddForceAtPosition(vector, body.position + point, forceMode); break;
                case BodyActionKind.AddTorque:          body.AddTorque(vector, forceMode); break;
                case BodyActionKind.SetVelocity:        body.velocity = vector; break;
                case BodyActionKind.SetAngularVelocity: body.angularVelocity = vector; break;
                case BodyActionKind.SetKinematic:       body.isKinematic = flag; break;
                case BodyActionKind.SetMotionType:      body.MotionType = motionType; break;
                case BodyActionKind.SetMass:            body.mass = value; break;
                case BodyActionKind.SetCenterOfMass:    body.centerOfMass = vector; break;
                case BodyActionKind.SetConstraints:     body.constraints = constraints; break;
                case BodyActionKind.SetUseGravity:      body.useGravity = flag; break;
                case BodyActionKind.SetGravityFactor:   body.GravityFactor = value; break;
                case BodyActionKind.SetObjectLayer:     SetLayer(layerName); break;
                case BodyActionKind.SetMotionQuality:   Jolt.PhysicsSystem.BodyInterface.SetMotionQuality(body.BodyID, motionQuality); break;
                case BodyActionKind.SetTargetActive:    target.SetActive(flag); break;
                case BodyActionKind.WakeUp:             body.WakeUp(); break;
            }
        }

        // Object layers are defined in the Jolt configuration and are looked up by name.
        private void SetLayer(string layer)
        {
            PhysicsLayerMatrix layers = Jolt.Configuration ? Jolt.Configuration.PhysicsLayers : null;
            if (layers?.objectLayers != null)
            {
                for (int i = 0; i < layers.objectLayers.Length; i++)
                {
                    if (layers.objectLayers[i].Name == layer)
                    {
                        body.ObjectLayerIndex = (uint)i;
                        return;
                    }
                }
            }

            Debug.LogWarning($"[Jolt Example] No object layer named '{layer}' in the Jolt configuration.", this);
        }
    }
}
