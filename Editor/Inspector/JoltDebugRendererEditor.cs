using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Custom inspector for <see cref="JoltDebugRenderer"/>. Adds a panel with the primitive counts of the
    /// last frame in play mode.
    /// </summary>
    [CustomEditor(typeof(JoltDebugRenderer))]
    public sealed class JoltDebugRendererEditor : JoltEditorBase
    {
        protected override void DrawAdditionalGUI()
        {
            if (!Application.isPlaying || targets.Length != 1 || target is not JoltDebugRenderer dbg)
                return;

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("Last Frame", EditorStyles.boldLabel);

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.IntField("Lines", dbg.LineCount);
                EditorGUILayout.IntField("Triangles", dbg.TriangleCount);
                EditorGUILayout.IntField("Labels", dbg.LabelCount);
            }
        }
    }
}
