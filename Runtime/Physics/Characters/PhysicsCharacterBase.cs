using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

#if JOLT_DOUBLE_PRECISION
using JoltRVec3 = Unity.Mathematics.double4;
#else
using JoltRVec3 = Unity.Mathematics.float4;
#endif

namespace Jolt.Physics.Characters
{
    /// <summary>
    /// Common <see cref="MonoBehaviour"/> base for both the rigid body <see cref="PhysicsCharacter"/> and
    /// <see cref="PhysicsCharacterVirtual"/>. Wraps a Jolt <see cref="CharacterBase"/> and handles the shared parts,
    /// which are the up direction, slope limit, supporting volume and the collision shape.
    ///
    /// <para>The shape is the assigned <see cref="PhysicsShape"/>, else a <see cref="PhysicsShape"/> on this GameObject,
    /// else a built-in capsule made from <see cref="height"/> and <see cref="radius"/> like Unity's CharacterController.</para>
    /// https://jrouwe.github.io/JoltPhysics/class_character_base.html
    /// </summary>
    [DefaultExecutionOrder(50)]
    [JoltDocs("class_character_base.html")]
    [JoltSource("Physics/Character/CharacterBase.h")]
    [JoltWraps("CharacterBase")]
    public abstract class PhysicsCharacterBase : NativeBehaviour<CharacterBase>, IBodyTransformSync
    {
        /// <summary>
        /// Value Jolt uses to mean that the supporting volume extends infinitely below the character. A named constant
        /// so the serialized default does not read as a magic number.
        /// </summary>
        public const float InfiniteSupportingVolumeOffset = -1.0e10f;

        #region Shared Settings

        /// <summary>The collision shape. When empty the character uses a PhysicsShape on its own GameObject, or the built-in capsule when there is none.</summary>
        [SerializeField, Tooltip("Collision shape. Leave empty to use a PhysicsShape on this GameObject, or the built-in capsule made from Height and Radius when there is none.")]
        protected PhysicsShape physicsShape;

        /// <summary>Steepest slope in degrees the character can walk up, from 0 to 90. Defaults to 45. Read and change it through <see cref="slopeLimit"/>.</summary>
        [SerializeField, Range(0f, 90f), Tooltip("Slope Limit. The steepest slope in degrees the character can walk up. On steeper ground it slides. Same as CharacterController.slopeLimit.")]
        protected float maxSlopeAngle = 45f;

        /// <summary>Height of the built-in capsule in metres, both caps included. Defaults to 2. Read and change it through <see cref="height"/>.</summary>
        [SerializeField, Min(0f), Tooltip("Height of the built-in capsule in metres, both caps included, like CharacterController.height. Scaled by the Transform's Y scale.")]
        protected float capsuleHeight = 2f;

        /// <summary>Radius of the built-in capsule in metres. Defaults to 0.5. Read and change it through <see cref="radius"/>.</summary>
        [SerializeField, Min(0.001f), Tooltip("Radius of the built-in capsule in metres, like CharacterController.radius. Scaled by the larger of the Transform's X and Z scale.")]
        protected float capsuleRadius = 0.5f;

        /// <summary>World up direction of the character, which decides what counts as ground and what as a wall. Read and change it through <see cref="Up"/>.</summary>
        [SerializeField, Tooltip("World up direction of the character. It decides what counts as ground and what as a wall.")]
        protected Vector3 up = Vector3.up;

        /// <summary>Normal of the plane where the supporting volume starts, usually the up axis.</summary>
        [SerializeField, Tooltip("Plane normal that defines where the supporting volume starts, typically the up axis.")]
        protected Vector3 supportingVolumeNormal = Vector3.up;

        /// <summary>
        /// Offset of the supporting volume plane along <see cref="supportingVolumeNormal"/>. Contacts above the plane cannot
        /// support the character. The default, <see cref="InfiniteSupportingVolumeOffset"/>, lets every contact below count.
        /// </summary>
        [SerializeField, Tooltip("Distance offset of the supporting volume plane along the normal. Contacts above this plane cannot support the character. Default extends infinitely below the character.")]
        protected float supportingVolumeOffset = InfiniteSupportingVolumeOffset;

        /// <summary>When true, Jolt removes internal edges more carefully so the character slides smoothly across meshes built from separate pieces. Off by default because it costs more.</summary>
        [SerializeField, Tooltip("If true, the character uses enhanced internal-edge removal for smoother sliding across stitched mesh geometry.")]
        protected bool enhancedInternalEdgeRemoval;

        /// <summary>Whether the character's body is awake right after it is created.</summary>
        [SerializeField, Tooltip("Whether the character should be activated immediately after creation.")]
        protected Activation activationMode = Activation.Activate;

        /// <summary>A 64-bit value of your own that Jolt stores with the character and hands back in contacts.</summary>
        [SerializeField, Tooltip("User-defined 64-bit value carried by this character.")]
        protected ulong userData;

        /// <summary>
        /// How the Transform follows the character between physics steps. Defaults to Interpolate, so the character
        /// moves smoothly every frame like a CharacterController. Read and change it through <see cref="interpolation"/>.
        /// </summary>
        [SerializeField, Tooltip("With None the Transform is set after every physics step. With Interpolate the Transform is blended between the last two physics steps every frame, for smooth motion at any frame rate. " +
                                 "A virtual character moved by Move or SimpleMove from Update already moves every frame.")]
        protected BodyInterpolation interpolationMode = BodyInterpolation.Interpolate;

        #endregion

        // Scale wrappers and built-in capsules this component created. Jolt keeps its own references.
        private readonly List<Shape> _ownedShapes = new();

        #region Properties

        /// <summary>The native character. Throws an InvalidOperationException when it has not been created yet.</summary>
        protected CharacterBase CharacterOrThrow => NativeObject ?? throw new InvalidOperationException("Character has not been created yet.");

        /// <summary>BodyID associated with this character. Rigid characters return their own body. Virtual characters
        /// return the inner body's id if they have one, otherwise an invalid id.</summary>
        public BodyID BodyID { get; protected set; } = new BodyID(CharacterRegistry.InvalidID);

        /// <summary>True once the native character exists.</summary>
        public bool HasCharacter => IsValid;

        /// <summary>The underlying Jolt character, the shared base of Character and CharacterVirtual.</summary>
        public CharacterBase NativeCharacter => NativeObject;

        /// <summary>The PhysicsShape component the character uses, or null when it uses its built-in capsule.</summary>
        public PhysicsShape ShapeComponent
        {
            get
            {
                if (physicsShape)
                    return physicsShape;

                // The outermost shape, because GetComponent could return the inner shape of a decorator.
                PhysicsShape found = PhysicsShape.GetOutermostShape(gameObject);
                return found ? found : null;
            }
        }

        /// <summary>True when no PhysicsShape is used and the character builds its own capsule from <see cref="height"/> and <see cref="radius"/>.</summary>
        public bool UsesBuiltInCapsule => !ShapeComponent;

        /// <summary>
        /// Was the character standing on walkable ground after its last update? Same as CharacterController.isGrounded.
        /// Standing on a slope steeper than <see cref="slopeLimit"/> does not count, see <see cref="IsSupported"/>.
        /// </summary>
        // ReSharper disable once InconsistentNaming
        public bool isGrounded => IsValid && NativeObject.GetGroundState() == GroundState.OnGround;

        /// <summary>Steepest walkable slope in degrees, like CharacterController.slopeLimit. Can be changed at runtime.</summary>
        // ReSharper disable once InconsistentNaming
        public float slopeLimit
        {
            get => maxSlopeAngle;
            set
            {
                maxSlopeAngle = Mathf.Clamp(value, 0f, 90f);
                if (IsValid)
                    NativeObject.SetMaxSlopeAngle(maxSlopeAngle * Mathf.Deg2Rad);
            }
        }

        /// <summary>
        /// Built-in capsule height in metres, caps included, like CharacterController.height. Setting it at runtime
        /// switches the shape right away without checking for room. Use <c>CanResizeCapsule</c> or
        /// <c>TryResizeCapsule</c> to stand up only where there is space.
        /// </summary>
        // ReSharper disable once InconsistentNaming
        public float height
        {
            get => capsuleHeight;
            set => SetCapsuleSize(value, capsuleRadius);
        }

        /// <summary>Built-in capsule radius in metres, like CharacterController.radius.</summary>
        // ReSharper disable once InconsistentNaming
        public float radius
        {
            get => capsuleRadius;
            set => SetCapsuleSize(capsuleHeight, value);
        }

        /// <summary>
        /// Render interpolation, like Rigidbody.interpolation. With Interpolate, which is the default, the Transform is
        /// blended between the last two physics steps every frame and trails the simulation by up to one step.
        /// <c>Position</c> and <c>Rotation</c> read the simulated pose. Teleports and Transform moves from script jump
        /// there without blending. Can be changed at runtime.
        /// </summary>
        // ReSharper disable once InconsistentNaming
        public BodyInterpolation interpolation
        {
            get => interpolationMode;
            set
            {
                if (interpolationMode == value)
                    return;

                interpolationMode = value;
                if (IsValid)
                    OnInterpolationChanged();
            }
        }

        /// <summary>Up direction of the character. Can be changed at runtime.</summary>
        public Vector3 Up
        {
            get => IsValid ? (Vector3)NativeObject.Up : up;
            set
            {
                up = value.sqrMagnitude > 0f ? value.normalized : Vector3.up;
                if (IsValid)
                    NativeObject.Up = up;
            }
        }

        /// <summary>Normal of the ground the character touches after its last update, or zero when it is not touching anything.</summary>
        public Vector3 GroundNormal => IsValid ? (Vector3)NativeObject.GetGroundNormal() : Vector3.zero;

        /// <summary>Velocity of the ground the character stands on, such as a moving platform.</summary>
        public Vector3 GroundVelocity => IsValid ? (Vector3)NativeObject.GetGroundVelocity() : Vector3.zero;

        /// <summary>World-space point where the character touches the ground after its last update, or zero before the character exists.</summary>
        public Vector3 GroundPosition
        {
            get
            {
                if (!IsValid)
                    return Vector3.zero;

                JoltRVec3 p = NativeObject.GetGroundPosition();
                return new Vector3((float)p.x, (float)p.y, (float)p.z);
            }
        }

        /// <summary>
        /// Ground state after the last update. OnGround is walkable ground, OnSteepGround is a slope steeper than
        /// <see cref="slopeLimit"/>, NotSupported touches something that cannot hold the character, and InAir touches nothing.
        /// </summary>
        public GroundState GroundState => IsValid ? NativeObject.GetGroundState() : GroundState.InAir;

        /// <summary>True when standing on any ground, walkable or too steep.</summary>
        public bool IsSupported => IsValid && NativeObject.IsSupported();

        /// <summary>The Jolt ID of the body the character stands on. Invalid when the character is in the air.</summary>
        public BodyID GroundBodyID => IsValid ? NativeObject.GetGroundBodyID() : new BodyID(CharacterRegistry.InvalidID);

        /// <summary>The sub shape of the ground body the character stands on, for finding the exact part of a compound or mesh.</summary>
        public SubShapeID GroundSubShapeID => IsValid ? NativeObject.GetGroundSubShapeID() : default;

        /// <summary>The body component the character stands on, or null. Main thread.</summary>
        public PhysicsBody GroundBody => IsValid ? PhysicsBody.FromBodyID(NativeObject.GetGroundBodyID()) : null;

        /// <summary>User data of the body the character stands on.</summary>
        public ulong GroundUserData => IsValid ? NativeObject.GetGroundUserData() : 0;

        /// <summary>Jolt material of the ground. The reference is borrowed.</summary>
        public PhysicsMaterial GroundMaterial => IsValid ? NativeObject.GetGroundMaterial() : null;

        /// <summary>True when <paramref name="normal"/> is steeper than the slope limit.</summary>
        public bool IsSlopeTooSteep(Vector3 normal) => IsValid ? NativeObject.IsSlopeTooSteep(normal) : Vector3.Angle(normal, up) > maxSlopeAngle;

        #endregion

        #region Lookup

        /// <summary>
        /// Finds the character that owns a Jolt body, which is a rigid character's body or a virtual character's inner
        /// body. Safe to call from any thread, including contact listeners.
        /// </summary>
        public static bool TryGetFromBodyID(BodyID id, out PhysicsCharacterBase character)
            => CharacterRegistry.TryGetByBody(id, out character);

        #endregion

        #region Shapes

        /// <summary>
        /// Resolves the native collision shape. That is the shape component with this GameObject's scale applied, or a
        /// built-in capsule.
        /// </summary>
        protected Shape ResolveShape()
        {
            PhysicsShape component = ShapeComponent;
            if (!component)
                return CreateCapsule(capsuleHeight, capsuleRadius, 1f);

            Shape shape = component.GetOrCreateShape()
                ?? throw new InvalidOperationException($"PhysicsShape on '{name}' could not create its native shape (is Jolt initialized?).");

            return Own(PhysicsShapeBuilder.ApplyScale(shape, transform.lossyScale, this), shape);
        }

        /// <summary>Capsule centred on its origin, or a sphere when too short, with Unity's CharacterController scale rule.
        /// <paramref name="fraction"/> shrinks it for inner bodies.</summary>
        protected Shape CreateCapsule(float capsuleHeight, float capsuleRadius, float fraction)
        {
            GetScaledCapsule(capsuleHeight, capsuleRadius, out float h, out float r);
            r *= fraction;
            h *= fraction;

            float halfCylinder = 0.5f * h - r;
            Shape shape;
            string error;

            if (halfCylinder > 1.0e-4f)
            {
                using CapsuleShapeSettings settings = CapsuleShapeSettings.Create(halfCylinder, r);
                shape = settings.CreateShape(out error);
            }
            else
            {
                using SphereShapeSettings settings = SphereShapeSettings.Create(r);
                shape = settings.CreateShape(out error);
            }

            if (shape == null || !string.IsNullOrEmpty(error))
            {
                shape?.Dispose();
                throw new InvalidOperationException($"Character '{name}' could not build its capsule: {error}");
            }

            _ownedShapes.Add(shape);
            return shape;
        }

        /// <summary>Capsule size after the Transform's scale. Height scales by |y| and radius by max(|x|, |z|).</summary>
        public void GetScaledCapsule(float capsuleHeight, float capsuleRadius, out float scaledHeight, out float scaledRadius)
        {
            Vector3 s = transform.lossyScale;
            scaledRadius = Mathf.Max(1.0e-3f, capsuleRadius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z)));
            scaledHeight = Mathf.Max(2f * scaledRadius, capsuleHeight * Mathf.Abs(s.y));
        }

        /// <summary>Remembers a shape this component created so it is released with the character.</summary>
        protected Shape Own(Shape shape, Shape borrowed = null)
        {
            if (shape != null && !ReferenceEquals(shape, borrowed))
                _ownedShapes.Add(shape);

            return shape;
        }

        /// <summary>Releases the shapes this component created. Call after the native character is gone.</summary>
        protected void ReleaseOwnedShapes()
        {
            foreach (Shape shape in _ownedShapes)
                shape?.Dispose();
            _ownedShapes.Clear();
        }

        private void SetCapsuleSize(float newHeight, float newRadius)
        {
            newRadius = Mathf.Max(0.001f, newRadius);
            newHeight = Mathf.Max(0f, newHeight);

            if (Mathf.Approximately(newHeight, capsuleHeight) && Mathf.Approximately(newRadius, capsuleRadius))
                return;

            capsuleHeight = newHeight;
            capsuleRadius = newRadius;

            if (IsValid && UsesBuiltInCapsule)
                OnCapsuleChanged();
        }

        /// <summary>Called when <see cref="height"/> or <see cref="radius"/> changes at runtime with the built-in capsule.</summary>
        protected abstract void OnCapsuleChanged();

        /// <summary>Called when <see cref="interpolation"/> changes while the character exists.</summary>
        protected abstract void OnInterpolationChanged();

        #endregion

        #region Unity Lifecycle

#if UNITY_EDITOR
        /// <summary>
        /// Editor only. Clamps the slope limit and capsule size, replaces a zero up or supporting volume normal with
        /// Vector3.up, and pushes the slope limit and up direction to a running character. Overrides should call base.
        /// </summary>
        protected virtual void OnValidate()
        {
            maxSlopeAngle = Mathf.Clamp(maxSlopeAngle, 0f, 90f);
            capsuleRadius = Mathf.Max(0.001f, capsuleRadius);
            capsuleHeight = Mathf.Max(0f, capsuleHeight);

            if (up == Vector3.zero) up = Vector3.up;

            if (supportingVolumeNormal == Vector3.zero) supportingVolumeNormal = Vector3.up;

            if (Application.isPlaying && IsValid)
            {
                NativeObject.SetMaxSlopeAngle(maxSlopeAngle * Mathf.Deg2Rad);
                NativeObject.Up = up.normalized;
                OnInterpolationChanged();
            }
        }
#endif

        // This base class does not register with PhysicsTransformSync. PhysicsCharacter registers its own body with
        // it, interpolation included. PhysicsCharacterVirtual writes its Transform itself, after every update or
        // blended once per frame.

        #endregion
    }
}
