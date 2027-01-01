using Jolt.Physics.Characters;
using UnityEngine;

namespace Jolt.Physics.Examples.Characters
{
    /// <summary>
    /// Walks a <see cref="PhysicsCharacterVirtual"/> around a planet, following Jolt's CharacterPlanetTest. Every fixed
    /// step the character's up direction is set to point away from the planet center and the character is turned to
    /// match. Gravity toward the center is added to its velocity and the character is updated by hand with
    /// <c>UpdateCharacter</c>, because the automatic update is off.
    /// <para>It walks forward on its own until an arrow key takes over. Up and Down walk, Left and Right turn, and Space
    /// jumps.</para>
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Characters/Planet Character")]
    [RequireComponent(typeof(PhysicsCharacterVirtual))]
    public class PlanetCharacter : MonoBehaviour
    {
        /// <summary>The planet. Up points away from its position.</summary>
        public Transform planet;

        /// <summary>Acceleration toward the planet center in m/s².</summary>
        [Min(0f)] public float gravity = 9.81f;

        /// <summary>Walking speed in metres per second.</summary>
        [Min(0f)] public float speed = 4f;

        /// <summary>Upward speed of a jump in metres per second.</summary>
        [Min(0f)] public float jumpSpeed = 5f;

        /// <summary>Turning speed in degrees per second.</summary>
        [Min(0f)] public float turnSpeed = 90f;

        /// <summary>
        /// Walking direction. It starts as the initial direction and is kept flat on the ground as the character walks
        /// and turns.
        /// </summary>
        [Tooltip("Initial walking direction, projected onto the ground.")]
        public Vector3 heading = Vector3.right;

        private PhysicsCharacterVirtual _character;
        private bool _manual;
        private float _forward = 1f;
        private float _turn;
        private bool _jump;

        private void Start()
        {
            _character = GetComponent<PhysicsCharacterVirtual>();
            _character.AutoUpdate = false;
        }

        private void Update()
        {
            if (ExampleScene.IsAutomatedRun)
                return;

            float forward = ExampleInput.Axis(KeyCode.DownArrow, KeyCode.UpArrow);
            float turn = ExampleInput.Axis(KeyCode.LeftArrow, KeyCode.RightArrow);
            if (forward != 0f || turn != 0f)
                _manual = true;

            if (_manual)
            {
                _forward = forward;
                _turn = turn;
            }

            if (ExampleInput.GetKeyDown(KeyCode.Space))
                _jump = true;
        }

        private void FixedUpdate()
        {
            if (!_character || !_character.HasCharacter || !planet)
                return;

            float dt = Time.fixedDeltaTime;

            // Up points away from the planet. Turn the character and its walking direction along with it.
            Vector3 oldUp = _character.Up;
            Vector3 up = (_character.Position - planet.position).normalized;
            Quaternion delta = Quaternion.FromToRotation(oldUp, up);
            _character.Up = up;
            _character.Rotation = (delta * _character.Rotation).normalized;

            heading = Quaternion.AngleAxis(_turn * turnSpeed * dt, up) * (delta * heading);
            heading = Vector3.ProjectOnPlane(heading, up).normalized;

            // Velocity as in Jolt's sample. Keep the ground's velocity on the ground, otherwise the vertical part.
            Vector3 current = _character.LinearVelocity;
            Vector3 vertical = Vector3.Dot(current, up) * up;
            Vector3 ground = _character.GroundVelocity;
            Vector3 v;

            if (_character.GroundState == GroundState.OnGround && Vector3.Dot(vertical - ground, up) < 0.1f)
            {
                v = ground;
                if (_jump)
                    v += up * jumpSpeed;
            }
            else
            {
                v = vertical;
            }

            _jump = false;

            v += -up * (gravity * dt);
            v += heading * (speed * _forward);

            _character.LinearVelocity = v;
            _character.UpdateCharacter(dt);
        }
    }
}
