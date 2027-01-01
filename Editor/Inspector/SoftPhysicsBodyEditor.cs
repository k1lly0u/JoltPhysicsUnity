using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Inspector for <see cref="SoftPhysicsBody"/>. Adds a Rebuild Body button for play mode and shows live particle,
    /// volume and constraint counts.
    /// </summary>
    [CustomEditor(typeof(SoftPhysicsBody))]
    [CanEditMultipleObjects]
    public sealed class SoftPhysicsBodyEditor : JoltEditorBase
    {
        private static readonly Color PinColor = new(1f, 0.45f, 0.1f, 0.9f);

        protected override void DrawAdditionalGUI()
        {
            EditorGUILayout.Space(6f);

            using (new EditorGUI.DisabledScope(!Application.isPlaying))
            {
                if (GUILayout.Button(new GUIContent("Rebuild Body",
                    "Destroys the native soft body and builds it again from the current settings. " +
                    "Use after changing the mesh, pinning, skinning or constraint settings at runtime.")))
                {
                    foreach (Object t in targets)
                    {
                        if (t is SoftPhysicsBody body)
                            body.Rebuild();
                    }
                }
            }

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("Runtime Stats", EditorStyles.boldLabel);

            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox("Runtime stats appear in play mode.", MessageType.None);
                return;
            }

            if (targets.Length != 1 || target is not SoftPhysicsBody soft)
                return;

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.Toggle("Native Body Valid", soft.IsValid);
                if (!soft.IsValid)
                    return;

                EditorGUILayout.LabelField("Body ID", soft.BodyID.Id.ToString());
                EditorGUILayout.IntField("Particles", soft.VertexCount);
                EditorGUILayout.FloatField("Volume", soft.Volume);
                EditorGUILayout.Toggle("Skinned", soft.HasSkinning);

                SoftBodySharedSettings shared = soft.SharedSettings;
                if (shared != null)
                {
                    EditorGUILayout.LabelField("Constraints",
                        $"edges {shared.GetNumEdgeConstraints()}, bend {shared.GetNumDihedralBendConstraints()}, " +
                        $"LRA {shared.GetNumLRAConstraints()}, volume {shared.GetNumVolumeConstraints()}, skinned {shared.GetNumSkinnedConstraints()}");
                }

                EditorGUILayout.IntField("Contacts (last step)", soft.Contacts.Count);
                EditorGUILayout.IntField("Sensor Contacts", soft.SensorContacts.Count);
            }
        }

        private void OnSceneGUI()
        {
            if (target is not SoftPhysicsBody soft)
                return;

            SerializedObject so = serializedObject;
            SerializedProperty mode = so.FindProperty("pinMode");

            if (mode == null)
                return;

            Handles.color = PinColor;
            switch ((SoftPhysicsBody.PinMode)mode.enumValueIndex)
            {
                case SoftPhysicsBody.PinMode.WorldBounds:
                {
                    Bounds b = so.FindProperty("pinWorldBounds").boundsValue;
                    Handles.DrawWireCube(b.center, b.size);
                    break;
                }
                case SoftPhysicsBody.PinMode.LocalBoxes:
                {
                    SerializedProperty boxes = so.FindProperty("pinLocalBoxes");
                    using (new Handles.DrawingScope(PinColor, soft.transform.localToWorldMatrix))
                    {
                        for (int i = 0; i < boxes.arraySize; i++)
                        {
                            Bounds b = boxes.GetArrayElementAtIndex(i).boundsValue;
                            Handles.DrawWireCube(b.center, b.size);
                        }
                    }

                    break;
                }
            }
        }
    }
}
