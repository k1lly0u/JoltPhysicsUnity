using System.Collections.Generic;
using Jolt.Physics.Characters;
using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Shared inspector for the character components. It shows a Character Controller section with Unity's
    /// CharacterController names first and the remaining Jolt settings below. It also draws the built-in capsule
    /// in the scene view and shows the live state in play mode.
    /// </summary>
    public abstract class PhysicsCharacterEditorBase : PhysicsCharacterBaseEditor
    {
        /// <summary>Color of the built-in capsule in the scene view.</summary>
        protected static readonly Color CapsuleColor = new(0.35f, 1.0f, 0.45f, 1.0f);

        /// <summary>Color of the inner body capsule of a virtual character in the scene view.</summary>
        protected static readonly Color InnerBodyColor = new(0.35f, 1.0f, 0.45f, 0.35f);

        /// <summary>
        /// Serialized field names and their inspector labels, in Unity's CharacterController wording. They are drawn
        /// first.
        /// </summary>
        protected abstract (string field, string label)[] ControllerFields { get; }

        // PhysicsCharacterBase settings shown last, after the component's own groups.
        private static readonly string[] BaseAdvancedFields =
        {
            "up", "supportingVolumeNormal", "supportingVolumeOffset", "enhancedInternalEdgeRemoval", "activationMode", "userData",
        };

        private HashSet<string> _customDrawnFields;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            DrawJoltHeader();
            EditorGUILayout.Space(4f);
            DrawControllerSection();
            DrawDefaultJoltGUI();
            DrawBaseAdvancedSection();
            DrawAdditionalGUI();

            serializedObject.ApplyModifiedProperties();
        }

        protected override bool ShouldHide(SerializedProperty property)
        {
            _customDrawnFields ??= BuildNames();
            return _customDrawnFields.Contains(property.name);
        }

        private HashSet<string> BuildNames()
        {
            HashSet<string> names = new(BaseAdvancedFields);
            foreach ((string field, string _) in ControllerFields)
                names.Add(field);

            return names;
        }

        private void DrawBaseAdvancedSection()
        {
            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField("Orientation and Advanced", EditorStyles.boldLabel);
            foreach (string field in BaseAdvancedFields)
            {
                SerializedProperty property = serializedObject.FindProperty(field);
                if (property != null)
                    EditorGUILayout.PropertyField(property, true);
            }
        }

        private void DrawControllerSection()
        {
            EditorGUILayout.LabelField("Character Controller", EditorStyles.boldLabel);

            bool builtIn = targets.Length == 1 && target is PhysicsCharacterBase c && c.UsesBuiltInCapsule;
            foreach ((string field, string label) in ControllerFields)
            {
                SerializedProperty property = serializedObject.FindProperty(field);
                if (property == null || !ShowControllerField(field, builtIn))
                    continue;

                GUIContent content = new GUIContent(label, property.tooltip);
                EditorGUILayout.PropertyField(property, content, true);
            }

            if (targets.Length == 1 && !builtIn && target is PhysicsCharacterBase character && character.ShapeComponent)
                EditorGUILayout.HelpBox($"Uses the {ObjectNames.NicifyVariableName(character.ShapeComponent.GetType().Name)} on '{character.ShapeComponent.name}'. " +
                                        "Remove it (or clear Shape) to use the built-in capsule (Height / Radius).", MessageType.None);

            EditorGUILayout.Space(2f);
        }

        /// <summary>Hides capsule-only fields when a shape component is used.</summary>
        protected virtual bool ShowControllerField(string field, bool builtInCapsule)
            => builtInCapsule || (field != "capsuleHeight" && field != "capsuleRadius");

        protected override void DrawSceneOverlay()
        {
            if (targets.Length != 1 || target is not PhysicsCharacterBase character || !character.UsesBuiltInCapsule)
                return;

            DrawBuiltInCapsule(character);
        }

        /// <summary>
        /// Draws the capsule a character uses when it has no shape assigned. Placement and size come from
        /// JoltShapeTransform, which mirrors the runtime.
        /// </summary>
        protected virtual void DrawBuiltInCapsule(PhysicsCharacterBase character)
            => JoltShapeTransform.DrawBuiltInCapsule(character, CapsuleColor);
    }

    /// <summary>
    /// Inspector for <see cref="PhysicsCharacterVirtual"/>. Also draws the inner body capsule and shows grounded state,
    /// collision flags and contacts in play mode.
    /// </summary>
    [CustomEditor(typeof(PhysicsCharacterVirtual))]
    [CanEditMultipleObjects]
    public class PhysicsCharacterVirtualEditor : PhysicsCharacterEditorBase
    {
        private static readonly (string, string)[] Fields =
        {
            ("physicsShape", "Shape"),
            ("maxSlopeAngle", "Slope Limit"),
            ("stairStepHeight", "Step Offset"),
            ("characterPadding", "Skin Width"),
            ("minMoveLength", "Min Move Distance"),
            ("shapeOffset", "Center"),
            ("capsuleRadius", "Radius"),
            ("capsuleHeight", "Height"),
        };

        protected override (string field, string label)[] ControllerFields => Fields;

        protected override void DrawBuiltInCapsule(PhysicsCharacterBase character)
        {
            base.DrawBuiltInCapsule(character);

            SerializedProperty inner = serializedObject.FindProperty("createInnerBody");
            SerializedProperty innerShape = serializedObject.FindProperty("innerBodyShape");

            if (inner != null && inner.boolValue && (innerShape == null || !innerShape.objectReferenceValue))
                JoltShapeTransform.DrawBuiltInCapsule(character, InnerBodyColor, PhysicsCharacterVirtual.InnerBodyFraction);
        }

        protected override void DrawAdditionalGUI()
        {
            base.DrawAdditionalGUI();

            if (!Application.isPlaying || targets.Length != 1 || target is not PhysicsCharacterVirtual character || !character.HasCharacter)
                return;

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.Toggle("Is Grounded", character.isGrounded);
                EditorGUILayout.LabelField("Collision Flags", character.collisionFlags.ToString());
                EditorGUILayout.Vector3Field("Velocity", character.velocity);
                EditorGUILayout.LabelField("Active Contacts", character.NumActiveContacts.ToString());
                EditorGUILayout.LabelField("Inner Body ID", character.HasInnerBody ? character.InnerBodyID.Id.ToString() : "none");
                EditorGUILayout.Toggle("Auto Update Running", character.AutoUpdate);
                EditorGUILayout.Toggle("Max Hits Exceeded", character.MaxHitsExceeded);
            }
        }
    }

    /// <summary>
    /// Inspector for <see cref="PhysicsCharacter"/>, the rigid body character. Labels its settings with Unity's
    /// CharacterController names, such as Slope Limit and Step Offset.
    /// </summary>
    [CustomEditor(typeof(PhysicsCharacter))]
    [CanEditMultipleObjects]
    public class PhysicsCharacterEditor : PhysicsCharacterEditorBase
    {
        private static readonly (string, string)[] Fields =
        {
            ("physicsShape", "Shape"),
            ("maxSlopeAngle", "Slope Limit"),
            ("capsuleCenter", "Center"),
            ("capsuleRadius", "Radius"),
            ("capsuleHeight", "Height"),
        };

        protected override (string field, string label)[] ControllerFields => Fields;

        protected override bool ShowControllerField(string field, bool builtInCapsule)
            => builtInCapsule || (field != "capsuleHeight" && field != "capsuleRadius" && field != "capsuleCenter");

        protected override void DrawAdditionalGUI()
        {
            base.DrawAdditionalGUI();

            if (!Application.isPlaying || targets.Length != 1 || target is not PhysicsCharacter character || !character.HasCharacter)
                return;

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.Toggle("Is Grounded", character.isGrounded);
                EditorGUILayout.Vector3Field("Velocity", character.velocity);
                EditorGUILayout.LabelField("Body ID", character.BodyID.Id.ToString());
            }
        }
    }
}
