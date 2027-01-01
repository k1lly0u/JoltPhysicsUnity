using System;
using Unity.Mathematics;
using UnityEngine;

namespace Jolt.Physics.Characters
{
    /// <summary>
    /// Which parts of a <see cref="PhysicsCharacterVirtual"/> collided during its last move. Same values as Unity's
    /// <c>CollisionFlags</c>, so <c>(int)flags</c> converts between the two.
    /// </summary>
    [Flags]
    public enum JoltCollisionFlags
    {
        /// <summary>Nothing was touched.</summary>
        None = 0,

        /// <summary>Something blocked the character from the side, such as a wall or a slope steeper than the slope limit.</summary>
        Sides = 1,

        /// <summary>Something touched the character from above, such as a ceiling.</summary>
        Above = 2,

        /// <summary>The character stood on walkable ground.</summary>
        Below = 4,
    }

    /// <summary>
    /// A contact between a virtual character and a body or another virtual character, in Unity types. Wraps Jolt's
    /// <c>CharacterContact</c>, which <see cref="Raw"/> returns.
    /// </summary>
    public readonly struct CharacterContactInfo
    {
        private readonly CharacterContact _raw;

        /// <summary>Wraps a Jolt contact so it can be read with Unity types.</summary>
        public CharacterContactInfo(in CharacterContact raw)
        {
            _raw = raw;
        }

        /// <summary>The Jolt contact as passed by the native callback.</summary>
        public CharacterContact Raw => _raw;

        /// <summary>The body that was hit. Invalid when <see cref="IsCharacter"/>.</summary>
        public BodyID BodyID => _raw.BodyB;

        /// <summary>The virtual character that was hit. Invalid for body contacts.</summary>
        public CharacterID CharacterID => _raw.CharacterIDB;

        /// <summary>The sub shape of the body or character that was hit.</summary>
        public SubShapeID SubShapeID => _raw.SubShapeIDB;

        /// <summary>True when the contact is with another virtual character.</summary>
        public bool IsCharacter => _raw.CharacterIDB.Id != CharacterRegistry.InvalidID;

        /// <summary>World-space contact point.</summary>
        public Vector3 Point => new Vector3((float)_raw.Position.x, (float)_raw.Position.y, (float)_raw.Position.z);

        /// <summary>Contact normal, pointing from the other object toward the character like ControllerColliderHit.normal.</summary>
        public Vector3 Normal => _raw.ContactNormal;

        /// <summary>Surface normal at the contact, flipped for back faces.</summary>
        public Vector3 SurfaceNormal => _raw.SurfaceNormal;

        /// <summary>Velocity of the other object at the contact point.</summary>
        public Vector3 PointVelocity => _raw.LinearVelocity;

        /// <summary>Distance to the contact. 0 or less is touching, more is a predictive contact.</summary>
        public float Distance => _raw.Distance;

        /// <summary>Fraction along the movement where the contact happened.</summary>
        public float Fraction => _raw.Fraction;

        /// <summary>Motion type of the other body. Jolt uses it to decide which contact wins when several compete.</summary>
        public MotionType MotionType => _raw.MotionTypeB;

        /// <summary>True when the other body is a sensor, which is Jolt's trigger.</summary>
        public bool IsSensor => _raw.IsSensorB;

        /// <summary>True when the character really collided with this contact. A predictive contact that never turned into a real one stays false.</summary>
        public bool HadCollision => _raw.HadCollision;

        /// <summary>True when the contact was ignored, either because the validate callback rejected it or because the other body is a sensor.</summary>
        public bool WasDiscarded => _raw.WasDiscarded;

        /// <summary>True when the velocity of the contact point is allowed to push the character, such as a moving platform.</summary>
        public bool CanPushCharacter => _raw.CanPushCharacter;

        /// <summary>True when the contact came from the back face of a triangle or shape.</summary>
        public bool IsBackFacing => _raw.IsBackFacingContact;

        /// <summary>User data of the other body or character.</summary>
        public ulong UserData => _raw.UserData;

        /// <summary>The other body's component. Null for characters and for bodies created without a component. Main thread.</summary>
        public PhysicsBody Body => IsCharacter ? null : PhysicsBody.FromBodyID(_raw.BodyB);

        /// <summary>The other character's component when <see cref="IsCharacter"/>. Main thread.</summary>
        public PhysicsCharacterVirtual OtherCharacter => IsCharacter ? CharacterRegistry.FindVirtual(_raw.CharacterIDB) : null;
    }

    /// <summary>
    /// Passed to <c>OnJoltControllerColliderHit</c> when a <see cref="PhysicsCharacterVirtual"/> hits something while
    /// moving, like Unity's <c>ControllerColliderHit</c>. The instance is reused, so copy what you need.
    /// </summary>
    public sealed class JoltControllerColliderHit
    {
        /// <summary>The character that hit something.</summary>
        public PhysicsCharacterVirtual controller { get; internal set; }

        /// <summary>The collider that was hit, as the leaf shape when it resolves, or the other character's shape component.</summary>
        public PhysicsShape collider { get; internal set; }

        /// <summary>The body that was hit. Null for a static collider without a body component and for a character.</summary>
        public PhysicsBody body { get; internal set; }

        /// <summary>The other virtual character, when one was hit.</summary>
        public PhysicsCharacterVirtual character { get; internal set; }

        /// <summary>The GameObject that was hit.</summary>
        public GameObject gameObject { get; internal set; }

        /// <summary>The transform that was hit.</summary>
        public Transform transform => gameObject ? gameObject.transform : null;

        /// <summary>World-space impact point.</summary>
        public Vector3 point { get; internal set; }

        /// <summary>Normal of the surface that was hit, pointing toward the character.</summary>
        public Vector3 normal { get; internal set; }

        /// <summary>Direction the character was moving in when it hit.</summary>
        public Vector3 moveDirection { get; internal set; }

        /// <summary>How far the character travelled until it hit.</summary>
        public float moveLength { get; internal set; }

        /// <summary>The Jolt ID of the body that was hit. Invalid when a character was hit.</summary>
        public BodyID bodyID { get; internal set; }

        /// <summary>The sub shape of the body or character that was hit, for finding the exact part of a compound or mesh.</summary>
        public SubShapeID subShapeID { get; internal set; }

        /// <summary>The full Jolt contact.</summary>
        public CharacterContactInfo contact { get; internal set; }
    }

    /// <summary>
    /// Implement on a script next to a <see cref="PhysicsCharacterVirtual"/> to be told about every hit during a move.
    /// This is Jolt's version of <c>OnControllerColliderHit</c>. A method <c>void OnJoltControllerColliderHit(JoltControllerColliderHit hit)</c>
    /// works too, without the interface.
    /// </summary>
    public interface IJoltControllerColliderHitHandler
    {
        /// <summary>Called on the main thread for each hit during the character's last move.</summary>
        void OnJoltControllerColliderHit(JoltControllerColliderHit hit);
    }

    /// <summary>One hit of <see cref="PhysicsCharacterVirtual.CheckCollision"/> or <see cref="PhysicsCharacter.CheckCollision"/>, in Unity types.</summary>
    public readonly struct CharacterCollisionHitInfo
    {
        private readonly CharacterCollisionHit _raw;

        /// <summary>Wraps a Jolt collision hit so it can be read with Unity types.</summary>
        public CharacterCollisionHitInfo(in CharacterCollisionHit raw)
        {
            _raw = raw;
        }

        /// <summary>The Jolt hit as returned by the native query.</summary>
        public CharacterCollisionHit Raw => _raw;

        /// <summary>World-space contact point on the other body or character.</summary>
        public Vector3 Point => new Vector3((float)_raw.ContactPosition.x, (float)_raw.ContactPosition.y, (float)_raw.ContactPosition.z);

        /// <summary>Penetration axis from the character into the other object, not normalized.</summary>
        public Vector3 PenetrationAxis => _raw.PenetrationAxis;

        /// <summary>Penetration depth. Positive while overlapping, negative when separated.</summary>
        public float PenetrationDepth => _raw.PenetrationDepth;

        /// <summary>The body that was hit. Invalid when <see cref="IsCharacter"/>.</summary>
        public BodyID BodyID => _raw.BodyB;

        /// <summary>The virtual character that was hit. Invalid for body hits.</summary>
        public CharacterID CharacterID => _raw.CharacterIDB;

        /// <summary>The sub shape of the body or character that was hit.</summary>
        public SubShapeID SubShapeID => _raw.SubShapeIDB;

        /// <summary>True when the body that was hit is a sensor, which is Jolt's trigger. Always false for characters.</summary>
        public bool IsSensor => _raw.IsSensorB;

        /// <summary>True when the hit is another virtual character.</summary>
        public bool IsCharacter => _raw.CharacterIDB.Id != CharacterRegistry.InvalidID;
    }

    /// <summary>Called inside Jolt's character update to accept or reject a contact, for example for one-way platforms.
    /// Do not change the physics world here.</summary>
    public delegate bool CharacterContactValidateCallback(PhysicsCharacterVirtual character, in CharacterContactInfo contact);

    /// <summary>Called inside Jolt's character update when a contact is added or persists, so the settings can be
    /// changed, for example to stop a crate from being pushed. Do not change the physics world here.</summary>
    public delegate void CharacterContactSettingsCallback(PhysicsCharacterVirtual character, in CharacterContactInfo contact, ref CharacterContactSettings settings);

    /// <summary>Called inside Jolt's character update to change the velocity of a body as the character sees it
    /// for conveyor belts. The body is locked, so read it but do not change the physics world.</summary>
    public delegate void CharacterAdjustBodyVelocityCallback(PhysicsCharacterVirtual character, BodyID body, ref Vector3 linearVelocity, ref Vector3 angularVelocity);

    /// <summary>Raised on the main thread after the character update for each contact Jolt added or kept.</summary>
    public delegate void CharacterContactEventHandler(PhysicsCharacterVirtual character, in CharacterContactInfo contact);

    /// <summary>Raised on the main thread after the character update for each contact Jolt removed. For body contacts
    /// <paramref name="body"/> is set. For character contacts <paramref name="otherCharacter"/> is set.</summary>
    public delegate void CharacterContactRemovedHandler(PhysicsCharacterVirtual character, BodyID body, CharacterID otherCharacter, SubShapeID subShape);
}
