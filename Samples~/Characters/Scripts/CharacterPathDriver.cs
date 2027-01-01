using System;
using System.Collections.Generic;
using Jolt.Physics.Characters;
using UnityEngine;

namespace Jolt.Physics.Examples.Characters
{
    /// <summary>One point of a <see cref="CharacterPathDriver"/> path.</summary>
    [Serializable]
    public struct CharacterWaypoint
    {
        /// <summary>World position to walk to. Only the horizontal part counts for arriving.</summary>
        [Tooltip("World position to walk to. Only the horizontal part counts for arriving.")]
        public Vector3 position;

        /// <summary>Jump when this point is reached.</summary>
        [Tooltip("Jump when this point is reached.")]
        public bool jump;

        /// <summary>Hold crouch while walking to this point.</summary>
        [Tooltip("Hold crouch while walking to this point.")]
        public bool crouch;

        /// <summary>Creates a waypoint at <paramref name="position"/>.</summary>
        public CharacterWaypoint(Vector3 position, bool jump = false, bool crouch = false)
        {
            this.position = position;
            this.jump = jump;
            this.crouch = crouch;
        }
    }

    /// <summary>
    /// Walks a character along a list of waypoints, so the example runs on its own and in the automated tests.
    /// With <see cref="driveCharacter"/> it moves a <see cref="PhysicsCharacter"/> with SimpleMove or a
    /// <see cref="PhysicsCharacterVirtual"/> through DesiredVelocity itself. Otherwise another script reads
    /// <see cref="MoveInput"/>, <see cref="CrouchInput"/> and <see cref="ConsumeJump"/> like it would read the keyboard.
    /// <para>With <see cref="playerControl"/>, pressing an arrow key hands the character to the player. The arrows move
    /// relative to the camera, Space jumps and C crouches. This never happens in automated runs.</para>
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Characters/Character Path Driver")]
    public class CharacterPathDriver : MonoBehaviour
    {
        /// <summary>The points to walk to, in order.</summary>
        public List<CharacterWaypoint> waypoints = new();

        /// <summary>Walking speed in metres per second.</summary>
        [Min(0f)] public float speed = 3f;

        /// <summary>Upward speed of a jump in metres per second.</summary>
        [Min(0f)] public float jumpSpeed = 5f;

        /// <summary>Horizontal distance in metres at which a waypoint counts as reached.</summary>
        [Tooltip("Horizontal distance in metres at which a waypoint counts as reached.")]
        [Min(0.01f)] public float arriveDistance = 0.35f;

        /// <summary>Start over at the first waypoint after the last one.</summary>
        [Tooltip("Start over at the first waypoint after the last one.")]
        public bool loop;

        /// <summary>Move the character from this script. When off, another script reads the inputs instead.</summary>
        [Tooltip("Move the character from this script. When off, another script reads the inputs.")]
        public bool driveCharacter = true;

        /// <summary>Let the arrow keys take the character over. Ignored in automated runs.</summary>
        [Tooltip("Arrow keys take the character over, except in automated runs.")]
        public bool playerControl;

        private int _index;
        private bool _manual;
        private bool _jumpPending;
        private bool _manualCrouch;
        private Vector3 _manualMove;
        private PhysicsCharacter _rigid;
        private PhysicsCharacterVirtual _virtual;

        /// <summary>True while the path drives the character and the player has not taken over.</summary>
        public bool Autopilot => !_manual;

        /// <summary>True once the last waypoint was reached. Never true with <see cref="loop"/>.</summary>
        public bool Finished => _index >= waypoints.Count;

        /// <summary>Index of the waypoint the character is walking to.</summary>
        public int WaypointIndex => _index;

        /// <summary>Horizontal direction to walk in this frame, of length 0 or 1.</summary>
        public Vector3 MoveInput
        {
            get
            {
                if (_manual)
                    return _manualMove;

                Advance();
                if (Finished)
                    return Vector3.zero;

                Vector3 d = waypoints[_index].position - transform.position;
                d.y = 0f;
                return d.sqrMagnitude > 1e-8f ? d.normalized : Vector3.zero;
            }
        }

        /// <summary>True while crouch is held.</summary>
        public bool CrouchInput
        {
            get
            {
                if (_manual)
                    return _manualCrouch;

                Advance();
                return !Finished && waypoints[_index].crouch;
            }
        }

        /// <summary>True once per jump request, made when a jump waypoint is reached or Space is pressed.</summary>
        public bool ConsumeJump()
        {
            Advance();
            bool jump = _jumpPending;
            _jumpPending = false;
            return jump;
        }

        private void Awake()
        {
            _rigid = GetComponent<PhysicsCharacter>();
            _virtual = GetComponent<PhysicsCharacterVirtual>();
        }

        private void Update()
        {
            if (!playerControl || ExampleScene.IsAutomatedRun)
                return;

            Vector2 keys = new(ExampleInput.Axis(KeyCode.LeftArrow, KeyCode.RightArrow), ExampleInput.Axis(KeyCode.DownArrow, KeyCode.UpArrow));
            if (!_manual && keys == Vector2.zero)
                return;

            _manual = true;
            Transform cam = Camera.main ? Camera.main.transform : null;
            Vector3 forward = cam ? Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized : Vector3.forward;
            Vector3 right = cam ? Vector3.ProjectOnPlane(cam.right, Vector3.up).normalized : Vector3.right;
            _manualMove = Vector3.ClampMagnitude(forward * keys.y + right * keys.x, 1f);
            _manualCrouch = ExampleInput.GetKey(KeyCode.C);

            if (ExampleInput.GetKeyDown(KeyCode.Space))
                _jumpPending = true;
        }

        private void FixedUpdate()
        {
            if (!driveCharacter)
                return;

            Vector3 velocity = MoveInput * speed;
            bool jump = ConsumeJump();

            if (_rigid && _rigid.HasCharacter)
            {
                if (jump)
                    _rigid.Jump(jumpSpeed);

                _rigid.SimpleMove(velocity);
            }
            else if (_virtual && _virtual.HasCharacter)
            {
                _virtual.DesiredVelocity = velocity;
                if (jump)
                    _virtual.Jump(jumpSpeed);
            }
        }

        private void Advance()
        {
            if (_manual)
                return;

            int guard = waypoints.Count + 1;
            while (_index < waypoints.Count && guard-- > 0)
            {
                Vector3 d = waypoints[_index].position - transform.position;
                d.y = 0f;

                if (d.magnitude > arriveDistance)
                    return;

                if (waypoints[_index].jump)
                    _jumpPending = true;

                _index++;
                if (loop && _index >= waypoints.Count)
                    _index = 0;
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Vector3 previous = transform.position;
            foreach (CharacterWaypoint w in waypoints)
            {
                Gizmos.DrawLine(previous, w.position);
                Gizmos.DrawWireSphere(w.position, 0.15f);
                previous = w.position;
            }
        }
    }
}
