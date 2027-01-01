using Jolt.Physics.Characters;
using UnityEngine;

namespace Jolt.Physics.Examples.Characters
{
    /// <summary>
    /// A player script on a <see cref="PhysicsCharacterVirtual"/>, written the way Unity's CharacterController is used.
    /// It calls <c>Move</c> with its own gravity and jump, or <c>SimpleMove</c>, reads <c>isGrounded</c> and
    /// <c>collisionFlags</c>, pushes crates from <c>OnJoltControllerColliderHit</c> like Unity's manual example, and has a
    /// crouch that only stands up again when <c>CanResizeCapsule</c> says there is room.
    /// <para>The arrow keys move, Space jumps and C crouches. In automated runs, and until a key is pressed, it reads the
    /// same inputs from a <see cref="CharacterPathDriver"/> on the same GameObject.</para>
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Characters/Controller Style Character")]
    [RequireComponent(typeof(PhysicsCharacterVirtual))]
    public class ControllerStyleCharacter : MonoBehaviour
    {
        /// <summary>Walking speed in metres per second.</summary>
        public float speed = 4f;

        /// <summary>Jump height in metres. The jump speed is worked out from it and <see cref="gravity"/>.</summary>
        public float jumpHeight = 1.2f;

        /// <summary>
        /// Vertical acceleration this script applies itself when it uses Move, in m/s². Negative is down.
        /// </summary>
        public float gravity = -9.81f;

        /// <summary>
        /// Use SimpleMove, where the controller adds gravity, instead of Move with this script's own gravity.
        /// </summary>
        [Tooltip("Use SimpleMove, where the controller adds gravity, instead of Move with this script's own gravity.")]
        public bool useSimpleMove;

        /// <summary>Capsule height when standing, in metres.</summary>
        public float standHeight = 2f;

        /// <summary>Capsule height when crouching, in metres.</summary>
        public float crouchHeight = 1f;

        /// <summary>
        /// Speed in m/s given in OnJoltControllerColliderHit to dynamic bodies the character walks into.
        /// </summary>
        [Tooltip("Speed given in OnJoltControllerColliderHit to dynamic bodies the character walks into.")]
        public float pushPower = 2f;

        /// <summary>Capsule mesh that is resized to match the capsule when crouching.</summary>
        [Tooltip("Capsule mesh that is resized when crouching.")]
        public Transform visual;

        private PhysicsCharacterVirtual _controller;
        private CharacterPathDriver _path;
        private float _verticalSpeed;

        /// <summary>Every collision flag Move or SimpleMove has returned so far, combined.</summary>
        public JoltCollisionFlags FlagsSeen { get; private set; }

        /// <summary>How many OnJoltControllerColliderHit messages arrived.</summary>
        public int HitCount { get; private set; }

        /// <summary>How many times the character pushed a dynamic body.</summary>
        public int PushCount { get; private set; }

        /// <summary>Frames in which standing up was refused because the full capsule did not fit.</summary>
        public int StandUpRefused { get; private set; }

        /// <summary>True once the character has crouched.</summary>
        public bool HasCrouched { get; private set; }

        /// <summary>Highest horizontal speed reached, in metres per second.</summary>
        public float MaxHorizontalSpeed { get; private set; }

        private void Start()
        {
            _controller = GetComponent<PhysicsCharacterVirtual>();
            _path = GetComponent<CharacterPathDriver>();

            if (_path)
                _path.driveCharacter = false;
        }

        private void Update()
        {
            ReadInput(out Vector3 move, out bool jump, out bool crouch);
            UpdateCrouch(crouch);

            if (useSimpleMove)
            {
                if (jump)
                    _controller.Jump(Mathf.Sqrt(2f * jumpHeight * -gravity));

                _controller.SimpleMove(move * speed);
                Record(_controller.collisionFlags);
                return;
            }

            // Unity's CharacterController.Move example, with our own gravity and jumps only from the ground.
            if (_controller.isGrounded && _verticalSpeed < 0f)
                _verticalSpeed = 0f;

            if (jump && _controller.isGrounded)
                _verticalSpeed = Mathf.Sqrt(jumpHeight * -2f * gravity);

            _verticalSpeed += gravity * Time.deltaTime;

            JoltCollisionFlags flags = _controller.Move((move * speed + Vector3.up * _verticalSpeed) * Time.deltaTime);
            if ((flags & JoltCollisionFlags.Above) != 0 && _verticalSpeed > 0f)
                _verticalSpeed = 0f;

            Record(flags);
        }

        private void ReadInput(out Vector3 move, out bool jump, out bool crouch)
        {
            if (_path && _path.Autopilot)
            {
                move = _path.MoveInput;
                jump = _path.ConsumeJump();
                crouch = _path.CrouchInput;
                return;
            }

            move = Vector3.ClampMagnitude(new Vector3(ExampleInput.Axis(KeyCode.LeftArrow, KeyCode.RightArrow), 0f,
                ExampleInput.Axis(KeyCode.DownArrow, KeyCode.UpArrow)), 1f);

            jump = ExampleInput.GetKeyDown(KeyCode.Space);
            crouch = ExampleInput.GetKey(KeyCode.C);
        }

        private void UpdateCrouch(bool wantCrouch)
        {
            if (wantCrouch && _controller.height > crouchHeight)
            {
                // Shrinking always fits. The feet stay where they are.
                _controller.TryResizeCapsule(crouchHeight);
                HasCrouched = true;
            }
            else if (!wantCrouch && _controller.height < standHeight)
            {
                // Only stand up where the full capsule fits, so not under a low ceiling.
                if (!_controller.TryResizeCapsule(standHeight))
                    StandUpRefused++;
            }

            if (visual)
            {
                float r = _controller.radius;
                visual.localScale = new Vector3(2f * r, _controller.height * 0.5f, 2f * r);
                visual.localPosition = _controller.center;
            }
        }

        private void Record(JoltCollisionFlags flags)
        {
            FlagsSeen |= flags;
            Vector3 v = _controller.velocity;
            v.y = 0f;
            MaxHorizontalSpeed = Mathf.Max(MaxHorizontalSpeed, v.magnitude);
        }

        // Unity's "push rigidbodies" example, with OnJoltControllerColliderHit instead of OnControllerColliderHit.
        private void OnJoltControllerColliderHit(JoltControllerColliderHit hit)
        {
            HitCount++;

            if (hit.body is not RigidPhysicsBody body || body.MotionType != MotionType.Dynamic)
                return;

            // Do not push what we stand on.
            if (hit.moveDirection.y < -0.3f)
                return;

            Vector3 pushDir = new(hit.moveDirection.x, 0f, hit.moveDirection.z);
            body.velocity = pushDir * pushPower;
            PushCount++;
        }
    }
}
