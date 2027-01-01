using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>One particle of a soft body touching another body during the last physics step.</summary>
    public readonly struct SoftBodyContact
    {
        /// <summary>Creates a contact for a particle index, the body it touched, and the world-space point and normal.</summary>
        public SoftBodyContact(int particle, BodyID otherBody, Vector3 point, Vector3 normal)
        {
            Particle = particle;
            OtherBody = otherBody;
            Point = point;
            Normal = normal;
        }

        /// <summary>Particle index, as returned by <see cref="SoftPhysicsBody.GetParticleIndex"/>.</summary>
        public int Particle { get; }

        /// <summary>The body the particle touched.</summary>
        public BodyID OtherBody { get; }

        /// <summary>Contact point in world space.</summary>
        public Vector3 Point { get; }

        /// <summary>Contact normal in world space, pointing out of the other body's surface.</summary>
        public Vector3 Normal { get; }

        /// <summary>The component that owns <see cref="OtherBody"/>, or null.</summary>
        public PhysicsBody OtherComponent => PhysicsBody.FromBodyID(OtherBody);
    }

    public partial class SoftPhysicsBody : ISoftBodyContactHandler
    {
        /// <summary>
        /// Per-body contact filter. It runs on a Jolt worker thread while bodies are locked, so only read plain data
        /// and use no locking body API.
        /// </summary>
        public delegate SoftBodyValidateResult ContactValidateHandler(SoftPhysicsBody softBody, BodyID otherBody, ref SoftBodyContactSettings settings);

        #region Contact State

        private readonly object _contactLock = new();
        private List<SoftBodyContact> _pendingContacts = new();
        private List<SoftBodyContact> _contacts = new();
        private List<BodyID> _pendingSensors = new();
        private List<BodyID> _sensorContacts = new();
        private readonly HashSet<uint> _pendingTouched = new();
        private bool _gotContactCallback;

        private HashSet<uint> _touching = new();
        private HashSet<uint> _touchingNext = new();
        private readonly List<BodyID> _exited = new();
        private readonly List<BodyID> _entered = new();

        private bool _contactHandlerRegistered;
        private BodyID _registeredContactBody;

        #endregion

        #region Contact Events

        /// <summary>
        /// Called on a Jolt worker thread when this soft body's bounds start overlapping another body, after the
        /// Rigid Body Interaction settings were applied. Change the settings or return RejectContact.
        /// </summary>
        public event ContactValidateHandler ContactValidate;

        /// <summary>Called on the main thread after each physics step in which this soft body touched something or stopped touching.</summary>
        public event Action<SoftPhysicsBody> ContactsUpdated;

        /// <summary>Called on the main thread when a body starts touching this soft body.</summary>
        public event Action<SoftPhysicsBody, BodyID> BodyContactEnter;

        /// <summary>Called on the main thread when a body stops touching this soft body.</summary>
        public event Action<SoftPhysicsBody, BodyID> BodyContactExit;

        /// <summary>Particle contacts from the last physics step. Main thread only.</summary>
        public IReadOnlyList<SoftBodyContact> Contacts => _contacts;

        /// <summary>Sensor bodies this soft body overlapped in the last physics step. Main thread only.</summary>
        public IReadOnlyList<BodyID> SensorContacts => _sensorContacts;

        /// <summary>True if the body with <paramref name="other"/> touched this soft body in the last step.</summary>
        public bool IsTouching(BodyID other) => _touching.Contains(other.Id);

        #endregion

        #region Worker Thread Callbacks

        /// <summary>Applies the Rigid Body Interaction settings, then the user filter. Worker thread.</summary>
        internal SoftBodyValidateResult HandleContactValidate(BodyID otherBody, ref SoftBodyContactSettings settings)
        {
            settings.InvMassScale1 *= softBodyInverseMassScale;
            settings.InvMassScale2 *= otherBodyInverseMassScale;
            settings.InvInertiaScale2 *= otherBodyInverseInertiaScale;

            if (contactsAsSensor)
                settings.IsSensor = true;

            ContactValidateHandler handler = ContactValidate;
            return handler != null ? handler(this, otherBody, ref settings) : SoftBodyValidateResult.AcceptContact;
        }

        /// <summary>Copies the manifold into the pending buffers. Worker thread, once per soft body per step.</summary>
        internal unsafe void HandleContactAdded(JPH_SoftBodyManifold* manifold)
        {
            if (!reportContacts || manifold == null)
                return;

            // The soft body is only updated on this thread, so its transform is safe to read without locking.
            float4x4 com = ToFloat4x4(Jolt.PhysicsSystem.BodyInterfaceNoLock.GetCenterOfMassTransform(BodyID));
            float3x3 rotation = new float3x3(com);

            lock (_contactLock)
            {
                _pendingContacts.Clear();
                _pendingSensors.Clear();

                uint vertexCount = SoftBodyManifold.RawGetVertexCount(manifold);
                for (uint v = 0; v < vertexCount; v++)
                {
                    if (!SoftBodyManifold.RawHasContact(manifold, v))
                        continue;

                    BodyID other = SoftBodyManifold.RawGetContactBodyID(manifold, v);
                    float3 point = math.transform(com, SoftBodyManifold.RawGetLocalContactPoint(manifold, v));
                    float3 normal = math.mul(rotation, SoftBodyManifold.RawGetContactNormal(manifold, v));
                    _pendingContacts.Add(new SoftBodyContact((int)v, other, point, normal));
                    _pendingTouched.Add(other.Id);
                }

                uint sensorCount = SoftBodyManifold.RawGetNumSensorContacts(manifold);
                for (uint s = 0; s < sensorCount; s++)
                {
                    BodyID sensor = SoftBodyManifold.RawGetSensorContactBodyID(manifold, s);
                    _pendingSensors.Add(sensor);
                    _pendingTouched.Add(sensor.Id);
                }

                _gotContactCallback = true;
            }
        }

        #endregion

        #region Main Thread Dispatch

        SoftBodyValidateResult ISoftBodyContactHandler.OnSoftBodyContactValidate(BodyID softBody, BodyID otherBody, ref SoftBodyContactSettings settings)
            => HandleContactValidate(otherBody, ref settings);

        unsafe void ISoftBodyContactHandler.OnSoftBodyContactAdded(BodyID softBody, JPH_SoftBodyManifold* manifold)
            => HandleContactAdded(manifold);

        private void RegisterContactHandler()
        {
            if (_contactHandlerRegistered || !IsValid || !Jolt.IsInitialized)
                return;

            Jolt.PhysicsSystem.RegisterSoftBodyContactHandler(BodyID, this);
            _registeredContactBody = BodyID;
            _contactHandlerRegistered = true;
        }

        private void UnregisterContactHandler()
        {
            if (!_contactHandlerRegistered)
                return;

            if (Jolt.IsInitialized)
                Jolt.PhysicsSystem.UnregisterSoftBodyContactHandler(_registeredContactBody);

            _contactHandlerRegistered = false;

            // Whatever was touching stops touching.
            _contacts.Clear();
            _sensorContacts.Clear();

            if (_touching.Count > 0 && Jolt.IsInitialized)
            {
                _exited.Clear();
                foreach (uint id in _touching)
                    _exited.Add(new BodyID { Id = id });
                _touching.Clear();
                foreach (BodyID other in _exited)
                    SendCollisionMessage(other, ContactPhase.Exit);
            }
        }

        /// <summary>Publishes the contacts gathered during the step and raises the enter and exit events. Main thread.</summary>
        private void DispatchContacts()
        {
            bool hadContacts = _contacts.Count > 0 || _sensorContacts.Count > 0;

            // A sleeping soft body gets no callbacks but still touches what it touched, so keep the state and send no Exit.
            if (!_gotContactCallback && _touching.Count > 0 && !IsActive())
                return;

            lock (_contactLock)
            {
                if (_gotContactCallback)
                {
                    (_contacts, _pendingContacts) = (_pendingContacts, _contacts);
                    (_sensorContacts, _pendingSensors) = (_pendingSensors, _sensorContacts);
                }
                else
                {
                    _contacts.Clear();
                    _sensorContacts.Clear();
                }

                _touchingNext.Clear();
                foreach (uint id in _pendingTouched)
                    _touchingNext.Add(id);
                _pendingTouched.Clear();
                _gotContactCallback = false;
            }

            _entered.Clear();
            _exited.Clear();
            foreach (uint id in _touchingNext)
                if (!_touching.Contains(id))
                    _entered.Add(new BodyID { Id = id });
            foreach (uint id in _touching)
                if (!_touchingNext.Contains(id))
                    _exited.Add(new BodyID { Id = id });

            (_touching, _touchingNext) = (_touchingNext, _touching);

            for (int i = 0; i < _entered.Count; i++)
                BodyContactEnter?.Invoke(this, _entered[i]);
            for (int i = 0; i < _exited.Count; i++)
                BodyContactExit?.Invoke(this, _exited[i]);

            SendCollisionMessages();

            if (hadContacts || _contacts.Count > 0 || _sensorContacts.Count > 0)
                ContactsUpdated?.Invoke(this);
        }

        /// <summary>
        /// Sends the Unity-style collision and trigger messages, such as OnJoltCollisionEnter, Stay and Exit, to this
        /// soft body and the bodies it touches.
        /// </summary>
        private void SendCollisionMessages()
        {
            for (int i = 0; i < _exited.Count; i++)
                SendCollisionMessage(_exited[i], ContactPhase.Exit);
            foreach (uint id in _touching)
            {
                BodyID other = new BodyID { Id = id };
                SendCollisionMessage(other, _entered.Contains(other) ? ContactPhase.Enter : ContactPhase.Stay);
            }
        }

        private void SendCollisionMessage(BodyID other, ContactPhase phase)
        {
            PhysicsShape otherShape = JoltContactDispatch.ResolveCollider(other, default, out PhysicsBody otherBody);
            bool isTrigger = contactsAsSensor || _sensorContacts.Contains(other);

            // Average normal and the first few contact points with this body.
            JoltCollision mine = JoltContactDispatch.Rent();
            JoltCollision theirs = JoltContactDispatch.Rent();
            Vector3 normal = Vector3.zero;
            int added = 0;
            for (int i = 0; i < _contacts.Count; i++)
            {
                if (_contacts[i].OtherBody.Id == other.Id)
                    normal += _contacts[i].Normal;
            }
            normal = normal.sqrMagnitude > 0f ? normal.normalized : Vector3.up;

            mine.Reset(null, otherBody, otherShape, other, this, null, BodyID, normal, Vector3.zero, Vector3.zero, isTrigger);
            theirs.Reset(gameObject, this, null, BodyID, otherBody, otherShape, other, -normal, Vector3.zero, Vector3.zero, isTrigger);
            for (int i = 0; i < _contacts.Count && added < 16; i++)
            {
                if (_contacts[i].OtherBody.Id != other.Id)
                    continue;

                mine.AddContact(_contacts[i].Point, _contacts[i].Normal, 0f);
                theirs.AddContact(_contacts[i].Point, -_contacts[i].Normal, 0f);
                added++;
            }

            JoltContactDispatch.Send(this, null, phase, isTrigger, mine);
            if (otherBody || otherShape)
                JoltContactDispatch.Send(otherBody, otherShape, phase, isTrigger, theirs);

            JoltContactDispatch.Return(mine);
            JoltContactDispatch.Return(theirs);
        }

        #endregion
    }
}
