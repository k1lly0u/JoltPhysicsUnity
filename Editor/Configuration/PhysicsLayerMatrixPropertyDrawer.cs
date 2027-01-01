using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Inspector drawer for <see cref="PhysicsLayerMatrix"/>. Shows the broad phase layers and object layers as
    /// reorderable lists and the object layer collisions as a checkbox matrix, like Unity's Layer Collision Matrix.
    /// </summary>
    [CustomPropertyDrawer(typeof(PhysicsLayerMatrix))]
    public class PhysicsLayerMatrixDrawer : PropertyDrawer
    {
        // UI state cached per property path.
        private class DrawerState
        {
            /// <summary>List of the broad phase layers.</summary>
            public ReorderableList bpList;

            /// <summary>List of the object layers.</summary>
            public ReorderableList list;
        }

        private readonly Dictionary<string, DrawerState> _cache = new();

        // Layout constants
        private const int MaxLayers = 32;
        private const float CellSize = 16f;
        private const float RowLabelWidth = 136f;
        private const float ColLabelH = 100f;
        private const float VS = 2f;

        public override float GetPropertyHeight(SerializedProperty prop, GUIContent label)
        {
            float h = EditorGUIUtility.singleLineHeight; // Foldout header
            if (!prop.isExpanded) return h;

            int n = prop.FindPropertyRelative(nameof(PhysicsLayerMatrix.objectLayers)).arraySize;
            DrawerState state = GetOrCreateState(prop);

            h += VS + state.bpList.GetHeight(); // Broadphase layer list
            h += VS * 3;
            h += VS + state.list.GetHeight();   // Object layer list
            h += VS * 3;
            h += EditorGUIUtility.singleLineHeight; // "Layer Collision Matrix" label
            h += VS;
            h += ColLabelH + n * CellSize;      // Matrix

            return h;
        }

        #region Draw

        public override void OnGUI(Rect pos, SerializedProperty prop, GUIContent label)
        {
            EditorGUI.BeginProperty(pos, label, prop);

            Rect hdrRect = new Rect(pos.x, pos.y, pos.width, EditorGUIUtility.singleLineHeight);
            prop.isExpanded = EditorGUI.Foldout(hdrRect, prop.isExpanded, label, true, EditorStyles.foldoutHeader);

            if (!prop.isExpanded)
            {
                EditorGUI.EndProperty();
                return;
            }

            float y = hdrRect.yMax + VS;

            SerializedProperty layersProp = prop.FindPropertyRelative(nameof(PhysicsLayerMatrix.objectLayers));
            SerializedProperty matrixProp = prop.FindPropertyRelative(nameof(PhysicsLayerMatrix.collisionMatrix));
            int n = layersProp.arraySize;

            EnsureMatrixSync(layersProp, matrixProp);

            DrawerState state = GetOrCreateState(prop);

            // Broadphase layer list
            float bpListH = state.bpList.GetHeight();
            state.bpList.DoList(new Rect(pos.x, y, pos.width, bpListH));
            y += bpListH + VS * 3;

            // Object layer list
            state.list.displayAdd = n < MaxLayers;
            float listH = state.list.GetHeight();
            state.list.DoList(new Rect(pos.x, y, pos.width, listH));
            y += listH + VS * 3;

            // Collision matrix
            EditorGUI.LabelField(new Rect(pos.x, y, pos.width, EditorGUIUtility.singleLineHeight), "Layer Collision Matrix", EditorStyles.boldLabel); 
            y += EditorGUIUtility.singleLineHeight + VS;

            DrawCollisionMatrix(new Rect(pos.x, y, pos.width, ColLabelH + n * CellSize), layersProp, matrixProp);

            EditorGUI.EndProperty();
        }

        #endregion

        #region ReorderableList

        private DrawerState GetOrCreateState(SerializedProperty prop)
        {
            string key = prop.propertyPath;
            if (_cache.TryGetValue(key, out DrawerState s)) return s;

            s = new DrawerState();

            SerializedObject so = prop.serializedObject;
            string bpPath = prop.FindPropertyRelative(nameof(PhysicsLayerMatrix.broadPhaseLayers)).propertyPath;
            string lPath  = prop.FindPropertyRelative(nameof(PhysicsLayerMatrix.objectLayers)).propertyPath;
            string mPath  = prop.FindPropertyRelative(nameof(PhysicsLayerMatrix.collisionMatrix)).propertyPath;

            // Broadphase layer list
            s.bpList = new ReorderableList(so, so.FindProperty(bpPath), true, true, true, true);

            s.bpList.drawHeaderCallback = rect =>
                EditorGUI.LabelField(rect, "Broadphase Layers", EditorStyles.boldLabel);

            s.bpList.drawElementCallback = (rect, index, active, focused) =>
            {
                SerializedProperty el   = so.FindProperty(bpPath).GetArrayElementAtIndex(index);
                SerializedProperty name = el.FindPropertyRelative(nameof(PhysicsBroadphaseLayer.Name));

                rect.y      += 2f;
                rect.height  = EditorGUIUtility.singleLineHeight;
                const float idxW = 26f;
                float nameW = rect.width - idxW;

                EditorGUI.LabelField(
                    HSlice(rect, rect.x, idxW), index.ToString(),
                    new GUIStyle(EditorStyles.centeredGreyMiniLabel));

                EditorGUI.PropertyField(HSlice(rect, rect.x + idxW, nameW), name, GUIContent.none);
            };

            s.bpList.onAddCallback = _ =>
            {
                SerializedProperty bp = so.FindProperty(bpPath);
                int count = bp.arraySize;
                bp.arraySize = count + 1;
                bp.GetArrayElementAtIndex(count)
                    .FindPropertyRelative(nameof(PhysicsBroadphaseLayer.Name))
                    .stringValue = $"BroadPhase {count}";
            };

            // Object layer list
            s.list = new ReorderableList(so, so.FindProperty(lPath), true, true, true, true);

            s.list.drawHeaderCallback = rect =>
            {
                const float idxW = 26f, bpW = 140f;
                float nameW = rect.width - idxW - bpW - 6f;
                EditorGUI.LabelField(HSlice(rect, rect.x, idxW), "#", EditorStyles.boldLabel);
                EditorGUI.LabelField(HSlice(rect, rect.x + idxW, nameW), "Name", EditorStyles.boldLabel);
                EditorGUI.LabelField(HSlice(rect, rect.x + idxW + nameW + 4f, bpW), "Broadphase Layer", EditorStyles.boldLabel);
            };

            s.list.drawElementCallback = (rect, index, active, focused) =>
            {
                SerializedProperty lp   = so.FindProperty(lPath).GetArrayElementAtIndex(index);
                SerializedProperty name = lp.FindPropertyRelative(nameof(PhysicsObjectLayer.Name));
                SerializedProperty bp   = lp.FindPropertyRelative(nameof(PhysicsObjectLayer.BroadPhaseLayer));

                rect.y      += 2f;
                rect.height  = EditorGUIUtility.singleLineHeight;
                const float idxW = 26f, bpW = 140f;
                float nameW = rect.width - idxW - bpW - 6f;

                EditorGUI.LabelField(HSlice(rect, rect.x, idxW), index.ToString(), new GUIStyle(EditorStyles.centeredGreyMiniLabel));
                EditorGUI.PropertyField(HSlice(rect, rect.x + idxW, nameW), name, GUIContent.none);

                // Popup options from the current broadphase layers.
                SerializedProperty bpLayers = so.FindProperty(bpPath);
                int bpCount = bpLayers.arraySize;
                string[] bpOptions = new string[bpCount];
                for (int k = 0; k < bpCount; k++)
                {
                    string bpName = bpLayers.GetArrayElementAtIndex(k)
                        .FindPropertyRelative(nameof(PhysicsBroadphaseLayer.Name)).stringValue;

                    bpOptions[k] = string.IsNullOrWhiteSpace(bpName) ? $"{k}: (unnamed)" : $"{k}: {bpName}";
                }

                if (bpCount == 0)
                {
                    EditorGUI.LabelField(HSlice(rect, rect.x + idxW + nameW + 4f, bpW - 4f), "No broadphase layers", EditorStyles.miniLabel);
                }
                else
                {
                    int current  = Mathf.Clamp(bp.intValue, 0, bpCount - 1);
                    int selected = EditorGUI.Popup(HSlice(rect, rect.x + idxW + nameW + 4f, bpW - 4f), current, bpOptions);
                    bp.intValue = selected;
                }
            };

            s.list.onAddCallback = _ =>
            {
                SerializedProperty layers = so.FindProperty(lPath);
                SerializedProperty matrix = so.FindProperty(mPath);
                int n = layers.arraySize;

                if (n >= MaxLayers)
                {
                    EditorUtility.DisplayDialog("Layer Limit Reached", $"Jolt Physics supports a maximum of {MaxLayers} object layers.", "OK");
                    return;
                }

                SnapshotMatrix(layers, matrix, n, out bool[] snap);
                layers.arraySize = n + 1;
                SerializedProperty el = layers.GetArrayElementAtIndex(n);
                el.FindPropertyRelative(nameof(PhysicsObjectLayer.Name)).stringValue      = $"Layer {n}";
                el.FindPropertyRelative(nameof(PhysicsObjectLayer.BroadPhaseLayer)).intValue = 0;
                WriteMatrix(matrix, n + 1, (i, j) => i < n && j < n && snap[i * n + j]);
            };

            s.list.onRemoveCallback = list =>
            {
                SerializedProperty layers = so.FindProperty(lPath);
                SerializedProperty matrix = so.FindProperty(mPath);
                int ri = list.index, n = layers.arraySize;
                SnapshotMatrix(layers, matrix, n, out bool[] snap);
                layers.DeleteArrayElementAtIndex(ri);
                WriteMatrix(matrix, n - 1,
                    (i, j) => snap[(i < ri ? i : i + 1) * n + (j < ri ? j : j + 1)]);
            };

            s.list.onReorderCallbackWithDetails = (_, oldIdx, newIdx) =>
            {
                SerializedProperty layers = so.FindProperty(lPath);
                SerializedProperty matrix = so.FindProperty(mPath);
                int n = layers.arraySize;
                SnapshotMatrix(layers, matrix, n, out bool[] snap);
                int[] perm = BuildPerm(n, oldIdx, newIdx);
                WriteMatrix(matrix, n, (i, j) => snap[perm[i] * n + perm[j]]);
            };

            _cache[key] = s;
            return s;
        }

        #endregion

        #region Collision Matrix Drawing

        private void DrawCollisionMatrix(Rect area, SerializedProperty layersProp, SerializedProperty matrixProp)
        {
            int n = layersProp.arraySize;
            if (n == 0) return;

            string[] names = new string[n];
            for (int i = 0; i < n; i++)
            {
                string s = layersProp.GetArrayElementAtIndex(i)
                    .FindPropertyRelative(nameof(PhysicsObjectLayer.Name)).stringValue;

                names[i] = string.IsNullOrWhiteSpace(s) ? $"Layer {i}" : s;
            }

            Color shade = EditorGUIUtility.isProSkin
                ? new Color(1f, 1f, 1f, 0.04f)
                : new Color(0f, 0f, 0f, 0.05f);

            Color line = EditorGUIUtility.isProSkin
                ? new Color(1f, 1f, 1f, 0.14f)
                : new Color(0f, 0f, 0f, 0.18f);

            GUIStyle labelStyle = new GUIStyle(EditorStyles.miniLabel) { clipping = TextClipping.Clip };

            for (int col = 0; col < n; col++)
            {
                float cx  = area.x + RowLabelWidth + col * CellSize + CellSize * 0.5f;
                float bot = area.y + ColLabelH;
                Vector2 piv = new Vector2(cx, bot);

                Matrix4x4 saved = GUI.matrix;
                GUIUtility.RotateAroundPivot(-90f, piv);

                EditorGUI.LabelField(
                    new Rect(piv.x + 2f, piv.y - CellSize * 0.5f, ColLabelH - 4f, CellSize),
                    names[col], labelStyle);

                GUI.matrix = saved;
            }

            for (int row = 0; row < n; row++)
            {
                float rowY = area.y + ColLabelH + row * CellSize;

                EditorGUI.LabelField(
                    new Rect(area.x,
                        rowY + (CellSize - EditorGUIUtility.singleLineHeight) * 0.5f,
                        RowLabelWidth - 4f,
                        EditorGUIUtility.singleLineHeight),
                    names[row], EditorStyles.miniLabel);

                for (int col = 0; col <= row; col++)
                {
                    float cellX = area.x + RowLabelWidth + col * CellSize;

                    if ((row + col) % 2 == 0)
                        EditorGUI.DrawRect(new Rect(cellX, rowY, CellSize, CellSize), shade);

                    int idxA = row * n + col;
                    int idxB = col * n + row;
                    bool cur = matrixProp.GetArrayElementAtIndex(idxA).boolValue;

                    EditorGUI.BeginChangeCheck();
                    bool next = EditorGUI.Toggle(
                        new Rect(cellX + (CellSize - 13f) * 0.5f,
                            rowY + (CellSize - 13f) * 0.5f,
                            13f, 13f),
                        cur);

                    if (EditorGUI.EndChangeCheck())
                    {
                        matrixProp.GetArrayElementAtIndex(idxA).boolValue = next;
                        if (idxA != idxB)
                            matrixProp.GetArrayElementAtIndex(idxB).boolValue = next;
                    }
                }
            }

            for (int i = 0; i <= n; i++)
            {
                float x   = area.x + RowLabelWidth + i * CellSize;
                float y   = area.y + ColLabelH + i * CellSize;
                float len = i * CellSize;

                EditorGUI.DrawRect(new Rect(x, area.y + ColLabelH, 1f, len), line);
                EditorGUI.DrawRect(new Rect(area.x + RowLabelWidth, y, len, 1f), line);
            }
        }

        #endregion

        #region Matrix Helpers

        private static void SnapshotMatrix(SerializedProperty layers, SerializedProperty matrix, int n, out bool[] snap)
        {
            snap = new bool[n * n];
            int actual = matrix.arraySize;
            for (int i = 0; i < Mathf.Min(snap.Length, actual); i++)
                snap[i] = matrix.GetArrayElementAtIndex(i).boolValue;
        }

        private static void WriteMatrix(SerializedProperty matrix, int n, Func<int, int, bool> value)
        {
            matrix.arraySize = n * n;
            for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                matrix.GetArrayElementAtIndex(i * n + j).boolValue = value(i, j);
        }

        private static void EnsureMatrixSync(SerializedProperty layers, SerializedProperty matrix)
        {
            int n        = layers.arraySize;
            int expected = n * n;

            if (matrix.arraySize == expected) return;

            int oldN = (int)Mathf.Sqrt(matrix.arraySize);
            SnapshotMatrix(layers, matrix, oldN, out bool[] snap);
            WriteMatrix(matrix, n, (i, j) => i < oldN && j < oldN && snap[i * oldN + j]);
        }

        private static int[] BuildPerm(int n, int oldIdx, int newIdx)
        {
            int[] p = new int[n];
            for (int i = 0; i < n; i++) p[i] = i;
            int moved = p[oldIdx];

            if (oldIdx < newIdx)
                for (int i = oldIdx; i < newIdx; i++) p[i] = p[i + 1];
            else
                for (int i = oldIdx; i > newIdx; i--) p[i] = p[i - 1];

            p[newIdx] = moved;
            return p;
        }

        #endregion

        #region Utility

        private static Rect HSlice(Rect r, float x, float w) => new Rect(x, r.y, w, r.height);

        #endregion
    }
}