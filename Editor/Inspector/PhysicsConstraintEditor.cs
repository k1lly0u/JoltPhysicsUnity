using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Inspector and scene gizmos for every constraint. Solver settings are moved below the joint settings, a
    /// play-mode panel shows the live state, and the selected constraint draws its anchors, axes and limits.
    /// </summary>
    [CustomEditor(typeof(PhysicsConstraint), editorForChildClasses: true)]
    [CanEditMultipleObjects]
    public class PhysicsConstraintEditor : JoltEditorBase
    {
        private static readonly string[] SolverFields =
        {
            "constraintPriority", "numVelocityStepsOverride", "numPositionStepsOverride", "drawConstraintSize", "userData",
        };

        private static readonly HashSet<string> SolverFieldSet = new(SolverFields);

        private static readonly Color AnchorColor = new(1f, 0.55f, 0.1f);
        private static readonly Color ConnectedColor = new(0.2f, 0.85f, 1f);
        private static readonly Color AxisColor = new(1f, 0.3f, 0.3f);
        private static readonly Color SecondaryColor = new(0.4f, 1f, 0.4f);
        private static readonly Color LimitColor = new(1f, 0.9f, 0.2f);
        private static readonly Color LinkColor = new(1f, 1f, 1f, 0.35f);

        #region Inspector

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            DrawJoltHeader();
            EditorGUILayout.Space(4f);
            DrawDefaultJoltGUI();

            foreach (string field in SolverFields)
            {
                SerializedProperty property = serializedObject.FindProperty(field);
                if (property != null)
                    EditorGUILayout.PropertyField(property, includeChildren: true);
            }

            DrawAdditionalGUI();

            serializedObject.ApplyModifiedProperties();
        }

        protected override bool ShouldHide(SerializedProperty property) => SolverFieldSet.Contains(property.name);

        protected override void DrawAdditionalGUI()
        {
            if (!Application.isPlaying || targets.Length != 1 || target is not PhysicsConstraint constraint)
                return;

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("Runtime", EditorStyles.boldLabel);

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.Toggle("Native Constraint Built", constraint.HasConstraint);
                if (constraint.HasConstraint)
                {
                    EditorGUILayout.Toggle("Enabled", constraint.Constraint.Enabled);
                    EditorGUILayout.Toggle("Active", constraint.IsActive);
                    EditorGUILayout.LabelField("Sub Type", constraint.Constraint.GetSubType().ToString());
                }

                if (constraint is TwoBodyPhysicsConstraint twoBody)
                {
                    EditorGUILayout.Toggle("Broken", twoBody.IsBroken);
                    if (twoBody.HasConstraint)
                    {
                        EditorGUILayout.FloatField("Current Force (N)", twoBody.CurrentForce);
                        EditorGUILayout.FloatField("Current Torque (N m)", twoBody.CurrentTorque);
                        DrawReadouts(twoBody);
                    }
                }
            }

            if (constraint is TwoBodyPhysicsConstraint repairable && GUILayout.Button(new GUIContent("Recreate Constraint", "Destroy and re-create the native constraint from the current settings (keeps the rest pose, repairs a broken constraint).")))
                repairable.RecreateConstraint();
        }

        private static void DrawReadouts(TwoBodyPhysicsConstraint constraint)
        {
            switch (constraint)
            {
                case HingePhysicsConstraint hinge:
                    EditorGUILayout.FloatField("Angle (deg)", hinge.Angle);
                    break;
                case SliderPhysicsConstraint slider:
                    EditorGUILayout.FloatField("Position (m)", slider.Position);
                    break;
                case DistancePhysicsConstraint distance:
                    EditorGUILayout.FloatField("Distance (m)", distance.CurrentDistance);
                    EditorGUILayout.FloatField("Min Distance (m)", distance.MinDistance);
                    EditorGUILayout.FloatField("Max Distance (m)", distance.MaxDistance);
                    break;
                case PulleyPhysicsConstraint pulley:
                    EditorGUILayout.FloatField("Length (m)", pulley.CurrentLength);
                    break;
                case PathPhysicsConstraint path:
                    EditorGUILayout.FloatField("Path Fraction", path.PathFraction);
                    break;
                case SwingTwistPhysicsConstraint swingTwist:
                    EditorGUILayout.Vector3Field("Rotation (deg)", swingTwist.CurrentRotation.eulerAngles);
                    break;
                case SixDOFPhysicsConstraint sixDOF:
                    EditorGUILayout.Vector3Field("Translation (m)", sixDOF.CurrentTranslation);
                    EditorGUILayout.Vector3Field("Rotation (deg)", sixDOF.CurrentRotation.eulerAngles);
                    break;
            }
        }

        #endregion

        #region Scene Gizmos

        protected override void DrawSceneOverlay()
        {
            foreach (Object o in targets)
            {
                if (o is TwoBodyPhysicsConstraint constraint && constraint)
                    DrawConstraint(constraint);
            }
        }

        private static void DrawConstraint(TwoBodyPhysicsConstraint constraint)
        {
            PhysicsBody body = constraint.Body;
            PhysicsBody connected = constraint.ConnectedBody;

            if (!body)
                return;

            switch (constraint)
            {
                case PathPhysicsConstraint path:
                    DrawPath(path);
                    return;
                case GearPhysicsConstraint gear:
                    DrawRotationAxis(body.transform.position, constraint.WorldAxis, AxisColor);
                    if (connected)
                        DrawRotationAxis(connected.transform.position, connected.transform.TransformDirection(gear.ConnectedAxis).normalized, ConnectedColor);

                    return;
                case RackAndPinionPhysicsConstraint rack:
                    DrawRotationAxis(body.transform.position, constraint.WorldAxis, AxisColor);
                    if (connected)
                    {
                        Vector3 p = connected.transform.position;
                        Vector3 d = connected.transform.TransformDirection(rack.ConnectedAxis).normalized * Size(p);
                        JoltSceneDraw.Arrow(p - d, p + d, ConnectedColor);
                    }

                    return;
            }

            Vector3 anchor = constraint.WorldAnchor;
            Vector3 connectedAnchor = constraint.WorldConnectedAnchor;
            float size = Size(anchor);

            // Bodies to their anchors.
            JoltSceneDraw.Line(body.transform.position, anchor, LinkColor);
            if (connected)
                JoltSceneDraw.Line(connected.transform.position, connectedAnchor, LinkColor);

            JoltSceneDraw.WireSphere(anchor, size * 0.08f, AnchorColor, 16);
            JoltSceneDraw.WireSphere(connectedAnchor, size * 0.06f, ConnectedColor, 16);

            Vector3 axis = constraint.WorldAxis;
            Vector3 secondary = constraint.WorldSecondaryAxis;

            switch (constraint)
            {
                case HingePhysicsConstraint hinge:
                    JoltSceneDraw.Arrow(anchor, anchor + axis * size, AxisColor);
                    JoltSceneDraw.Arrow(anchor, anchor + secondary * size * 0.7f, SecondaryColor);

                    if (hinge.UseLimits)
                        DrawArc(anchor, axis, secondary, hinge.MinLimit, hinge.MaxLimit, size * 0.7f, LimitColor);
                    else
                        JoltSceneDraw.WireDisc(anchor, axis, size * 0.7f, LimitColor);

                    break;

                case SliderPhysicsConstraint slider:
                {
                    float min = slider.UseLimits ? slider.MinLimit : -size * 1.5f;
                    float max = slider.UseLimits ? slider.MaxLimit : size * 1.5f;
                    JoltSceneDraw.Line(anchor + axis * min, anchor + axis * max, slider.UseLimits ? LimitColor : AxisColor);
                    JoltSceneDraw.Arrow(anchor, anchor + axis * size, AxisColor);

                    if (slider.UseLimits)
                    {
                        JoltSceneDraw.WireDisc(anchor + axis * min, axis, size * 0.15f, LimitColor, 16);
                        JoltSceneDraw.WireDisc(anchor + axis * max, axis, size * 0.15f, LimitColor, 16);
                    }

                    break;
                }

                case ConePhysicsConstraint cone:
                    JoltSceneDraw.Arrow(anchor, anchor + axis * size, AxisColor);
                    DrawCone(anchor, axis, secondary, cone.HalfConeAngle, cone.HalfConeAngle, size, LimitColor);
                    break;

                case SwingTwistPhysicsConstraint swingTwist:
                    JoltSceneDraw.Arrow(anchor, anchor + axis * size, AxisColor);
                    JoltSceneDraw.Arrow(anchor, anchor + secondary * size * 0.5f, SecondaryColor);
                    // Rotating around the normal axis swings toward the plane axis, around the plane axis toward the normal axis.
                    DrawCone(anchor, axis, secondary, swingTwist.PlaneHalfConeAngle, swingTwist.NormalHalfConeAngle, size, LimitColor);
                    DrawArc(anchor, axis, secondary, swingTwist.TwistMinAngle, swingTwist.TwistMaxAngle, size * 0.4f, AxisColor);
                    break;

                case SixDOFPhysicsConstraint sixDOF:
                    DrawSixDOF(sixDOF, anchor, axis, secondary, size);
                    break;

                case DistancePhysicsConstraint distance:
                {
                    JoltSceneDraw.Line(anchor, connectedAnchor, AxisColor);
                    Vector3 direction = connectedAnchor - anchor;

                    if (direction.sqrMagnitude > 1e-8f)
                    {
                        direction.Normalize();
                        if (distance.MinDistance >= 0f)
                            JoltSceneDraw.WireDisc(anchor + direction * distance.MinDistance, direction, size * 0.12f, LimitColor, 16);

                        if (distance.MaxDistance >= 0f)
                            JoltSceneDraw.WireDisc(anchor + direction * distance.MaxDistance, direction, size * 0.12f, LimitColor, 16);
                    }

                    break;
                }

                case PulleyPhysicsConstraint pulley:
                    JoltSceneDraw.Line(anchor, pulley.FixedPoint1, AxisColor);
                    JoltSceneDraw.Line(pulley.FixedPoint1, pulley.FixedPoint2, LinkColor);
                    JoltSceneDraw.Line(pulley.FixedPoint2, connectedAnchor, AxisColor);
                    JoltSceneDraw.WireDisc(pulley.FixedPoint1, Vector3.Cross(pulley.FixedPoint2 - pulley.FixedPoint1, Vector3.up), size * 0.15f, LimitColor, 16);
                    JoltSceneDraw.WireDisc(pulley.FixedPoint2, Vector3.Cross(pulley.FixedPoint2 - pulley.FixedPoint1, Vector3.up), size * 0.15f, LimitColor, 16);
                    break;

                default:
                    // For point and fixed constraints the anchors say it all. Fixed also shows the frame it locks.
                    if (constraint is FixedPhysicsConstraint)
                        JoltSceneDraw.Axes(Matrix4x4.TRS(anchor, body.transform.rotation, Vector3.one), size * 0.5f);

                    break;
            }
        }

        private static void DrawSixDOF(SixDOFPhysicsConstraint constraint, Vector3 anchor, Vector3 x, Vector3 y, float size)
        {
            Vector3 z = Vector3.Cross(x, y);
            Vector3[] axes = { x, y, z };
            Color[] colors = { Color.red, Color.green, Color.blue };

            for (int i = 0; i < 3; i++)
            {
                SixDOFAxisSettings translation = constraint.GetAxisSettings((SixDOFAxis)i);
                Vector3 a = axes[i];
                switch (translation.mode)
                {
                    case SixDOFAxisMode.Free:
                        JoltSceneDraw.Line(anchor - a * size, anchor + a * size, colors[i] * 0.6f);
                        break;
                    case SixDOFAxisMode.Limited:
                        JoltSceneDraw.Line(anchor + a * translation.min, anchor + a * translation.max, LimitColor);
                        break;
                }

                JoltSceneDraw.Arrow(anchor, anchor + a * size * 0.5f, colors[i]);
            }

            // Twist around X is drawn as an arc, and swing around Y and Z as a cone around X.
            SixDOFAxisSettings twist = constraint.GetAxisSettings(SixDOFAxis.RotationX);
            if (twist.mode == SixDOFAxisMode.Limited)
                DrawArc(anchor, x, y, twist.min, twist.max, size * 0.4f, LimitColor);

            SixDOFAxisSettings swingY = constraint.GetAxisSettings(SixDOFAxis.RotationY);
            SixDOFAxisSettings swingZ = constraint.GetAxisSettings(SixDOFAxis.RotationZ);
            float angleY = SwingAngle(swingY);
            float angleZ = SwingAngle(swingZ);

            // Rotation around Y swings X toward Z, rotation around Z swings it toward Y.
            if (angleY < 180f || angleZ < 180f)
                DrawCone(anchor, x, y, angleY, angleZ, size, LimitColor);
        }

        private static float SwingAngle(SixDOFAxisSettings axis)
        {
            switch (axis.mode)
            {
                case SixDOFAxisMode.Locked: return 0f;
                case SixDOFAxisMode.Limited: return Mathf.Clamp(Mathf.Max(Mathf.Abs(axis.min), Mathf.Abs(axis.max)), 0f, 180f);
                default: return 180f;
            }
        }

        private static void DrawPath(PathPhysicsConstraint path)
        {
            int count = path.PathPointCount;
            if (count < 2)
                return;

            int segments = path.IsLooping ? count : count - 1;
            for (int i = 0; i < segments; i++)
            {
                path.GetWorldPathPoint(i, out Vector3 p0, out Vector3 t0, out Vector3 n0);
                path.GetWorldPathPoint((i + 1) % count, out Vector3 p1, out Vector3 t1, out _);

                // Cubic Hermite, like Jolt's PathConstraintPathHermite.
                Vector3 previous = p0;
                const int steps = 16;
                for (int s = 1; s <= steps; s++)
                {
                    float t = s / (float)steps;
                    float t2 = t * t, t3 = t2 * t;
                    Vector3 point = (2f * t3 - 3f * t2 + 1f) * p0 + (t3 - 2f * t2 + t) * t0 + (-2f * t3 + 3f * t2) * p1 + (t3 - t2) * t1;
                    JoltSceneDraw.Line(previous, point, ConnectedColor);
                    previous = point;
                }

                JoltSceneDraw.Arrow(p0, p0 + n0 * Size(p0) * 0.3f, SecondaryColor);
            }

            Vector3 anchor = path.WorldAnchor;
            JoltSceneDraw.WireSphere(anchor, Size(anchor) * 0.08f, AnchorColor, 16);
        }

        private static void DrawRotationAxis(Vector3 center, Vector3 axis, Color color)
        {
            float size = Size(center);
            JoltSceneDraw.Arrow(center - axis * size * 0.5f, center + axis * size, color);
            JoltSceneDraw.WireDisc(center, axis, size * 0.4f, color, 24);
        }

        // Arc around normal starting at from, swept from minDegrees to maxDegrees, with spokes at both ends.
        private static void DrawArc(Vector3 center, Vector3 normal, Vector3 from, float minDegrees, float maxDegrees, float radius, Color color)
        {
            const int segments = 24;
            Vector3 previous = center + Quaternion.AngleAxis(minDegrees, normal) * from * radius;
            JoltSceneDraw.Line(center, previous, color);
            for (int i = 1; i <= segments; i++)
            {
                float angle = Mathf.Lerp(minDegrees, maxDegrees, i / (float)segments);
                Vector3 point = center + Quaternion.AngleAxis(angle, normal) * from * radius;
                JoltSceneDraw.Line(previous, point, color);
                previous = point;
            }

            JoltSceneDraw.Line(center, previous, color);
        }

        // Elliptic cone around axis. It opens angleTowardSecondary degrees toward secondary and angleTowardThird
        // degrees toward the cross product of axis and secondary.
        private static void DrawCone(Vector3 apex, Vector3 axis, Vector3 secondary, float angleTowardThird, float angleTowardSecondary, float length, Color color)
        {
            Vector3 third = Vector3.Cross(axis, secondary);
            const int segments = 32;
            Vector3 previous = default;
            for (int i = 0; i <= segments; i++)
            {
                float phi = i / (float)segments * Mathf.PI * 2f;
                float c = Mathf.Cos(phi), s = Mathf.Sin(phi);
                float a = Mathf.Deg2Rad * Mathf.Min(179f, Mathf.Sqrt(Sq(angleTowardSecondary * c) + Sq(angleTowardThird * s)));
                Vector3 radial = (secondary * c + third * s).normalized;
                Vector3 point = apex + (axis * Mathf.Cos(a) + radial * Mathf.Sin(a)) * length;

                if (i > 0)
                    JoltSceneDraw.Line(previous, point, color);

                if (i % 8 == 0)
                    JoltSceneDraw.Line(apex, point, color);

                previous = point;
            }
        }

        private static float Sq(float v) => v * v;

        private static float Size(Vector3 position) => HandleUtility.GetHandleSize(position) * 0.8f;

        #endregion
    }
}
