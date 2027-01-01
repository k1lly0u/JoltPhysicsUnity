using UnityEngine;

namespace Jolt.Physics.Examples.Constraints
{
    /// <summary>Small helpers the constraint example scripts share.</summary>
    public static class JointMath
    {
        /// <summary>Simulated position of a rigid body, else the Transform position.</summary>
        public static Vector3 PositionOf(Component c)
        {
            if (c is RigidPhysicsBody rigid && rigid.IsValid)
                return rigid.position;

            return c ? c.transform.position : Vector3.zero;
        }

        /// <summary>Simulated rotation of a rigid body, else the Transform rotation. Null stands for the world and gives identity.</summary>
        public static Quaternion RotationOf(Component c)
        {
            if (c is RigidPhysicsBody rigid && rigid.IsValid)
                return rigid.rotation;

            return c ? c.transform.rotation : Quaternion.identity;
        }

        /// <summary>
        /// Signed angle in degrees, from -180 to 180, that <paramref name="q"/> turns around the unit
        /// <paramref name="axis"/>. This is the twist part of a swing-twist decomposition. Positive matches <c>Quaternion.AngleAxis(+angle, axis)</c>.
        /// </summary>
        public static float TwistAngle(Quaternion q, Vector3 axis)
        {
            float projection = q.x * axis.x + q.y * axis.y + q.z * axis.z;
            return Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(projection, q.w) * Mathf.Rad2Deg);
        }

        /// <summary>Angle in degrees between <paramref name="axis"/> and the axis rotated by <paramref name="q"/>.</summary>
        public static float SwingAngle(Quaternion q, Vector3 axis) => Vector3.Angle(q * axis, axis);

        /// <summary>Rotation whose X axis is <paramref name="x"/> and Y axis is <paramref name="y"/>, with Z = X x Y, like a constraint frame.</summary>
        public static Quaternion Frame(Vector3 x, Vector3 y)
        {
            Vector3 z = Vector3.Cross(x, y);
            return z.sqrMagnitude > 1e-12f ? Quaternion.LookRotation(z.normalized, y) : Quaternion.identity;
        }

        /// <summary>The readout a joint shows in its label and checks. That is its angle, position, fraction or length, or NaN for other joint types.</summary>
        public static float Value(Component joint)
        {
            switch (joint)
            {
                case HingePhysicsConstraint hinge: return hinge.Angle;
                case SliderPhysicsConstraint slider: return slider.Position;
                case PathPhysicsConstraint path: return path.PathFraction;
                case DistancePhysicsConstraint distance: return distance.CurrentDistance;
                case PulleyPhysicsConstraint pulley: return pulley.CurrentLength;
                default: return float.NaN;
            }
        }

        /// <summary>True for readouts in degrees that wrap around at +-180.</summary>
        public static bool IsAngle(Component joint) => joint is HingePhysicsConstraint;

        /// <summary>Rotation of the own body relative to the connected body in constraint space, for swing twist and six DOF joints.</summary>
        public static bool TryCurrentRotation(Component joint, out Quaternion rotation)
        {
            switch (joint)
            {
                case SwingTwistPhysicsConstraint st when st.HasConstraint:
                    rotation = st.CurrentRotation;
                    return true;
                case SixDOFPhysicsConstraint sd when sd.HasConstraint:
                    rotation = sd.CurrentRotation;
                    return true;
                default:
                    rotation = Quaternion.identity;
                    return false;
            }
        }
    }
}
