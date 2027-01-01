using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>Constraint inspector plus live engine, transmission and per-wheel readouts for vehicles.</summary>
    [CustomEditor(typeof(VehiclePhysicsConstraint), editorForChildClasses: true)]
    [CanEditMultipleObjects]
    public class VehiclePhysicsConstraintEditor : PhysicsConstraintEditor
    {
        protected override void DrawAdditionalGUI()
        {
            base.DrawAdditionalGUI();

            if (!Application.isPlaying || targets.Length != 1 || target is not VehiclePhysicsConstraint vehicle || !vehicle.HasConstraint)
                return;

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("Vehicle", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.FloatField("Speed (km/h)", vehicle.ForwardSpeed * 3.6f);
                EditorGUILayout.FloatField("Engine RPM", vehicle.EngineRPM);
                EditorGUILayout.IntField("Gear", vehicle.CurrentGear);
                EditorGUILayout.FloatField("Clutch", vehicle.ClutchFriction);
                EditorGUILayout.Toggle("Switching Gear", vehicle.IsSwitchingGear);
            }
        }
    }
}
