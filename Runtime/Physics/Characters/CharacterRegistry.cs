using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace Jolt.Physics.Characters
{
    /// <summary>
    /// Bookkeeping shared by all characters of the running world. It maps the BodyID of rigid character bodies and
    /// virtual inner bodies to their character. That map is copy-on-write, so Jolt worker threads running contact
    /// listeners can read it without locks. It also maps CharacterID to virtual character on the main thread, and
    /// owns one <see cref="CharacterVsCharacterCollisionSimple"/> that every virtual character with
    /// "Collide With Characters" joins, so virtual characters block each other.
    /// Cleared on <see cref="Jolt.OnShutdown"/>.
    /// </summary>
    internal static class CharacterRegistry
    {
        /// <summary>Jolt's invalid BodyID and CharacterID value.</summary>
        public const uint InvalidID = 0xffffffff;

        private static readonly object WriteLock = new();
        private static Dictionary<uint, PhysicsCharacterBase> _byBody = new();

        private static readonly Dictionary<uint, PhysicsCharacterVirtual> ByCharacterID = new();

        private static CharacterVsCharacterCollisionSimple _characterVsCharacter;
        private static int _characterVsCharacterGeneration;
        private static readonly HashSet<PhysicsCharacterVirtual> InCharacterVsCharacter = new();

        static CharacterRegistry()
        {
            Jolt.OnShutdown += Clear;
        }

        #region Body lookup (any thread)

        public static void RegisterBody(BodyID id, PhysicsCharacterBase character)
        {
            if (id.Id == InvalidID)
                return;

            lock (WriteLock)
            {
                Dictionary<uint, PhysicsCharacterBase> copy = new(_byBody) { [id.Id] = character };
                Volatile.Write(ref _byBody, copy);
            }
        }

        public static void UnregisterBody(BodyID id, PhysicsCharacterBase character)
        {
            if (id.Id == InvalidID)
                return;

            lock (WriteLock)
            {
                if (!_byBody.TryGetValue(id.Id, out PhysicsCharacterBase existing) || !ReferenceEquals(existing, character))
                    return;

                Dictionary<uint, PhysicsCharacterBase> copy = new(_byBody);
                copy.Remove(id.Id);
                Volatile.Write(ref _byBody, copy);
            }
        }

        public static bool TryGetByBody(BodyID id, out PhysicsCharacterBase character)
        {
            if (id.Id == InvalidID)
            {
                character = null;
                return false;
            }

            return Volatile.Read(ref _byBody).TryGetValue(id.Id, out character);
        }

        #endregion

        #region Virtual characters (main thread)

        public static void RegisterVirtual(CharacterID id, PhysicsCharacterVirtual character)
        {
            if (id.Id != InvalidID)
                ByCharacterID[id.Id] = character;
        }

        public static void UnregisterVirtual(CharacterID id, PhysicsCharacterVirtual character)
        {
            if (ByCharacterID.TryGetValue(id.Id, out PhysicsCharacterVirtual existing) && ReferenceEquals(existing, character))
                ByCharacterID.Remove(id.Id);
        }

        public static PhysicsCharacterVirtual FindVirtual(CharacterID id)
        {
            if (id.Id == InvalidID)
                return null;

            return ByCharacterID.TryGetValue(id.Id, out PhysicsCharacterVirtual character) ? character : null;
        }

        /// <summary>All registered virtual characters. Main thread only.</summary>
        public static Dictionary<uint, PhysicsCharacterVirtual>.ValueCollection VirtualCharacters => ByCharacterID.Values;

        #endregion

        #region Character vs character

        /// <summary>Adds the character to the shared character-vs-character collision and points the character at it.</summary>
        public static void JoinCharacterVsCharacter(PhysicsCharacterVirtual owner, CharacterVirtual character)
        {
            if (character == null || !Jolt.IsInitialized || InCharacterVsCharacter.Contains(owner))
                return;

            int generation = PhysicsWorld.CurrentGeneration;
            if (_characterVsCharacter == null || _characterVsCharacterGeneration != generation)
            {
                _characterVsCharacter?.Dispose();
                _characterVsCharacter = CharacterVsCharacterCollisionSimple.Create();
                _characterVsCharacterGeneration = generation;
                InCharacterVsCharacter.Clear();
            }

            _characterVsCharacter.Add(character);
            character.SetCharacterVsCharacterCollision(_characterVsCharacter);
            InCharacterVsCharacter.Add(owner);
        }

        /// <summary>Removes the character from the shared collision and clears its pointer to it.</summary>
        public static void LeaveCharacterVsCharacter(PhysicsCharacterVirtual owner, CharacterVirtual character)
        {
            if (!InCharacterVsCharacter.Remove(owner))
                return;

            if (character == null || _characterVsCharacter == null)
                return;

            _characterVsCharacter.Remove(character);
            character.SetCharacterVsCharacterCollision(null);
        }

        public static bool IsInCharacterVsCharacter(PhysicsCharacterVirtual owner) => InCharacterVsCharacter.Contains(owner);

        #endregion

        private static void Clear()
        {
            lock (WriteLock)
                Volatile.Write(ref _byBody, new Dictionary<uint, PhysicsCharacterBase>());

            ByCharacterID.Clear();
            InCharacterVsCharacter.Clear();

            // The characters still pointing at it belong to the world being destroyed and are never updated again.
            _characterVsCharacter?.Dispose();
            _characterVsCharacter = null;
            _characterVsCharacterGeneration = 0;
        }

        // Statics survive play sessions when domain reload is off.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            lock (WriteLock)
                Volatile.Write(ref _byBody, new Dictionary<uint, PhysicsCharacterBase>());
            ByCharacterID.Clear();
            InCharacterVsCharacter.Clear();
            _characterVsCharacter = null;
            _characterVsCharacterGeneration = 0;
        }
    }
}
