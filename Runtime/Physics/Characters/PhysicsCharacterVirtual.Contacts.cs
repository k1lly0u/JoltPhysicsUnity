using System;
using System.Collections.Generic;
using System.Reflection;
using Jolt.Physics.Configuration;
using Unity.Mathematics;
using UnityEngine;

namespace Jolt.Physics.Characters
{
    // Contact listener wiring and main-thread event delivery of PhysicsCharacterVirtual.
    //
    // Jolt calls the listener synchronously from inside the character update, which runs on the main thread. The
    // callbacks only record what happened and apply CharacterContactSettings, which has to happen right there.
    // Everything that runs user code on GameObjects is delivered after the update returns.
    public partial class PhysicsCharacterVirtual
    {
        #region Events

        /// <summary>A contact was added in the last update. Raised on the main thread after the update, once per Jolt contact, which is per sub shape.</summary>
        public event CharacterContactEventHandler ContactAdded;

        /// <summary>A contact persisted in the last update. Raised on the main thread after the update.</summary>
        public event CharacterContactEventHandler ContactPersisted;

        /// <summary>A contact was removed in the last update. Raised on the main thread after the update.</summary>
        public event CharacterContactRemovedHandler ContactRemoved;

        /// <summary>The character hit something while moving, like OnControllerColliderHit. Raised on the main thread after the update.
        /// Scripts on this GameObject can also implement <see cref="IJoltControllerColliderHitHandler"/> or a method
        /// <c>OnJoltControllerColliderHit(JoltControllerColliderHit)</c>.</summary>
        public event Action<JoltControllerColliderHit> ControllerColliderHit;

        /// <summary>
        /// Runs inside the Jolt update for every candidate contact. Return false to ignore it, for example for one-way
        /// platforms or pass-through objects. All handlers must accept a contact for it to count. Do not change the
        /// physics world here.
        /// </summary>
        public event CharacterContactValidateCallback ContactValidate
        {
            add { if (value != null) _validators.Add(value); }
            remove { _validators.Remove(value); }
        }

        /// <summary>
        /// Runs inside the Jolt update when a contact is added or persists, after the defaults <see cref="CanBePushed"/>
        /// and <see cref="CanPushBodies"/> were applied, to change Jolt's CharacterContactSettings per contact.
        /// </summary>
        public event CharacterContactSettingsCallback ContactSettings;

        /// <summary>Runs inside the Jolt update to change a body's velocity as the character sees it, for conveyor belts.</summary>
        public event CharacterAdjustBodyVelocityCallback AdjustBodyVelocity;

        /// <summary>
        /// The raw Jolt listener of this character, with all 11 CharacterContactListener callbacks including
        /// OnContactSolve. Handlers run inside the Jolt update with native pointers.
        /// </summary>
        public CharacterContactListenerEvents ContactListener => _listenerEvents;

        #endregion

        #region State

        private CharacterContactListenerEvents _listenerEvents;
        private CharacterContactListener _listener;
        private readonly List<CharacterContactValidateCallback> _validators = new();

        private enum PendingKind : byte { Added, Persisted, Removed }

        private struct PendingContact
        {
            public PendingKind Kind;
            public CharacterContact Contact;
            public BodyID Body;
            public CharacterID Character;
            public SubShapeID SubShape;
        }

        private readonly List<PendingContact> _pending = new();
        private JoltCollisionFlags _collectedFlags;
        private Vector3 _collectUp = Vector3.up;
        private float _collectCosSlope;
        private int _dispatchDepth;
        private int _collectStamp;

        // Enter, Stay and Exit per touched body or character. Jolt reports per sub shape.
        private sealed class Touch
        {
            public ulong Key;
            public int SubShapes;
            public int StayStamp;
            public bool IsTrigger;
            public GameObject OtherObject;
            public PhysicsBody OtherBody;
            public PhysicsShape OtherShape;
            public PhysicsCharacterVirtual OtherCharacter;
            public BodyID OtherBodyID;
            public Vector3 Point;
            public Vector3 Normal;
            public Vector3 RelativeVelocity;
            public float Distance;
        }

        private struct Resolved
        {
            public bool Done;
            public GameObject GameObject;
            public PhysicsBody Body;
            public PhysicsShape Shape;
            public PhysicsCharacterVirtual Character;
            public BodyID BodyID;
        }

        private readonly Dictionary<ulong, Touch> _touches = new();
        private readonly HashSet<(ulong, uint)> _touchSubShapes = new();
        private readonly List<Touch> _scratchTouches = new();
        private static readonly Stack<Touch> TouchPool = new();

        private sealed class HitReceiver
        {
            public MonoBehaviour Component;
            public Action<JoltControllerColliderHit> Call;
        }

        private JoltControllerColliderHit _hit;
        private readonly List<MonoBehaviour> _scannedComponents = new();
        private readonly List<MonoBehaviour> _scratchComponents = new();
        private readonly List<HitReceiver> _hitReceivers = new();
        private int _hitReceiverStamp = int.MinValue;
        private static readonly Dictionary<Type, MethodInfo> HitMethods = new();

        #endregion

        #region Listener

        private unsafe void CreateListener(CharacterVirtual character)
        {
            _listenerEvents = new CharacterContactListenerEvents();
            _listenerEvents.OnContactValidate += NativeContactValidate;
            _listenerEvents.OnContactAdded += NativeContactAdded;
            _listenerEvents.OnContactPersisted += NativeContactPersisted;
            _listenerEvents.OnContactRemoved += NativeContactRemoved;
            _listenerEvents.OnCharacterContactValidate += NativeCharacterContactValidate;
            _listenerEvents.OnCharacterContactAdded += NativeContactAdded;
            _listenerEvents.OnCharacterContactPersisted += NativeContactPersisted;
            _listenerEvents.OnCharacterContactRemoved += NativeCharacterContactRemoved;
            _listenerEvents.OnAdjustBodyVelocity += NativeAdjustBodyVelocity;

            // The events object owns the native listener. The wrapper only borrows it.
            _listener = new CharacterContactListener(_listenerEvents.Handle, ownsHandle: false);
            character.Listener = _listener;
        }

        private void DestroyListener(CharacterVirtual character)
        {
            if (character != null && !character.IsNull)
                character.Listener = null;

            _listener?.Dispose();
            _listenerEvents?.Dispose();
            _listener = null;
            _listenerEvents = null;
            _pending.Clear();
        }

        private unsafe bool NativeContactValidate(JPH_CharacterVirtual* self, CharacterContact* contact)
        {
            try
            {
                // Other characters are handled by character-vs-character collision, so their inner bodies would count twice.
                if (CharacterRegistry.IsInCharacterVsCharacter(this)
                    && CharacterRegistry.TryGetByBody(contact->BodyB, out PhysicsCharacterBase owner)
                    && owner is PhysicsCharacterVirtual other
                    && !ReferenceEquals(other, this)
                    && CharacterRegistry.IsInCharacterVsCharacter(other))
                    return false;

                return RunValidators(contact);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex, this);
                return true;
            }
        }

        private unsafe bool NativeCharacterContactValidate(JPH_CharacterVirtual* self, CharacterContact* contact)
        {
            try
            {
                PhysicsCharacterVirtual other = CharacterRegistry.FindVirtual(contact->CharacterIDB);
                if (other && !LayersCollide(EffectiveObjectLayer, other.EffectiveObjectLayer))
                    return false;

                return RunValidators(contact);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex, this);
                return true;
            }
        }

        private unsafe bool RunValidators(CharacterContact* contact)
        {
            if (_validators.Count == 0)
                return true;

            CharacterContactInfo info = new CharacterContactInfo(*contact);
            for (int i = 0; i < _validators.Count; i++)
                if (!_validators[i](this, info))
                    return false;
            return true;
        }

        private unsafe void NativeContactAdded(JPH_CharacterVirtual* self, CharacterContact* contact, CharacterContactSettings* settings)
            => RecordContact(PendingKind.Added, contact, settings);

        private unsafe void NativeContactPersisted(JPH_CharacterVirtual* self, CharacterContact* contact, CharacterContactSettings* settings)
            => RecordContact(PendingKind.Persisted, contact, settings);

        private unsafe void RecordContact(PendingKind kind, CharacterContact* contact, CharacterContactSettings* settings)
        {
            try
            {
                // Jolt starts from default settings for every call, so the defaults go in for Added and Persisted.
                settings->CanPushCharacter = canBePushed;
                settings->CanReceiveImpulses = canPushBodies;

                CharacterContactSettingsCallback hook = ContactSettings;
                if (hook != null)
                {
                    CharacterContactInfo info = new CharacterContactInfo(*contact);
                    CharacterContactSettings s = *settings;
                    hook(this, info, ref s);
                    *settings = s;
                }

                if (!contact->IsSensorB)
                    _collectedFlags |= Classify(contact->ContactNormal, contact->SurfaceNormal);

                _pending.Add(new PendingContact
                {
                    Kind = kind,
                    Contact = *contact,
                    Body = contact->BodyB,
                    Character = contact->CharacterIDB,
                    SubShape = contact->SubShapeIDB,
                });
            }
            catch (Exception ex)
            {
                Debug.LogException(ex, this);
            }
        }

        private unsafe void NativeContactRemoved(JPH_CharacterVirtual* self, BodyID body, SubShapeID subShape)
        {
            _pending.Add(new PendingContact
            {
                Kind = PendingKind.Removed,
                Body = body,
                Character = new CharacterID(CharacterRegistry.InvalidID),
                SubShape = subShape,
            });
        }

        private unsafe void NativeCharacterContactRemoved(JPH_CharacterVirtual* self, CharacterID other, SubShapeID subShape)
        {
            _pending.Add(new PendingContact
            {
                Kind = PendingKind.Removed,
                Body = new BodyID(CharacterRegistry.InvalidID),
                Character = other,
                SubShape = subShape,
            });
        }

        private unsafe void NativeAdjustBodyVelocity(JPH_CharacterVirtual* self, BodyID body, float3* linear, float3* angular)
        {
            CharacterAdjustBodyVelocityCallback hook = AdjustBodyVelocity;
            if (hook == null)
                return;

            try
            {
                Vector3 l = *linear;
                Vector3 a = *angular;
                hook(this, body, ref l, ref a);
                *linear = l;
                *angular = a;
            }
            catch (Exception ex)
            {
                Debug.LogException(ex, this);
            }
        }

        private JoltCollisionFlags Classify(float3 contactNormal, float3 surfaceNormal)
        {
            float up = math.dot(contactNormal, (float3)_collectUp);
            if (up > 0f && math.dot(surfaceNormal, (float3)_collectUp) >= _collectCosSlope - 1.0e-4f)
                return JoltCollisionFlags.Below;

            if (up < -0.05f)
                return JoltCollisionFlags.Above;

            return JoltCollisionFlags.Sides;
        }

        private static bool LayersCollide(uint a, uint b)
        {
            JoltConfiguration config = Jolt.IsInitialized ? Jolt.PhysicsWorld.Configuration : null;

            PhysicsLayerMatrix matrix = config ? config.PhysicsLayers : null;
            if (matrix?.collisionMatrix == null || !matrix.IsValidLayer(a) || !matrix.IsValidLayer(b))
                return true;

            int n = matrix.objectLayers.Length;
            return matrix.collisionMatrix.Length < n * n || matrix.GetCollision((int)a, (int)b);
        }

        #endregion

        #region Collection and dispatch

        private void BeginContactCollection()
        {
            _collectedFlags = JoltCollisionFlags.None;
            _collectUp = Up;
            _collectCosSlope = Mathf.Cos(maxSlopeAngle * Mathf.Deg2Rad);
            _collectStamp++;
        }

        private JoltCollisionFlags EndContactCollection() => _collectedFlags;

        private void DispatchContactEvents()
        {
            // A handler that moves the character again adds to the list, and the outer loop delivers those too.
            if (_dispatchDepth > 0 || _pending.Count == 0)
                return;

            _dispatchDepth++;
            try
            {
                for (int i = 0; i < _pending.Count; i++)
                {
                    if (!this)
                        break; // Destroyed by a handler.

                    PendingContact e = _pending[i];
                    try
                    {
                        DispatchOne(in e);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogException(ex, this);
                    }
                }
            }
            finally
            {
                _pending.Clear();
                _dispatchDepth--;
            }
        }

        private void DispatchOne(in PendingContact e)
        {
            if (e.Kind == PendingKind.Removed)
            {
                ContactRemoved?.Invoke(this, e.Body, e.Character, e.SubShape);
                RemoveTouch(TouchKey(e.Body, e.Character), e.SubShape);
                return;
            }

            CharacterContactInfo info = new CharacterContactInfo(e.Contact);
            if (e.Kind == PendingKind.Added)
                ContactAdded?.Invoke(this, info);
            else
                ContactPersisted?.Invoke(this, info);

            Resolved other = default;
            if (!info.IsSensor)
                SendControllerHit(in info, ref other);

            AddTouch(in info, ref other);
        }

        private void Resolve(in CharacterContactInfo info, ref Resolved r)
        {
            if (r.Done)
                return;

            r.Done = true;

            if (info.IsCharacter)
            {
                r.Character = CharacterRegistry.FindVirtual(info.CharacterID);
                r.BodyID = r.Character ? r.Character.InnerBodyID : new BodyID(CharacterRegistry.InvalidID);

                if (r.Character)
                {
                    r.GameObject = r.Character.gameObject;
                    r.Shape = r.Character.ShapeComponent;
                }

                return;
            }

            r.BodyID = info.BodyID;
            r.Shape = JoltContactDispatch.ResolveCollider(info.BodyID, info.SubShapeID, out r.Body);

            if (r.Shape)
                r.GameObject = r.Shape.gameObject;
            else if (r.Body)
                r.GameObject = r.Body.gameObject;
            else if (CharacterRegistry.TryGetByBody(info.BodyID, out PhysicsCharacterBase character) && character)
            {
                // A rigid PhysicsCharacter has a body but no PhysicsBody component.
                r.GameObject = character.gameObject;
                r.Shape = character.ShapeComponent;
            }
        }

        #endregion

        #region Enter, Stay and Exit

        private static ulong TouchKey(BodyID body, CharacterID character)
            => character.Id != CharacterRegistry.InvalidID ? (1UL << 32) | character.Id : body.Id;

        private void AddTouch(in CharacterContactInfo info, ref Resolved other)
        {
            // Triggers reach a character with an inner body through the body contact events, because Jolt reports
            // sensors to the character only once. So only characters without one report them here.
            if (info.IsSensor && HasInnerBody)
                return;

            ulong key = TouchKey(info.BodyID, info.CharacterID);
            bool newSubShape = _touchSubShapes.Add((key, info.SubShapeID.Value));

            Vector3 relativeVelocity = info.PointVelocity - LinearVelocity;
            if (!_touches.TryGetValue(key, out Touch touch))
            {
                Resolve(in info, ref other);
                touch = TouchPool.Count > 0 ? TouchPool.Pop() : new Touch();
                touch.Key = key;
                touch.SubShapes = 0;
                touch.IsTrigger = info.IsSensor;
                touch.OtherObject = other.GameObject;
                touch.OtherBody = other.Body;
                touch.OtherShape = other.Shape;
                touch.OtherCharacter = other.Character;
                touch.OtherBodyID = other.BodyID;
                touch.StayStamp = _collectStamp;
                _touches.Add(key, touch);

                if (newSubShape)
                    touch.SubShapes++;

                SetTouchData(touch, in info, relativeVelocity);
                SendTouch(touch, ContactPhase.Enter);
                return;
            }

            if (newSubShape)
                touch.SubShapes++;

            SetTouchData(touch, in info, relativeVelocity);

            // One Stay per update for the whole body, however many sub shapes touch it.
            if (touch.StayStamp != _collectStamp)
            {
                touch.StayStamp = _collectStamp;
                SendTouch(touch, ContactPhase.Stay);
            }
        }

        private static void SetTouchData(Touch touch, in CharacterContactInfo info, Vector3 relativeVelocity)
        {
            touch.Point = info.Point;
            touch.Normal = info.Normal;
            touch.Distance = info.Distance;
            touch.RelativeVelocity = relativeVelocity;
        }

        private void RemoveTouch(ulong key, SubShapeID subShape)
        {
            if (!_touchSubShapes.Remove((key, subShape.Value)) || !_touches.TryGetValue(key, out Touch touch))
                return;

            if (--touch.SubShapes > 0)
                return;

            _touches.Remove(key);
            SendTouch(touch, ContactPhase.Exit);
            ReleaseTouch(touch);
        }

        /// <summary>Sends Exit for everything the character touches, when it is disabled or destroyed.</summary>
        private void EndAllTouches()
        {
            if (_touches.Count == 0)
                return;

            _scratchTouches.AddRange(_touches.Values);
            _touches.Clear();
            _touchSubShapes.Clear();

            foreach (Touch touch in _scratchTouches)
            {
                try
                {
                    SendTouch(touch, ContactPhase.Exit);
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex, this);
                }
                ReleaseTouch(touch);
            }
            _scratchTouches.Clear();
        }

        private static void ReleaseTouch(Touch touch)
        {
            touch.OtherObject = null;
            touch.OtherBody = null;
            touch.OtherShape = null;
            touch.OtherCharacter = null;

            if (TouchPool.Count < 64)
                TouchPool.Push(touch);
        }

        private void SendTouch(Touch touch, ContactPhase phase)
        {
            PhysicsShape selfShape = ShapeComponent;
            JoltCollision collision = JoltContactDispatch.Rent();
            try
            {
                // This character's side, where the other object is what was hit.
                collision.Reset(touch.OtherObject, touch.OtherBody, touch.OtherShape, touch.OtherBodyID,
                    null, selfShape, InnerBodyID, touch.Normal, touch.RelativeVelocity, Vector3.zero, touch.IsTrigger);

                if (phase != ContactPhase.Exit)
                    collision.AddContact(touch.Point, touch.Normal, touch.Distance);

                JoltContactDispatch.Send(gameObject, phase, touch.IsTrigger, collision);

                // The hit object's side. Another virtual character reports its own side from its own update.
                if (touch.OtherCharacter || !touch.OtherObject)
                    return;

                collision.Reset(gameObject, null, selfShape, InnerBodyID,
                    touch.OtherBody, touch.OtherShape, touch.OtherBodyID, -touch.Normal, -touch.RelativeVelocity, Vector3.zero, touch.IsTrigger);

                if (phase != ContactPhase.Exit)
                    collision.AddContact(touch.Point, -touch.Normal, touch.Distance);

                if (touch.OtherBody || touch.OtherShape)
                    JoltContactDispatch.Send(touch.OtherBody, touch.OtherShape, phase, touch.IsTrigger, collision);
                else
                    JoltContactDispatch.Send(touch.OtherObject, phase, touch.IsTrigger, collision);
            }
            finally
            {
                JoltContactDispatch.Return(collision);
            }
        }

        #endregion

        #region Controller collider hit

        private void SendControllerHit(in CharacterContactInfo info, ref Resolved other)
        {
            RefreshHitReceivers();

            Action<JoltControllerColliderHit> handler = ControllerColliderHit;
            if (_hitReceivers.Count == 0 && handler == null)
                return;

            Resolve(in info, ref other);

            _hit ??= new JoltControllerColliderHit();
            _hit.controller = this;
            _hit.character = other.Character;
            _hit.body = other.Body;
            _hit.collider = other.Shape;
            _hit.gameObject = other.GameObject;
            _hit.point = info.Point;
            _hit.normal = info.Normal;
            float length = _lastMotion.magnitude;
            _hit.moveDirection = length > 1.0e-6f ? _lastMotion / length : Vector3.zero;
            _hit.moveLength = length * Mathf.Clamp01(info.Fraction);
            _hit.bodyID = info.BodyID;
            _hit.subShapeID = info.SubShapeID;
            _hit.contact = info;

            for (int i = 0; i < _hitReceivers.Count; i++)
            {
                HitReceiver receiver = _hitReceivers[i];
                if (!receiver.Component)
                    continue;

                try
                {
                    receiver.Call(_hit);
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex, receiver.Component);
                }
            }

            if (handler == null)
                return;

            try
            {
                handler(_hit);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex, this);
            }
        }

        // Rescans the GameObject's scripts once per update and rebuilds the receivers only when they changed.
        private void RefreshHitReceivers()
        {
            if (_hitReceiverStamp == _collectStamp)
                return;

            _hitReceiverStamp = _collectStamp;

            GetComponents(_scratchComponents);
            bool same = _scratchComponents.Count == _scannedComponents.Count;
            for (int i = 0; same && i < _scratchComponents.Count; i++)
                same = ReferenceEquals(_scratchComponents[i], _scannedComponents[i]);

            if (!same)
            {
                _scannedComponents.Clear();
                _scannedComponents.AddRange(_scratchComponents);
                _hitReceivers.Clear();

                foreach (MonoBehaviour component in _scannedComponents)
                {
                    if (!component)
                        continue;

                    Action<JoltControllerColliderHit> call = null;
                    if (component is IJoltControllerColliderHitHandler handler)
                    {
                        call = handler.OnJoltControllerColliderHit;
                    }
                    else
                    {
                        MethodInfo method = FindHitMethod(component.GetType());
                        if (method != null)
                            call = (Action<JoltControllerColliderHit>)Delegate.CreateDelegate(typeof(Action<JoltControllerColliderHit>), component, method);
                    }

                    if (call != null)
                        _hitReceivers.Add(new HitReceiver { Component = component, Call = call });
                }
            }

            _scratchComponents.Clear();
        }

        private static MethodInfo FindHitMethod(Type type)
        {
            if (HitMethods.TryGetValue(type, out MethodInfo method))
                return method;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            Type[] parameters = { typeof(JoltControllerColliderHit) };
            method = null;
            for (Type t = type; t != null && t != typeof(MonoBehaviour); t = t.BaseType)
            {
                MethodInfo candidate = t.GetMethod("OnJoltControllerColliderHit", flags, null, parameters, null);
                if (candidate != null && candidate.ReturnType == typeof(void))
                {
                    method = candidate;
                    break;
                }
            }

            HitMethods[type] = method;
            return method;
        }

        #endregion
    }
}
