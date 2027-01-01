using UnityEngine;

namespace Jolt.Physics.Examples.Shapes
{
    /// <summary>
    /// Changes the scale of a body while it simulates, like Jolt's DynamicScaledShape test. Each <see cref="Mode"/> does
    /// it a different way.
    /// <list type="bullet">
    /// <item><see cref="Mode.TransformAndRebuild"/> is the Unity way. It sets <c>transform.localScale</c>, then calls
    /// <see cref="RigidPhysicsBody.RebuildShape"/>, which rebuilds the shape with the new scale and recomputes the mass.</item>
    /// <item><see cref="Mode.SetShape"/> is the Jolt way. It wraps the shape in a new <see cref="ScaledShape"/> and hands it
    /// to <c>BodyInterface.SetShape</c> with updateMass set. The Transform scale is set only for the mesh. The body has
    /// <see cref="RigidPhysicsBody.RebuildOnScaleChange"/> off so it keeps the shape it was given.</item>
    /// <item><see cref="Mode.TransformOnly"/> only sets <c>transform.localScale</c>, like with a Unity collider. The body
    /// notices the new scale before the next physics step and rebuilds its shape, because
    /// <see cref="RigidPhysicsBody.RebuildOnScaleChange"/> is on by default.</item>
    /// </list>
    /// Without a <see cref="body"/> it scales its own Transform only. A shape without a body is an implicit static collider
    /// and rebuilds itself before the next physics step, like a Unity collider without a Rigidbody.
    /// The scale moves from <see cref="from"/> to <see cref="to"/> between <see cref="startStep"/> and <see cref="endStep"/>.
    /// With <see cref="pingPong"/> it keeps pulsing after that, except under the test bench.
    /// </summary>
    public class DynamicScaler : MonoBehaviour
    {
        /// <summary>How the new scale reaches the body.</summary>
        public enum Mode
        {
            /// <summary>Sets transform.localScale, then calls RigidPhysicsBody.RebuildShape.</summary>
            TransformAndRebuild,

            /// <summary>Hands a new ScaledShape to BodyInterface.SetShape.</summary>
            SetShape,

            /// <summary>Only sets transform.localScale and lets the body notice it.</summary>
            TransformOnly,
        }

        /// <summary>The body to scale. When empty, this Transform is scaled on its own.</summary>
        public RigidPhysicsBody body;

        /// <summary>The shape that <see cref="Mode.SetShape"/> wraps in a ScaledShape.</summary>
        public PhysicsShape shape;

        /// <summary>How the new scale reaches the body.</summary>
        public Mode mode;

        /// <summary>Scale at <see cref="startStep"/>.</summary>
        public Vector3 from = Vector3.one;

        /// <summary>Scale at <see cref="endStep"/>.</summary>
        public Vector3 to = new(1f, 2.5f, 1f);

        /// <summary>Physics steps at which the scale starts and stops changing.</summary>
        public int startStep = 25, endStep = 150;

        /// <summary>
        /// Keep pulsing between the two scales after <see cref="endStep"/>. Ignored under the test bench.
        /// </summary>
        public bool pingPong;

        private int _step, _pulse;

        private void FixedUpdate()
        {
            if (!Jolt.IsInitialized || (body && !body.IsValid))
                return;

            _step++;
            if (_step < startStep)
                return;

            int span = Mathf.Max(1, endStep - startStep);
            float t;

            if (_step <= endStep)
            {
                t = (_step - startStep) / (float)span;
            }
            else if (pingPong && !ExampleScene.IsAutomatedRun)
            {
                // Keep pulsing for show. The test bench measures the single change only.
                _pulse++;
                t = Mathf.PingPong(_pulse / (float)span + 1f, 1f);
            }
            else
            {
                return;
            }

            Apply(Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t)));
        }

        private void Apply(Vector3 scale)
        {
            (body ? body.transform : transform).localScale = scale;

            if (mode == Mode.TransformOnly || !body)
                return;

            if (mode == Mode.TransformAndRebuild)
            {
                body.RebuildShape();
                body.WakeUp();
                return;
            }

            Shape inner = shape.GetOrCreateShape();
            using ScaledShape scaled = ScaledShape.Create(inner, scale);
            Jolt.PhysicsSystem.BodyInterface.SetShape(body.BodyID, scaled, true, Activation.Activate); // The body holds its own reference.
        }
    }
}
