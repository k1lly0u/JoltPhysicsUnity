using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Custom inspector and scene view gizmos for <see cref="PhysicsRagdollPart"/>.
    ///
    /// <para>
    /// Inherits the Jolt header bar and attribute-driven field layout from <see cref="JoltEditorBase"/>.
    /// <see cref="ShouldHide"/> hides the parent joint fields on root parts, because being a root depends on the
    /// Unity hierarchy and cannot be expressed by field attributes alone.
    /// </para>
    ///
    /// <para>
    /// Draws the joint frame and limits in the scene view. That is a line to the parent part, the twist, plane and
    /// normal axes in the part's local space as Jolt builds the constraint, the swing cone limits and the twist arc.
    /// This lets you tune ragdoll joints by sight instead of by trial and error in play mode.
    /// </para>
    /// </summary>
    [CustomEditor(typeof(PhysicsRagdollPart))]
    [CanEditMultipleObjects]
    public sealed class PhysicsRagdollPartEditor : JoltEditorBase
    {
        // Names of the fields hidden for root parts. They must match the field names in PhysicsRagdollPart.
        private static readonly string[] JointFieldNames = { "jointType", "parentJoint" };

        protected override bool ShouldHide(SerializedProperty property)
        {
            // Hide only when every target is a root. A mixed selection keeps the fields visible.
            for (int i = 0; i < JointFieldNames.Length; i++)
            {
                if (JointFieldNames[i] != property.name) continue;

                foreach (Object t in targets)
                {
                    if (t is PhysicsRagdollPart part && !IsRootPart(part))
                        return false;
                }

                return true;
            }

            return false;
        }

        protected override void DrawAdditionalGUI()
        {
            // Only the single-target case has a stable "this is a root" answer worth surfacing.
            if (targets.Length != 1 || target is not PhysicsRagdollPart part)
                return;

            if (IsRootPart(part))
            {
                EditorGUILayout.Space(4f);
                EditorGUILayout.HelpBox(
                    "This part is a ragdoll root (no PhysicsRagdollPart ancestor). Joint settings are ignored.",
                    MessageType.Info);
            }
        }

        private static bool IsRootPart(PhysicsRagdollPart part)
        {
            // Same rule as PhysicsRagdoll.ComputeParentIndices. The closest ancestor with a PhysicsRagdollPart is the
            // parent in the skeleton. Without one, this part is a root.
            Transform t = part.transform.parent;
            while (t)
            {
                if (t.GetComponent<PhysicsRagdollPart>())
                    return false;

                t = t.parent;
            }

            return true;
        }

        #region Scene-view gizmos

        private const float AxisLength = 0.15f;
        private const float SwingArcRadius = 0.15f;
        private const float TwistArcRadius = 0.08f;

        private void OnSceneGUI()
        {
            if (target is not PhysicsRagdollPart part)
                return;

            // A root has no joint to draw.
            if (IsRootPart(part))
                return;

            DrawParentLine(part);
            DrawJointFrame(part);
            DrawSwingLimits(part);
            DrawTwistLimits(part);
        }

        private static void DrawParentLine(PhysicsRagdollPart part)
        {
            Transform t = part.transform.parent;
            while (t)
            {
                if (t.GetComponent<PhysicsRagdollPart>())
                    break;

                t = t.parent;
            }

            if (!t)
                return;

            using (new Handles.DrawingScope(new Color(1f, 0.85f, 0.3f, 0.8f)))
            {
                Handles.DrawDottedLine(part.transform.position, t.position, 4f);
            }
        }

        private static void DrawJointFrame(PhysicsRagdollPart part)
        {
            GetWorldAxes(part, out Vector3 twistWorld, out Vector3 planeWorld, out Vector3 normalWorld);
            Vector3 origin = part.transform.position;

            using (new Handles.DrawingScope(Color.red))
                Handles.DrawLine(origin, origin + twistWorld * AxisLength);

            using (new Handles.DrawingScope(Color.blue))
                Handles.DrawLine(origin, origin + planeWorld * AxisLength);

            using (new Handles.DrawingScope(Color.green))
                Handles.DrawLine(origin, origin + normalWorld * AxisLength);
        }

        private static void DrawSwingLimits(PhysicsRagdollPart part)
        {
            part.ResolveJointAngles(out float normalHalfDeg, out float planeHalfDeg, out _, out _);
            if (normalHalfDeg <= 0f && planeHalfDeg <= 0f)
                return;

            GetWorldAxes(part, out Vector3 twistWorld, out Vector3 planeWorld, out Vector3 normalWorld);
            Vector3 origin = part.transform.position;

            if (normalHalfDeg > 0f)
            {
                using (new Handles.DrawingScope(new Color(0.2f, 1f, 0.4f, 0.6f)))
                {
                    Vector3 startDir = Quaternion.AngleAxis(-normalHalfDeg, planeWorld) * twistWorld;
                    Handles.DrawWireArc(origin, planeWorld, startDir, normalHalfDeg * 2f, SwingArcRadius);
                }
            }

            if (planeHalfDeg > 0f)
            {
                using (new Handles.DrawingScope(new Color(0.3f, 0.5f, 1f, 0.6f)))
                {
                    Vector3 startDir = Quaternion.AngleAxis(-planeHalfDeg, normalWorld) * twistWorld;
                    Handles.DrawWireArc(origin, normalWorld, startDir, planeHalfDeg * 2f, SwingArcRadius);
                }
            }
        }

        private static void DrawTwistLimits(PhysicsRagdollPart part)
        {
            part.ResolveJointAngles(out _, out _, out float twistMinDeg, out float twistMaxDeg);
            float span = twistMaxDeg - twistMinDeg;

            if (span <= 0.001f)
                return;

            GetWorldAxes(part, out Vector3 twistWorld, out Vector3 planeWorld, out _);
            Vector3 origin = part.transform.position;

            Vector3 sectorCenter = origin + twistWorld * (AxisLength * 0.5f);
            Vector3 startDir = Quaternion.AngleAxis(twistMinDeg, twistWorld) * planeWorld;

            using (new Handles.DrawingScope(new Color(1f, 0.5f, 0.2f, 0.25f)))
            {
                Handles.DrawSolidArc(sectorCenter, twistWorld, startDir, span, TwistArcRadius);
            }

            using (new Handles.DrawingScope(new Color(1f, 0.5f, 0.2f, 0.9f)))
            {
                Handles.DrawWireArc(sectorCenter, twistWorld, startDir, span, TwistArcRadius);
            }
        }

        /// <summary>
        /// Resolves the part's joint frame in world space the same way <see cref="PhysicsRagdollPart.ApplyToSettings"/>
        /// does. The local axes come from the config, with the same fallbacks for zero length axes, and are
        /// transformed by the part's rotation.
        /// </summary>
        private static void GetWorldAxes(PhysicsRagdollPart part, out Vector3 twistWorld, out Vector3 planeWorld, out Vector3 normalWorld)
        {
            ref readonly PhysicsRagdollPart.SwingTwistConfig cfg = ref part.ParentJoint;

            Vector3 localTwist = cfg.twistAxis.sqrMagnitude < Mathf.Epsilon ? Vector3.up    : cfg.twistAxis.normalized;
            Vector3 localPlane = cfg.planeAxis.sqrMagnitude < Mathf.Epsilon ? Vector3.right : cfg.planeAxis.normalized;

            twistWorld = part.transform.TransformDirection(localTwist).normalized;
            planeWorld = part.transform.TransformDirection(localPlane).normalized;
            normalWorld = Vector3.Cross(twistWorld, planeWorld).normalized;
        }

        #endregion
    }
}
