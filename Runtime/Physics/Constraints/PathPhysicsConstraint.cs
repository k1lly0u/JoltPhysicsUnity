using System;
using Unity.Mathematics;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Makes <see cref="TwoBodyPhysicsConstraint.Body"/> move along a Hermite path, like a rollercoaster cart.
    /// The path belongs to <see cref="TwoBodyPhysicsConstraint.ConnectedBody"/> and its points are in that body's local
    /// space. Without a connected body the path belongs to the world and its points are in world space. The body
    /// attaches at the path point closest to its <see cref="TwoBodyPhysicsConstraint.Anchor"/>, or at
    /// <see cref="PathFraction"/>. A position motor can drive it to a fraction along the path or at a velocity.
    /// https://jrouwe.github.io/JoltPhysics/class_path_constraint.html
    /// </summary>
    [AddComponentMenu("Jolt/Constraint/Path Constraint")]
    [JoltDocs("class_path_constraint.html")]
    [JoltSource("Physics/Constraints/PathConstraint.h")]
    [JoltWraps("PathConstraint", "PathConstraintSettings")]
    [HideInheritedFields("axis", "secondaryAxis", "autoConfigureConnectedAnchor", "connectedAnchor")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "PathPhysicsConstraint.html")]
    public class PathPhysicsConstraint : TwoBodyPhysicsConstraint
    {
        /// <summary>One control point of the Hermite path.</summary>
        [Serializable]
        public struct PathPoint
        {
            /// <summary>Position in the connected body's local space, or in world space without a connected body.</summary>
            [Tooltip("Position in the connected body's local space, or world space without a connected body.")]
            public Vector3 position;

            /// <summary>
            /// Tangent at this point, which sets the direction and curvature of the path. When zero it is derived
            /// from the neighbouring points.
            /// </summary>
            [Tooltip("Tangent at this point, which sets direction and curvature. When zero it is derived from the neighbouring points.")]
            public Vector3 tangent;

            /// <summary>
            /// Up direction at this point, which sets the roll of the path. When zero it is derived from the tangent.
            /// </summary>
            [Tooltip("Up direction at this point, which sets the roll of the path. When zero it is derived from the tangent.")]
            public Vector3 normal;

            /// <summary>
            /// Creates a path point. Leave the tangent or normal at zero to have it derived automatically.
            /// </summary>
            public PathPoint(Vector3 position, Vector3 tangent = default, Vector3 normal = default)
            {
                this.position = position;
                this.tangent = tangent;
                this.normal = normal;
            }
        }

        [Header("Path")]
        [SerializeField, Tooltip("Hermite path control points. At least 2 are needed.")]
        private PathPoint[] pathPoints = Array.Empty<PathPoint>();

        [SerializeField, Tooltip("Connect the last point back to the first.")]
        private bool isLooping;

        [SerializeField, Tooltip("Attach at the path point closest to the anchor. When off, attach at Path Fraction.")]
        private bool autoDetectFraction = true;

        [SerializeField, HideIf(nameof(autoDetectFraction)), Min(0f), Tooltip("Fraction along the path where the body attaches. 0 is the first point and each segment adds 1.")]
        private float pathFraction;

        [Header("Rotation")]
        [SerializeField, Tooltip("How the body's rotation is constrained relative to the tangent, normal and binormal frame of the path.")]
        private PathRotationConstraintType rotationConstraintType = PathRotationConstraintType.ConstrainAroundTangent;

        [Header("Motor / Friction")]
        [SerializeField, Tooltip("Off turns the motor off. Velocity drives at Target Velocity. Position drives to Target Path Fraction. PositionAndVelocity does both.")]
        private MotorState motorState = MotorState.Off;

        [SerializeField, Min(0f), Tooltip("Target fraction along the path for a Position motor.")]
        private float targetPathFraction;

        [SerializeField, Tooltip("Target velocity along the path (m/s) for a Velocity motor.")]
        private float targetVelocity;

        [SerializeField, Tooltip("Force limits of the motor and the spring used to reach the target fraction.")]
        private ConstraintMotorSettings positionMotor = new ConstraintMotorSettings();

        [SerializeField, Min(0f), Tooltip("Maximum friction force (N) along the path when the motor is off.")]
        private float maxFrictionForce;

        #region Runtime API

        /// <summary>The native path constraint. Throws if it was not created.</summary>
        public new PathConstraint Constraint => (PathConstraint)base.Constraint;

        /// <summary>Current fraction along the path, or the serialized path fraction when not created.</summary>
        public float PathFraction => NativeAs<PathConstraint>() is { } c ? c.GetPathFraction() : pathFraction;

        /// <summary>Whether the last path point connects back to the first. Set it with <see cref="SetPathPoints"/>.</summary>
        public bool IsLooping => isLooping;

        /// <summary>Number of control points on the path.</summary>
        public int PathPointCount => pathPoints?.Length ?? 0;

        /// <summary>Replaces the path points, given in the space of the path owner. A running constraint is re-created.</summary>
        public void SetPathPoints(PathPoint[] points, bool looping)
        {
            pathPoints = points ?? Array.Empty<PathPoint>();
            isLooping = looping;

            if (IsValid)
                RecreateConstraint();
        }

        /// <summary>A path point in world space, with a derived tangent and normal filled in.</summary>
        public void GetWorldPathPoint(int index, out Vector3 position, out Vector3 tangent, out Vector3 normal)
        {
            ResolvePoint(index, out position, out tangent, out normal);

            if (body2)
            {
                Transform t = body2.transform;
                position = t.TransformPoint(position);
                tangent = t.TransformVector(tangent);
                normal = t.TransformDirection(normal);
            }
        }

        /// <summary>
        /// What the motor drives. Off turns it off, Velocity drives at <see cref="TargetVelocity"/> and Position
        /// drives to <see cref="TargetPathFraction"/> with the motor spring. PositionAndVelocity does both.
        /// </summary>
        public MotorState MotorState
        {
            get => motorState;
            set
            {
                motorState = value;
                if (NativeAs<PathConstraint>() is { } c) c.PositionMotorState = value;
            }
        }

        /// <summary>
        /// Target fraction along the path for a position motor. 0 is the first point and each segment adds 1.
        /// Negative values become 0.
        /// </summary>
        public float TargetPathFraction
        {
            get => targetPathFraction;
            set
            {
                targetPathFraction = Mathf.Max(0f, value);
                if (NativeAs<PathConstraint>() is { } c) c.TargetPathFraction = targetPathFraction;
            }
        }

        /// <summary>Target velocity along the path in metres per second for a velocity motor.</summary>
        public float TargetVelocity
        {
            get => targetVelocity;
            set
            {
                targetVelocity = value;
                if (NativeAs<PathConstraint>() is { } c) c.TargetVelocity = value;
            }
        }

        /// <summary>
        /// Force limits of the motor and the spring used to reach the target fraction. Assign a new or modified
        /// instance to apply it to a running constraint.
        /// </summary>
        public ConstraintMotorSettings PositionMotor
        {
            get => positionMotor;
            set
            {
                positionMotor = value ?? new ConstraintMotorSettings();
                if (NativeAs<PathConstraint>() is { } c) c.PositionMotorSettings = positionMotor.ToNative();
            }
        }

        /// <summary>
        /// Maximum friction force in newtons along the path while the motor is off. Negative values become 0.
        /// </summary>
        public float MaxFrictionForce
        {
            get => maxFrictionForce;
            set
            {
                maxFrictionForce = Mathf.Max(0f, value);
                if (NativeAs<PathConstraint>() is { } c) c.MaxFrictionForce = maxFrictionForce;
            }
        }

        #endregion

        protected override CreateReadiness GetCreateReadiness(out string error)
        {
            if (pathPoints == null || pathPoints.Length < 2)
            {
                error = "the path needs at least 2 points.";
                return CreateReadiness.Invalid;
            }

            return base.GetCreateReadiness(out error);
        }

        protected override Constraint CreateConstraint()
        {
            // Jolt's body 1 owns the path. That is the connected body or the world. Jolt's body 2 moves along it.
            GetBodyPose(body2, out Vector3 ownerPosition, out Quaternion ownerRotation);
            Vector3 ownerScale = body2 ? body2.transform.lossyScale : Vector3.one;

            PathConstraintPathHermite path = PathConstraintPathHermite.Create();
            try
            {
                return CreateWithPath(path, ownerPosition, ownerRotation, ownerScale);
            }
            finally
            {
                // The wrapper has no native destructor, so drop the reference that *_Create returned. The settings
                // and the constraint hold their own references.
                path.Release();
                path.ReleaseOwnershipAndDispose();
            }
        }

        private unsafe Constraint CreateWithPath(PathConstraintPathHermite path, Vector3 ownerPosition, Quaternion ownerRotation, Vector3 ownerScale)
        {
            path.SetIsLooping(isLooping);

            for (int i = 0; i < pathPoints.Length; i++)
            {
                ResolvePoint(i, out Vector3 position, out Vector3 tangent, out Vector3 normal);

                // Owner local and unscaled, because Jolt bodies have no scale.
                float3 p = Vector3.Scale(ownerScale, position);
                float3 t = Vector3.Scale(ownerScale, tangent);
                float3 n = normal;
                path.AddPoint(in p, in t, in n);
            }

            float fraction = pathFraction;
            if (autoDetectFraction)
            {
                Vector3 anchorInOwner = Quaternion.Inverse(ownerRotation) * (WorldAnchorFromBody() - ownerPosition);
                fraction = path.GetClosestPoint(anchorInOwner, 0f);
            }

            using PathConstraintSettings settings = PathConstraintSettings.Create();
            ApplyCommonSettings(settings);
            settings.Path = path;
            settings.PathPosition = float3.zero;
            settings.PathRotation = quaternion.identity;
            settings.PathFraction = Mathf.Clamp(fraction, 0f, path.GetPathMaxFraction());
            settings.MaxFrictionForce = maxFrictionForce;
            settings.RotationConstraintType = rotationConstraintType;
            positionMotor.ApplyTo(settings.GetPositionMotorSettings());

            return CreateTwoBodyConstraint((b1, b2) => PathConstraint.Create(b1, b2, settings));
        }

        protected override void OnConstraintCreated()
        {
            base.OnConstraintCreated();
            ApplyMotor(Constraint);
        }

        protected override void ApplyRuntimeSettings()
        {
            base.ApplyRuntimeSettings();

            PathConstraint c = Constraint;
            c.MaxFrictionForce = maxFrictionForce;
            c.PositionMotorSettings = positionMotor.ToNative();
            ApplyMotor(c);
        }

        private void ApplyMotor(PathConstraint c)
        {
            c.TargetPathFraction = targetPathFraction;
            c.TargetVelocity = targetVelocity;
            c.PositionMotorState = motorState;
        }

        protected override unsafe void GetLastStepImpulses(out float linear, out float angular)
        {
            PathConstraint c = Constraint;

            float* position = stackalloc float[2];
            c.GetTotalLambdaPosition(position);
            linear = Length(position[0], position[1], c.GetTotalLambdaPositionLimits());

            float* hinge = stackalloc float[2];
            c.GetTotalLambdaRotationHinge(hinge);
            angular = Length(math.length(c.GetTotalLambdaRotation()), hinge[0], hinge[1]);
        }

        // The anchor in world space from the native body pose, since the transform may lag behind the body.
        private Vector3 WorldAnchorFromBody()
        {
            GetBodyPose(Body, out Vector3 position, out Quaternion rotation);
            return position + rotation * Vector3.Scale(Body.transform.lossyScale, anchor);
        }

        // Point in the scaled local space of the owner, with a derived tangent and a normal perpendicular to it.
        private void ResolvePoint(int index, out Vector3 position, out Vector3 tangent, out Vector3 normal)
        {
            PathPoint p = pathPoints[index];
            position = p.position;

            tangent = p.tangent.sqrMagnitude > 1e-8f ? p.tangent : AutoTangent(index);
            Vector3 direction = tangent.sqrMagnitude > 1e-12f ? tangent.normalized : Vector3.forward;

            Vector3 candidate = p.normal.sqrMagnitude > 1e-8f
                ? p.normal
                : (Mathf.Abs(Vector3.Dot(direction, Vector3.up)) < 0.95f ? Vector3.up : Vector3.right);

            normal = Perpendicular(direction, candidate);
        }

        private Vector3 AutoTangent(int index)
        {
            int count = pathPoints.Length;
            int prevIndex = index == 0 ? (isLooping ? count - 1 : index) : index - 1;
            int nextIndex = index == count - 1 ? (isLooping ? 0 : index) : index + 1;

            if (prevIndex == nextIndex)
                return Vector3.forward;

            Vector3 delta = pathPoints[nextIndex].position - pathPoints[prevIndex].position;

            // Catmull-Rom uses half the chord across the neighbours. An end point only has one neighbour.
            bool endPoint = !isLooping && (index == 0 || index == count - 1);
            Vector3 t = endPoint ? delta : delta * 0.5f;
            return t.sqrMagnitude > 1e-8f ? t : Vector3.forward;
        }
    }
}
