using Jolt.Physics.Characters;
using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>Inspector for character components. Shows the live ground state in play mode.</summary>
    [CustomEditor(typeof(PhysicsCharacterBase), editorForChildClasses: true)]
    [CanEditMultipleObjects]
    public class PhysicsCharacterBaseEditor : JoltEditorBase
    {
        protected override void DrawAdditionalGUI()
        {
            if (!Application.isPlaying || targets.Length != 1 || target is not PhysicsCharacterBase character)
                return;

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("Runtime Stats", EditorStyles.boldLabel);

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.Toggle("Native Character Built", character.HasCharacter);
                if (character.HasCharacter)
                {
                    EditorGUILayout.LabelField("Ground State", character.GroundState.ToString());
                    EditorGUILayout.Toggle("Supported", character.IsSupported);
                    EditorGUILayout.Vector3Field("Ground Normal", character.GroundNormal);
                    EditorGUILayout.Vector3Field("Ground Velocity", character.GroundVelocity);
                    EditorGUILayout.LabelField("Ground Body ID", character.GroundBodyID.Id.ToString());
                }
            }
        }
    }
}
