using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Inspector for <see cref="PhysicsRagdoll"/>. Adds a Refresh Parts button, and in play mode shows the drive mode
    /// with buttons to go limp, blend back to the animation or switch to motors.
    /// </summary>
    [CustomEditor(typeof(PhysicsRagdoll))]
    [CanEditMultipleObjects]
    public sealed class PhysicsRagdollEditor : JoltEditorBase
    {
        protected override void DrawAdditionalGUI()
        {
            EditorGUILayout.Space(6f);

            if (GUILayout.Button(new GUIContent("Refresh Parts",
                "Rebuild the cached parts array from PhysicsRagdollPart components in this hierarchy. " +
                "Use after manually editing the parts list or restructuring children.")))
            {
                foreach (Object t in targets)
                {
                    if (t is PhysicsRagdoll ragdoll)
                        ragdoll.RefreshParts();
                }
            }

            if (!Application.isPlaying || targets.Length != 1 || target is not PhysicsRagdoll single)
                return;

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("Runtime", EditorStyles.boldLabel);

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.Toggle("Native Ragdoll Built", single.HasRagdoll);
                EditorGUILayout.IntField("Part Count", single.PartCount);

                if (single.FollowAnimation)
                {
                    EditorGUILayout.EnumPopup("Drive Mode", single.DriveMode);
                    EditorGUILayout.Slider("Physics Blend", single.PhysicsBlend, 0f, 1f);
                }
            }

            if (!single.HasRagdoll || !single.FollowAnimation)
                return;

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Go Limp"))
                    single.GoLimp();

                if (GUILayout.Button("Blend To Animation"))
                    single.BlendToAnimation();

                if (GUILayout.Button("Motors"))
                    single.DriveMode = RagdollDriveMode.Motors;
            }
        }
    }
}
