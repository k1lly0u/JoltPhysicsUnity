using System;
using System.Collections.Generic;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>One contact point of a <see cref="JoltCollision"/>, like Unity's <c>ContactPoint</c>.</summary>
    public readonly struct JoltContactPoint
    {
        /// <summary>World-space contact point, midway between the two surfaces.</summary>
        public readonly Vector3 point;

        /// <summary>World-space contact normal, pointing from the other object toward the receiving object.</summary>
        public readonly Vector3 normal;

        /// <summary>Distance between the surfaces along the normal. Negative while penetrating.</summary>
        public readonly float separation;

        /// <summary>Creates a contact point from a world-space point, a normal and a separation in metres.</summary>
        public JoltContactPoint(Vector3 point, Vector3 normal, float separation)
        {
            this.point = point;
            this.normal = normal;
            this.separation = separation;
        }
    }

    /// <summary>
    /// Describes a contact for collision and trigger callbacks, like Unity's <c>Collision</c>. The plain members such as
    /// <see cref="body"/>, <see cref="collider"/> and <see cref="gameObject"/> refer to the object that was hit. The
    /// <c>this*</c> members refer to the receiving side.
    /// <para>The same instance is reused after the callback returns while
    /// <see cref="JoltContactEvents.ReuseCollisionObjects"/> is true, which is the default. Call <see cref="Clone"/> to keep it.</para>
    /// <para>On Exit the contact list is empty and <see cref="normal"/>, <see cref="relativeVelocity"/> and
    /// <see cref="impulse"/> hold the last known values. When the other object was destroyed its references compare
    /// equal to null, but <see cref="bodyID"/> is still set.</para>
    /// </summary>
    public sealed class JoltCollision
    {
        private JoltContactPoint[] _contacts = new JoltContactPoint[4];
        private int _contactCount;
        private GameObject _gameObject;

        // Set while the contact points are still in the body dispatcher's records. They are copied on first use, so
        // a callback that never reads them does not pay for the copy.
        private ContactEventDispatcher _pendingSource;
        private int _pendingRecord;
        private float _pendingSign;
        private int _pendingCount;

        #region Other side

        /// <summary>The other body. Null for an implicit static collider, which is a shape without a body, or for a body
        /// created outside the component layer.</summary>
        public PhysicsBody body { get; private set; }

        /// <summary>The other collider. This is the leaf shape that was hit when the sub-shape resolves, else the root shape.</summary>
        public PhysicsShape collider { get; private set; }

        /// <summary>Same as <see cref="collider"/>.</summary>
        public PhysicsShape shape => collider;

        /// <summary>The GameObject of the other collider, or the body's GameObject when no shape component is known.</summary>
        public GameObject gameObject => _gameObject;

        /// <summary>The other body's transform, or the other collider's transform when there is no body.</summary>
        public Transform transform
        {
            get
            {
                if (body) return body.transform;

                if (collider) return collider.transform;

                return _gameObject ? _gameObject.transform : null;
            }
        }

        /// <summary>Jolt id of the other body. Stays valid as a value after the body was destroyed.</summary>
        public BodyID bodyID { get; private set; }

        #endregion

        #region This side

        /// <summary>The receiving body, or null for an implicit static collider.</summary>
        public PhysicsBody thisBody { get; private set; }

        /// <summary>The receiving collider, which is the leaf shape when it resolves.</summary>
        public PhysicsShape thisCollider { get; private set; }

        /// <summary>Jolt id of the receiving body.</summary>
        public BodyID thisBodyID { get; private set; }

        #endregion

        #region Contact data

        /// <summary>Contact normal pointing from the other object toward the receiving object.</summary>
        public Vector3 normal { get; private set; }

        /// <summary>Velocity of the other object minus the velocity of the receiving one at the first contact point,
        /// measured before the contact was solved. <c>Vector3.Dot(relativeVelocity, normal)</c> is the closing speed.</summary>
        public Vector3 relativeVelocity { get; private set; }

        /// <summary>Estimated impulse in N·s applied to the receiving object, from Jolt's EstimateCollisionResponse.
        /// Computed on Enter. It is zero for triggers, and on Stay unless <see cref="JoltContactEvents.EstimateImpulseOnStay"/> is set.</summary>
        public Vector3 impulse { get; private set; }

        /// <summary>True when either object is a sensor or trigger.</summary>
        public bool isTrigger { get; private set; }

        /// <summary>The phase this callback is for.</summary>
        public ContactPhase phase { get; internal set; }

        /// <summary>Number of contact points over all sub-shape manifolds of the body pair this step.</summary>
        public int contactCount => _pendingSource != null ? _pendingCount : _contactCount;

        /// <summary>The contact points. Only valid during the callback when the instance is reused.</summary>
        public ReadOnlySpan<JoltContactPoint> contacts
        {
            get
            {
                FillPendingContacts();
                return new ReadOnlySpan<JoltContactPoint>(_contacts, 0, _contactCount);
            }
        }

        /// <summary>
        /// Returns the contact point at <paramref name="index"/>, like <c>Collision.GetContact</c>. Throws when the index
        /// is outside 0 to <see cref="contactCount"/> minus one.
        /// </summary>
        public JoltContactPoint GetContact(int index)
        {
            FillPendingContacts();
            if ((uint)index >= (uint)_contactCount)
                throw new ArgumentOutOfRangeException(nameof(index));

            return _contacts[index];
        }

        /// <summary>Copies the contact points into <paramref name="results"/> and returns how many were written.</summary>
        public int GetContacts(JoltContactPoint[] results)
        {
            if (results == null) return 0;

            FillPendingContacts();
            int n = Math.Min(results.Length, _contactCount);
            Array.Copy(_contacts, results, n);
            return n;
        }

        /// <summary>Replaces the contents of <paramref name="results"/> with the contact points and returns the count.</summary>
        public int GetContacts(List<JoltContactPoint> results)
        {
            if (results == null) return 0;

            FillPendingContacts();
            results.Clear();
            for (int i = 0; i < _contactCount; i++)
                results.Add(_contacts[i]);
            return _contactCount;
        }

        #endregion

        #region Filling (for contact sources such as characters and soft bodies)

        /// <summary>
        /// Sets every field and clears the contact points. <paramref name="otherGameObject"/> may be null, in which
        /// case it is taken from <paramref name="otherShape"/> or <paramref name="otherBody"/>. Main thread only.
        /// </summary>
        public void Reset(GameObject otherGameObject, PhysicsBody otherBody, PhysicsShape otherShape, BodyID otherBodyID,
                          PhysicsBody thisBody, PhysicsShape thisShape, BodyID thisBodyID,
                          Vector3 normal, Vector3 relativeVelocity, Vector3 impulse, bool isTrigger)
        {
            if (!otherGameObject)
            {
                if (otherShape) otherGameObject = otherShape.gameObject;
                else if (otherBody) otherGameObject = otherBody.gameObject;
            }

            _gameObject = otherGameObject;
            body = otherBody;
            collider = otherShape;
            bodyID = otherBodyID;
            this.thisBody = thisBody;
            thisCollider = thisShape;
            this.thisBodyID = thisBodyID;
            this.normal = normal;
            this.relativeVelocity = relativeVelocity;
            this.impulse = impulse;
            this.isTrigger = isTrigger;
            _contactCount = 0;
            _pendingSource = null;
        }

        // Reset for the body dispatcher, which already picked the other GameObject.
        internal void Set(GameObject otherGameObject, PhysicsBody otherBody, PhysicsShape otherShape, BodyID otherBodyID,
                          PhysicsBody thisBody, PhysicsShape thisShape, BodyID thisBodyID,
                          Vector3 normal, Vector3 relativeVelocity, Vector3 impulse, bool isTrigger)
        {
            _gameObject = otherGameObject;
            body = otherBody;
            collider = otherShape;
            bodyID = otherBodyID;
            this.thisBody = thisBody;
            thisCollider = thisShape;
            this.thisBodyID = thisBodyID;
            this.normal = normal;
            this.relativeVelocity = relativeVelocity;
            this.impulse = impulse;
            this.isTrigger = isTrigger;
            _contactCount = 0;
            _pendingSource = null;
        }

        // The contact points stay in the dispatcher's records until they are read. Only valid while the dispatcher
        // sends the callbacks of this step, so it clears this instance before the records change.
        internal void SetPendingContacts(ContactEventDispatcher source, int firstRecord, float sign, int count)
        {
            _contactCount = 0;
            _pendingSource = source;
            _pendingRecord = firstRecord;
            _pendingSign = sign;
            _pendingCount = count;
        }

        private void FillPendingContacts()
        {
            ContactEventDispatcher source = _pendingSource;
            if (source == null)
                return;

            _pendingSource = null;
            source.CopyContacts(this, _pendingRecord, _pendingSign);
        }

        /// <summary>Appends a contact point.</summary>
        public void AddContact(Vector3 point, Vector3 normal, float separation)
        {
            FillPendingContacts();
            if (_contactCount == _contacts.Length)
                Array.Resize(ref _contacts, _contacts.Length * 2);

            _contacts[_contactCount++] = new JoltContactPoint(point, normal, separation);
        }

        /// <summary>Removes the contact points, keeping the other fields.</summary>
        public void ClearContacts()
        {
            _contactCount = 0;
            _pendingSource = null;
        }

        /// <summary>Drops all object references so a pooled instance does not keep destroyed objects alive.</summary>
        internal void Clear()
        {
            _gameObject = null;
            body = null;
            collider = null;
            thisBody = null;
            thisCollider = null;
            _contactCount = 0;
            _pendingSource = null;
        }

        /// <summary>Returns a copy that is never reused by the dispatcher.</summary>
        public JoltCollision Clone()
        {
            FillPendingContacts();
            JoltCollision copy = new JoltCollision();
            copy.Reset(_gameObject, body, collider, bodyID, thisBody, thisCollider, thisBodyID, normal, relativeVelocity, impulse, isTrigger);
            copy.phase = phase;
            for (int i = 0; i < _contactCount; i++)
                copy.AddContact(_contacts[i].point, _contacts[i].normal, _contacts[i].separation);
            return copy;
        }

        #endregion
    }
}
