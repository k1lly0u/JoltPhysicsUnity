using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Base class for all Jolt component inspectors.
    ///
    /// <para>
    /// Derived inspectors can override <see cref="DrawHeaderExtras"/> to add controls to the header bar, and
    /// <see cref="DrawAdditionalGUI"/> to add debug info, gizmo toggles or rebuild buttons below the default field
    /// list. A fully custom layout can override <see cref="OnInspectorGUI"/>, but should still call
    /// <see cref="DrawJoltHeader"/> first so all Jolt inspectors look the same.
    /// </para>
    ///
    /// <para>
    /// With several targets selected, conditions are evaluated on the first target. Unity's SerializedProperty
    /// system then handles mixed values across the rest of the selection, as in a default inspector.
    /// </para>
    /// </summary>
    [CanEditMultipleObjects]
    public abstract class JoltEditorBase : UnityEditor.Editor
    {
        // OnInspectorGUI runs every frame the inspector is visible, so field and attribute lookups are cached
        // per target type on first use. A domain reload resets the cache.

        private sealed class TypeMeta
        {
            /// <summary>Full URL of the component's page on this package's documentation site, or null.</summary>
            public string HelpUrl;

            /// <summary>Full URL of the Jolt docs page from [JoltDocs], or null.</summary>
            public string DocsUrl;

            /// <summary>Full URL of the Jolt source file from [JoltSource], or null.</summary>
            public string SourceUrl;

            /// <summary>
            /// Native class names from [JoltWraps], one per class shown in the header. Null without the attribute.
            /// </summary>
            public string[] WrappedClasses;

            /// <summary>Names of inherited fields that [HideInheritedFields] hides on this type.</summary>
            public HashSet<string> HiddenInherited = new();

            /// <summary>Fields that have a show, hide, enable, disable or read-only attribute, by field name.</summary>
            public Dictionary<string, FieldMeta> Fields = new();

            /// <summary>
            /// Field name to the group name from [Group("name")]. Only a lookup, the fields are reordered in
            /// DrawDefaultJoltGUI when it scans the SerializedObject.
            /// </summary>
            public Dictionary<string, string> Groups = new();
        }

        private sealed class FieldMeta
        {
            /// <summary>The FieldInfo on the target type or one of its base classes.</summary>
            public FieldInfo Info;

            /// <summary>The field's [ShowIf], or null.</summary>
            public ShowIfAttribute Show;

            /// <summary>The field's [HideIf], or null.</summary>
            public HideIfAttribute Hide;

            /// <summary>The field's [EnableIf], or null.</summary>
            public EnableIfAttribute Enable;

            /// <summary>The field's [DisableIf], or null.</summary>
            public DisableIfAttribute Disable;

            /// <summary>True when the field has [InspectorReadOnly].</summary>
            public bool ReadOnly;
        }

        private static readonly Dictionary<Type, TypeMeta> Cache = new();

        private const string DocsUrlPrefix = "https://jrouwe.github.io/JoltPhysics/";
        private const string SourceUrlPrefix = "https://github.com/jrouwe/JoltPhysics/tree/master/Jolt/";

        /// <summary>
        /// Opts into Unity's editor repaint loop of about 10 Hz in play mode, so the runtime stats panels update
        /// live without calling <c>Repaint()</c> every frame. 10 Hz is cheap enough not to contend with the physics
        /// step's body locks, even with several inspectors visible.
        ///
        /// <para>Override to return <c>false</c> if a subclass shows no live data, which saves a few repaints per
        /// second. Override to always return <c>true</c> if your inspector needs to redraw in edit mode too.</para>
        /// </summary>
        public override bool RequiresConstantRepaint() => Application.isPlaying;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            DrawJoltHeader();
            EditorGUILayout.Space(4f);
            DrawDefaultJoltGUI();
            DrawAdditionalGUI();

            serializedObject.ApplyModifiedProperties();
        }

        // Scene view drawing. Unity's lookup of an inherited OnSceneGUI is unreliable when the base class has
        // no [CustomEditor] attribute, so each editor subscribes to SceneView.duringSceneGui in OnEnable instead.
        // The subscription lives exactly as long as the editor.

        /// <summary>
        /// Called on every scene view GUI event, Repaint included, while this editor's target is selected,
        /// inside an open <see cref="JoltSceneDraw.Scope"/>. Override to draw shapes, constraints or debug
        /// visuals with <see cref="JoltSceneDraw"/>. Primitives flush when the scope disposes, and events other
        /// than Repaint skip the GPU upload.
        ///
        /// <para>Empty by default, so editors that don't draw in the scene view pay nothing.</para>
        /// </summary>
        protected virtual void DrawSceneOverlay()
        {
        }

        /// <summary>
        /// Checked before <see cref="DrawSceneOverlay"/> runs. Override to skip scene view drawing in some
        /// cases, for example a shape that a decorator sibling draws instead. Returns true by default.
        /// </summary>
        protected virtual bool ShouldDrawSceneOverlay() => true;

        /// <summary>
        /// Subscribes to <see cref="SceneView.duringSceneGui"/> so <see cref="DrawSceneOverlay"/> runs on every
        /// scene view repaint. Derived editors with their own enable logic should override this and call
        /// <c>base.OnEnable()</c> first, or scene view drawing won't run for that editor.
        /// </summary>
        protected virtual void OnEnable()
        {
            SceneView.duringSceneGui += SceneGuiBroadcast;
        }

        /// <summary>Unsubscribes what <see cref="OnEnable"/> subscribed when the editor is destroyed.</summary>
        protected virtual void OnDisable()
        {
            SceneView.duringSceneGui -= SceneGuiBroadcast;
        }

        private void SceneGuiBroadcast(SceneView sv)
        {
            if (!target) return;

            if (!ShouldDrawSceneOverlay()) return;

            using (JoltSceneDraw.Begin())
            {
                DrawSceneOverlay();
            }
        }

        /// <summary>
        /// Draws the black title bar at the top of the inspector. Safe to call from a fully custom
        /// <see cref="OnInspectorGUI"/> override.
        ///
        /// <para>The component name is on the top line in bold, with each wrapped native class name on its own
        /// line below in a smaller, dimmer font. On the right are the Help, Jolt and Source buttons, each left out
        /// when its URL is missing. Help opens the component's page on this package's documentation site, Jolt opens
        /// the Jolt docs page of the native class and Source opens its C++ source.</para>
        /// </summary>
        protected void DrawJoltHeader()
        {
            TypeMeta meta = GetMeta(target.GetType());

            int classCount = meta.WrappedClasses?.Length ?? 0;
            bool hasHelp = !string.IsNullOrEmpty(meta.HelpUrl);
            bool hasDocs = !string.IsNullOrEmpty(meta.DocsUrl);
            bool hasSource = !string.IsNullOrEmpty(meta.SourceUrl);
            int buttonCount = (hasHelp ? 1 : 0) + (hasDocs ? 1 : 0) + (hasSource ? 1 : 0);

            // Header geometry, computed per draw so the band fits the number of class names.
            const float titleHeight = 18f;
            const float classLineHeight = 13f;
            const float titleToClassGap = 2f;
            const float topPad = 4f;
            const float bottomPad = 4f;
            const float buttonHeight = 20f;
            const float buttonGap = 2f;
            const float sidePad = 8f;
            const float buttonWidth = 64f;
            const float minHeight = 38f; // Keeps the header from collapsing.

            float contentHeight = topPad + titleHeight
                                  + (classCount > 0 ? titleToClassGap + classCount * classLineHeight : 0f)
                                  + bottomPad;

            float buttonsHeight = buttonCount > 0
                ? buttonCount * buttonHeight + (buttonCount - 1) * buttonGap + topPad + bottomPad
                : 0f;

            float headerHeight = Mathf.Max(minHeight, Mathf.Max(contentHeight, buttonsHeight));

            Rect rect = GUILayoutUtility.GetRect(0f, headerHeight, GUILayout.ExpandWidth(true));

            // Black background with a thin accent strip at the bottom.
            EditorGUI.DrawRect(rect, new Color(0.08f, 0.08f, 0.09f, 1f));
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), new Color(0.95f, 0.6f, 0.1f, 0.8f));

            float labelLeft = rect.x + sidePad;
            float labelRight = rect.xMax - sidePad - (buttonCount > 0 ? buttonWidth + sidePad : 0f);
            float labelWidth = labelRight - labelLeft;

            GUIStyle titleStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                normal = { textColor = Color.white },
                fontSize = 13,
                alignment = TextAnchor.MiddleLeft,
            };

            GUIStyle classStyle = new GUIStyle(EditorStyles.miniLabel)
            {
                normal = { textColor = new Color(0.75f, 0.75f, 0.78f) },
                fontSize = 10,
                alignment = TextAnchor.MiddleLeft,
            };

            Rect titleRect = new Rect(labelLeft, rect.y + topPad, labelWidth, titleHeight);
            GUI.Label(titleRect, GetDisplayName(target.GetType()), titleStyle);

            if (classCount > 0)
            {
                float y = titleRect.yMax + titleToClassGap;
                for (int i = 0; i < classCount; i++)
                {
                    Rect classRect = new Rect(labelLeft, y, labelWidth, classLineHeight);
                    GUI.Label(classRect, meta.WrappedClasses[i], classStyle);
                    y += classLineHeight;
                }
            }
            /*else
            {
                Rect classRect = new Rect(labelLeft, titleRect.yMax + titleToClassGap, labelWidth, classLineHeight);
                GUI.Label(classRect, "Jolt Physics", classStyle);
            }*/

            // Button column on the right, centered vertically in the header band.
            if (buttonCount > 0)
            {
                float buttonsTotal = buttonCount * buttonHeight + (buttonCount - 1) * buttonGap;
                float buttonsTop = rect.y + (rect.height - buttonsTotal) * 0.5f;
                float buttonX = rect.xMax - sidePad - buttonWidth;
                int buttonIndex = 0;

                GUIStyle buttonStyle = new GUIStyle(EditorStyles.miniButton)
                {
                    fontSize = 10,
                    fontStyle = FontStyle.Bold,
                };

                if (hasHelp)
                {
                    Rect btn = new Rect(buttonX, buttonsTop + buttonIndex * (buttonHeight + buttonGap), buttonWidth, buttonHeight);
                    if (GUI.Button(btn, new GUIContent("Help ↗", "Open the page for this component in the Jolt Physics for Unity docs"), buttonStyle))
                        Application.OpenURL(meta.HelpUrl);

                    buttonIndex++;
                }

                if (hasDocs)
                {
                    Rect btn = new Rect(buttonX, buttonsTop + buttonIndex * (buttonHeight + buttonGap), buttonWidth, buttonHeight);
                    if (GUI.Button(btn, new GUIContent("Jolt ↗", "Open the Jolt Physics docs page for the native class"), buttonStyle))
                        Application.OpenURL(meta.DocsUrl);

                    buttonIndex++;
                }

                if (hasSource)
                {
                    Rect btn = new Rect(buttonX, buttonsTop + buttonIndex * (buttonHeight + buttonGap), buttonWidth, buttonHeight);
                    if (GUI.Button(btn, new GUIContent("Source ↗", "Open the C++ source on GitHub"), buttonStyle))
                        Application.OpenURL(meta.SourceUrl);

                    buttonIndex++;
                }
            }

            DrawHeaderExtras(rect);
        }

        /// <summary>Override to draw extra controls such as status text or small toggles inside the header rect.</summary>
        protected virtual void DrawHeaderExtras(Rect headerRect) { }

        /// <summary>Override to draw extra controls below the default field list.</summary>
        protected virtual void DrawAdditionalGUI() { }

        /// <summary>
        /// Draws the serialized properties, honoring the visibility and enable attributes,
        /// <see cref="HideInheritedFieldsAttribute"/> and <see cref="GroupAttribute"/>. Works like
        /// <c>DrawDefaultInspector</c> with attribute filtering and grouping across the class hierarchy.
        /// Override <see cref="ShouldHide"/> to add inspector rules on top of the attributes.
        ///
        /// <para>Serialized properties with the same <c>[Group("name")]</c> are drawn together under one bold,
        /// underlined header. The group sits where its first field is declared, and the later members are pulled
        /// up under that header. Ungrouped fields stay where they are.</para>
        /// </summary>
        protected void DrawDefaultJoltGUI()
        {
            TypeMeta meta = GetMeta(target.GetType());

            // Copy all visible serialized properties first, so grouped fields can be reordered. NextVisible moves
            // a single cursor that can't easily go back.
            List<SerializedProperty> properties = new();
            SerializedProperty iter = serializedObject.GetIterator();

            if (iter.NextVisible(enterChildren: true))
            {
                do
                {
                    properties.Add(iter.Copy());
                }
                while (iter.NextVisible(enterChildren: false));
            }

            HashSet<int> rendered = new();
            for (int i = 0; i < properties.Count; i++)
            {
                if (rendered.Contains(i))
                    continue;

                SerializedProperty prop = properties[i];

                if (prop.name == "m_Script")
                {
                    using (new EditorGUI.DisabledScope(true))
                        EditorGUILayout.PropertyField(prop);

                    rendered.Add(i);
                    continue;
                }

                if (meta.HiddenInherited.Contains(prop.name))
                {
                    rendered.Add(i);
                    continue;
                }

                // For a grouped field, draw the header once and pull every other member of the group up here.
                if (meta.Groups.TryGetValue(prop.name, out string groupName) && !string.IsNullOrEmpty(groupName))
                {
                    DrawGroupHeader(groupName);

                    for (int j = i; j < properties.Count; j++)
                    {
                        if (rendered.Contains(j))
                            continue;

                        SerializedProperty member = properties[j];
                        if (!meta.Groups.TryGetValue(member.name, out string memberGroup) || memberGroup != groupName)
                            continue;

                        TryRenderProperty(meta, member);
                        rendered.Add(j);
                    }

                    continue;
                }

                TryRenderProperty(meta, prop);
                rendered.Add(i);
            }
        }

        /// <summary>Draws a single property, honoring ShowIf, HideIf, EnableIf, DisableIf, ReadOnly and ShouldHide.</summary>
        private void TryRenderProperty(TypeMeta meta, SerializedProperty property)
        {
            meta.Fields.TryGetValue(property.name, out FieldMeta fieldMeta);

            if (!IsVisible(fieldMeta, target) || ShouldHide(property))
                return;

            bool enabled = IsEnabled(fieldMeta, target);
            using (new EditorGUI.DisabledScope(!enabled))
                EditorGUILayout.PropertyField(property, includeChildren: true);
        }

        /// <summary>
        /// Draws a group header as a bold label underlined across the full inspector width. It is a little larger
        /// than Unity's <see cref="HeaderAttribute"/> styling, so a group reads as a stronger section break.
        /// </summary>
        private static void DrawGroupHeader(string name)
        {
            EditorGUILayout.Space(8f);

            GUIStyle headerStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleLeft,
            };

            Rect rect = GUILayoutUtility.GetRect(new GUIContent(name), headerStyle, GUILayout.ExpandWidth(true));
            GUI.Label(rect, name, headerStyle);

            // Underline at the bottom of the label rect. Using the rect Unity gave keeps it in line with indents
            // and foldout offsets instead of running past the inspector edge.
            Rect underline = new Rect(rect.x, rect.yMax - 1f, rect.width, 1f);
            EditorGUI.DrawRect(underline, new Color(0.5f, 0.5f, 0.5f, 0.6f));

            EditorGUILayout.Space(2f);
        }

        /// <summary>
        /// Override to add hiding rules that depend on context the attributes can't express, such as hiding a
        /// field when the GameObject has no MeshFilter. Return true to hide, or false to leave it to the attributes.
        /// </summary>
        protected virtual bool ShouldHide(SerializedProperty property) => false;

        private static bool IsVisible(FieldMeta fieldMeta, UnityEngine.Object targetInstance)
        {
            if (fieldMeta == null) return true;

            if (fieldMeta.Show != null && !Matches(fieldMeta.Show.FieldName, fieldMeta.Show.HasExpectedValue, fieldMeta.Show.ExpectedValue, targetInstance))
                return false;

            if (fieldMeta.Hide != null && Matches(fieldMeta.Hide.FieldName, fieldMeta.Hide.HasExpectedValue, fieldMeta.Hide.ExpectedValue, targetInstance))
                return false;

            return true;
        }

        private static bool IsEnabled(FieldMeta fieldMeta, UnityEngine.Object targetInstance)
        {
            if (fieldMeta == null) return true;

            if (fieldMeta.ReadOnly) return false;

            if (fieldMeta.Enable != null && !Matches(fieldMeta.Enable.FieldName, fieldMeta.Enable.HasExpectedValue, fieldMeta.Enable.ExpectedValue, targetInstance))
                return false;

            if (fieldMeta.Disable != null && Matches(fieldMeta.Disable.FieldName, fieldMeta.Disable.HasExpectedValue, fieldMeta.Disable.ExpectedValue, targetInstance))
                return false;

            return true;
        }

        /// <summary>
        /// Evaluates a condition. Looks up <paramref name="siblingFieldName"/> on the target with reflection and
        /// compares it to <paramref name="expectedValue"/>, or checks that it is truthy when no value was given.
        /// </summary>
        private static bool Matches(string siblingFieldName, bool hasExpectedValue, object expectedValue, UnityEngine.Object targetInstance)
        {
            FieldInfo sibling = GetFieldInHierarchy(targetInstance.GetType(), siblingFieldName);
            if (sibling == null)
                return false; // A bad field name fails closed, so the field stays hidden or disabled and the typo shows.

            object value = sibling.GetValue(targetInstance);
            if (!hasExpectedValue)
                return IsTruthy(value);

            if (value == null)
                return expectedValue == null;

            if (expectedValue == null)
                return false;

            // Some compilers pass enum attribute arguments as their underlying integer. Both sides are converted to
            // long, so [ShowIf("mode", MyEnum.Foo)] matches whether the value is boxed as the enum or as an int.
            if (value.GetType().IsEnum || expectedValue.GetType().IsEnum)
            {
                long valueLong = value is IConvertible ? Convert.ToInt64(value) : 0L;
                long expectedLong = expectedValue is IConvertible ? Convert.ToInt64(expectedValue) : 0L;
                return valueLong == expectedLong;
            }

            return value.Equals(expectedValue);
        }

        private static bool IsTruthy(object value)
        {
            switch (value)
            {
                case null: return false;
                case bool b: return b;
                case sbyte n: return n != 0;
                case byte n: return n != 0;
                case short n: return n != 0;
                case ushort n: return n != 0;
                case int n: return n != 0;
                case uint n: return n != 0;
                case long n: return n != 0;
                case ulong n: return n != 0;
                case float n: return n != 0f;
                case double n: return n != 0.0;
                case string s: return !string.IsNullOrEmpty(s);
                case UnityEngine.Object o: return o; // Honors Unity's destroyed object check.
                default:
                    if (value.GetType().IsEnum)
                        return Convert.ToInt64(value) != 0L;

                    return true; // Any other non-null value is truthy.
            }
        }

        private static TypeMeta GetMeta(Type type)
        {
            if (Cache.TryGetValue(type, out TypeMeta meta))
                return meta;

            meta = new TypeMeta();

            // Components and assets open their Component reference page, which their [HelpURL] names. Other types of
            // the package open their API page. Types outside the package have no page on the documentation site.
            HelpURLAttribute help = (HelpURLAttribute)Attribute.GetCustomAttribute(type, typeof(HelpURLAttribute), inherit: false);
            if (help != null && type.Assembly == typeof(JoltDocumentation).Assembly)
                meta.HelpUrl = help.URL;
            else if (type.Assembly == typeof(JoltDocumentation).Assembly)
                meta.HelpUrl = JoltDocumentation.GetApiPageUrl(type);

            JoltDocsAttribute docs = (JoltDocsAttribute)Attribute.GetCustomAttribute(type, typeof(JoltDocsAttribute));
            if (docs != null && !string.IsNullOrEmpty(docs.Path))
                meta.DocsUrl = DocsUrlPrefix + docs.Path;

            JoltSourceAttribute source = (JoltSourceAttribute)Attribute.GetCustomAttribute(type, typeof(JoltSourceAttribute));
            if (source != null && !string.IsNullOrEmpty(source.Path))
                meta.SourceUrl = SourceUrlPrefix + source.Path;

            JoltWrapsAttribute wraps = (JoltWrapsAttribute)Attribute.GetCustomAttribute(type, typeof(JoltWrapsAttribute));
            if (wraps is { NativeClassNames: { Length: > 0 } })
                meta.WrappedClasses = wraps.NativeClassNames;

            // HideInheritedFields allows multiple instances, so all of them are combined.
            object[] hideAttrs = type.GetCustomAttributes(typeof(HideInheritedFieldsAttribute), inherit: true);
            foreach (object o in hideAttrs)
            {
                HideInheritedFieldsAttribute h = (HideInheritedFieldsAttribute)o;
                foreach (string name in h.FieldNames)
                    if (!string.IsNullOrEmpty(name))
                        meta.HiddenInherited.Add(name);
            }

            // Walk the type hierarchy and gather every instance field with one of the visibility attributes. The
            // walk is done by hand rather than with FlattenHierarchy so private base class fields are found too.
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            Type cursor = type;
            while (cursor != null && cursor != typeof(UnityEngine.Object) && cursor != typeof(object))
            {
                foreach (FieldInfo fi in cursor.GetFields(flags))
                {
                    ShowIfAttribute show = (ShowIfAttribute)Attribute.GetCustomAttribute(fi, typeof(ShowIfAttribute));
                    HideIfAttribute hide = (HideIfAttribute)Attribute.GetCustomAttribute(fi, typeof(HideIfAttribute));
                    EnableIfAttribute enableAttr = (EnableIfAttribute)Attribute.GetCustomAttribute(fi, typeof(EnableIfAttribute));
                    DisableIfAttribute disable = (DisableIfAttribute)Attribute.GetCustomAttribute(fi, typeof(DisableIfAttribute));
                    InspectorReadOnlyAttribute readOnly = (InspectorReadOnlyAttribute)Attribute.GetCustomAttribute(fi, typeof(InspectorReadOnlyAttribute));
                    GroupAttribute group = (GroupAttribute)Attribute.GetCustomAttribute(fi, typeof(GroupAttribute));

                    // Group membership is recorded on its own, since most grouped fields have no condition attributes.
                    if (group != null && !string.IsNullOrEmpty(group.Name) && !meta.Groups.ContainsKey(fi.Name))
                        meta.Groups[fi.Name] = group.Name;

                    if (show == null && hide == null && enableAttr == null && disable == null && readOnly == null)
                        continue;

                    // The walk goes from the most derived type down, so the first declaration found wins.
                    if (meta.Fields.ContainsKey(fi.Name))
                        continue;

                    meta.Fields[fi.Name] = new FieldMeta
                    {
                        Info = fi,
                        Show = show,
                        Hide = hide,
                        Enable = enableAttr,
                        Disable = disable,
                        ReadOnly = readOnly != null,
                    };
                }

                cursor = cursor.BaseType;
            }

            Cache[type] = meta;
            return meta;
        }

        private static FieldInfo GetFieldInHierarchy(Type type, string fieldName)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            Type cursor = type;
            while (cursor != null && cursor != typeof(UnityEngine.Object) && cursor != typeof(object))
            {
                FieldInfo fi = cursor.GetField(fieldName, flags);
                if (fi != null)
                    return fi;

                cursor = cursor.BaseType;
            }

            return null;
        }

        private static string GetDisplayName(Type type)
        {
            return ObjectNames.NicifyVariableName(type.Name);
        }
    }
}
