using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Inspector for the vehicle wheel components. Shows live contact, suspension, force and slip values in play mode.
    /// </summary>
    [CustomEditor(typeof(VehicleWheel), editorForChildClasses: true)]
    [CanEditMultipleObjects]
    public class VehicleWheelEditor : JoltEditorBase
    {
        protected override void DrawAdditionalGUI()
        {
            if (!Application.isPlaying || targets.Length != 1 || target is not VehicleWheel wheel)
                return;

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("Runtime", EditorStyles.boldLabel);

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.IntField("Wheel Index", wheel.WheelIndex);
                if (!wheel.HasWheel)
                {
                    EditorGUILayout.HelpBox("The vehicle constraint has not been created.", MessageType.None);
                    return;
                }

                EditorGUILayout.Toggle("Has Contact", wheel.HasContact);
                PhysicsBody contact = wheel.ContactBody;
                EditorGUILayout.ObjectField("Contact Body", contact, typeof(PhysicsBody), true);
                EditorGUILayout.FloatField("RPM", wheel.RPM);
                EditorGUILayout.FloatField("Steer Angle (deg)", wheel.SteerAngle);
                EditorGUILayout.FloatField("Suspension Length", wheel.GetSuspensionLength);
                EditorGUILayout.Slider("Compression", wheel.SuspensionCompression, 0f, 1f);
                EditorGUILayout.Toggle("Hit Hard Point", wheel.HasHitHardPoint);
                EditorGUILayout.FloatField("Suspension Force (N)", wheel.SuspensionForce);
                EditorGUILayout.FloatField("Longitudinal Force (N)", wheel.LongitudinalForce);
                EditorGUILayout.FloatField("Lateral Force (N)", wheel.LateralForce);

                switch (wheel)
                {
                    case WheeledVehicleWheel wv:
                        EditorGUILayout.FloatField("Longitudinal Slip", wv.LongitudinalSlip);
                        EditorGUILayout.FloatField("Lateral Slip (deg)", wv.LateralSlip);
                        EditorGUILayout.FloatField("Long. Friction", wv.CombinedLongitudinalFriction);
                        EditorGUILayout.FloatField("Lat. Friction", wv.CombinedLateralFriction);
                        EditorGUILayout.FloatField("Brake Impulse", wv.BrakeImpulse);
                        break;
                    case TrackedVehicleWheel tv:
                        EditorGUILayout.IntField("Track Index", tv.TrackIndex);
                        EditorGUILayout.FloatField("Long. Friction", tv.CombinedLongitudinalFriction);
                        EditorGUILayout.FloatField("Lat. Friction", tv.CombinedLateralFriction);
                        break;
                }
            }
        }
    }
}
