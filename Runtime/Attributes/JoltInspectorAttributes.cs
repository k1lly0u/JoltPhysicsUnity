using System;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Marks a Jolt component with the filename of its native-class documentation page on <c>https://jrouwe.github.io/JoltPhysics/</c>.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class JoltDocsAttribute : Attribute
    {
        /// <summary>Doc page filename relative to the Jolt docs root, for example <c>"class_soft_body.html"</c>.</summary>
        public string Path { get; }

        /// <summary>Links the component to a page of the Jolt docs.</summary>
        /// <param name="path">Doc page filename relative to the Jolt docs root.</param>
        public JoltDocsAttribute(string path)
        {
            Path = path;
        }
    }

    /// <summary>
    /// Marks a Jolt component with the filename of its source code on <c>https://github.com/jrouwe/JoltPhysics/Jolt/</c>. 
    /// </summary>
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class JoltSourceAttribute : Attribute
    {
        /// <summary>Source page filename relative to the Jolt GitHub.</summary>
        public string Path { get; }

        /// <summary>Links the component to a Jolt source file.</summary>
        /// <param name="path">Source path relative to the Jolt folder of the Jolt repository.</param>
        public JoltSourceAttribute(string path)
        {
            Path = path;
        }
    }

    /// <summary>
    /// Marks a Jolt component with the names of the native Jolt classes it wraps. Rendered in the header bar so users
    /// can see at a glance which C++ type they're configuring, such as <c>"JPH::BoxShape"</c> or <c>"JPH::SoftBody"</c>.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class JoltWrapsAttribute : Attribute
    {
        /// <summary>Display names of the wrapped native Jolt classes, such as <c>"JPH::BoxShape"</c>.</summary>
        public string[] NativeClassNames { get; }

        /// <summary>Names the native Jolt classes the component wraps.</summary>
        public JoltWrapsAttribute(params string[] nativeClassNames)
        {
            NativeClassNames = nativeClassNames;
        }
    }

    /// <summary>
    /// Lists serialized field names declared on a base class that should be hidden from the inspector for this
    /// derived type. Apply it to the derived class so the base type doesn't need to know about its subclasses.
    /// <para>For example, put <c>[HideInheritedFields("friction", "restitution")]</c> on a sensor-only body type
    /// that inherits from a generic body base.</para>
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
    public sealed class HideInheritedFieldsAttribute : Attribute
    {
        /// <summary>Names of the inherited serialized fields to hide. Never null.</summary>
        public string[] FieldNames { get; }

        /// <summary>Hides the named inherited fields in this type's inspector.</summary>
        public HideInheritedFieldsAttribute(params string[] fieldNames)
        {
            FieldNames = fieldNames ?? Array.Empty<string>();
        }
    }

    // Field-level visibility and enable conditions.
    // All four attributes take a sibling field name and an optional expected value. Without a value the sibling must
    // be truthy, meaning a true bool, a non-zero enum or number, or a non-null reference. With a value it must equal
    // that value exactly. The custom inspector resolves these by reflection on the target instance, not through the
    // SerializedProperty graph, so they work the same for bools, enums, ints, strings and reference types.
    // Use ShowIf or HideIf to remove a field from the layout when it is irrelevant. Use EnableIf or DisableIf to keep
    // it visible but greyed out, which is better when the field's value still means something while inactive.

    /// <summary>Show the decorated field only when the sibling field matches the condition.</summary>
    [AttributeUsage(AttributeTargets.Field, Inherited = true, AllowMultiple = false)]
    public sealed class ShowIfAttribute : PropertyAttribute
    {
        /// <summary>Name of the sibling field the condition reads.</summary>
        public string FieldName { get; }

        /// <summary>The value the sibling field must equal. Only used when <see cref="HasExpectedValue"/> is true.</summary>
        public object ExpectedValue { get; }

        /// <summary>
        /// True when the condition compares against <see cref="ExpectedValue"/>, false when it only checks that
        /// the sibling is truthy.
        /// </summary>
        public bool HasExpectedValue { get; }

        /// <summary>
        /// Shows the field only when <paramref name="fieldName"/> is truthy, meaning a true bool, a non-zero enum or number,
        /// or a non-null reference.
        /// </summary>
        public ShowIfAttribute(string fieldName)
        {
            FieldName = fieldName;
            ExpectedValue = null;
            HasExpectedValue = false;
        }

        /// <summary>Shows the field only when <paramref name="fieldName"/> equals <paramref name="expectedValue"/>.</summary>
        public ShowIfAttribute(string fieldName, object expectedValue)
        {
            FieldName = fieldName;
            ExpectedValue = expectedValue;
            HasExpectedValue = true;
        }
    }

    /// <summary>Hide the decorated field when the sibling field matches the condition.</summary>
    [AttributeUsage(AttributeTargets.Field, Inherited = true, AllowMultiple = false)]
    public sealed class HideIfAttribute : PropertyAttribute
    {
        /// <summary>Name of the sibling field the condition reads.</summary>
        public string FieldName { get; }

        /// <summary>The value the sibling field must equal. Only used when <see cref="HasExpectedValue"/> is true.</summary>
        public object ExpectedValue { get; }

        /// <summary>
        /// True when the condition compares against <see cref="ExpectedValue"/>, false when it only checks that
        /// the sibling is truthy.
        /// </summary>
        public bool HasExpectedValue { get; }

        /// <summary>
        /// Hides the field when <paramref name="fieldName"/> is truthy, meaning a true bool, a non-zero enum or number,
        /// or a non-null reference.
        /// </summary>
        public HideIfAttribute(string fieldName)
        {
            FieldName = fieldName;
            ExpectedValue = null;
            HasExpectedValue = false;
        }

        /// <summary>Hides the field when <paramref name="fieldName"/> equals <paramref name="expectedValue"/>.</summary>
        public HideIfAttribute(string fieldName, object expectedValue)
        {
            FieldName = fieldName;
            ExpectedValue = expectedValue;
            HasExpectedValue = true;
        }
    }

    /// <summary>Allow editing the decorated field only when the sibling field matches the condition.</summary>
    [AttributeUsage(AttributeTargets.Field, Inherited = true, AllowMultiple = false)]
    public sealed class EnableIfAttribute : PropertyAttribute
    {
        /// <summary>Name of the sibling field the condition reads.</summary>
        public string FieldName { get; }

        /// <summary>The value the sibling field must equal. Only used when <see cref="HasExpectedValue"/> is true.</summary>
        public object ExpectedValue { get; }

        /// <summary>
        /// True when the condition compares against <see cref="ExpectedValue"/>, false when it only checks that
        /// the sibling is truthy.
        /// </summary>
        public bool HasExpectedValue { get; }

        /// <summary>
        /// Lets the field be edited only when <paramref name="fieldName"/> is truthy, meaning a true bool, a non-zero enum or number,
        /// or a non-null reference.
        /// </summary>
        public EnableIfAttribute(string fieldName)
        {
            FieldName = fieldName;
            ExpectedValue = null;
            HasExpectedValue = false;
        }

        /// <summary>Lets the field be edited only when <paramref name="fieldName"/> equals <paramref name="expectedValue"/>.</summary>
        public EnableIfAttribute(string fieldName, object expectedValue)
        {
            FieldName = fieldName;
            ExpectedValue = expectedValue;
            HasExpectedValue = true;
        }
    }

    /// <summary>Grey out the decorated field when the sibling field matches the condition.</summary>
    [AttributeUsage(AttributeTargets.Field, Inherited = true, AllowMultiple = false)]
    public sealed class DisableIfAttribute : PropertyAttribute
    {
        /// <summary>Name of the sibling field the condition reads.</summary>
        public string FieldName { get; }

        /// <summary>The value the sibling field must equal. Only used when <see cref="HasExpectedValue"/> is true.</summary>
        public object ExpectedValue { get; }

        /// <summary>
        /// True when the condition compares against <see cref="ExpectedValue"/>, false when it only checks that
        /// the sibling is truthy.
        /// </summary>
        public bool HasExpectedValue { get; }

        /// <summary>
        /// Greys the field out when <paramref name="fieldName"/> is truthy, meaning a true bool, a non-zero enum or number,
        /// or a non-null reference.
        /// </summary>
        public DisableIfAttribute(string fieldName)
        {
            FieldName = fieldName;
            ExpectedValue = null;
            HasExpectedValue = false;
        }

        /// <summary>Greys the field out when <paramref name="fieldName"/> equals <paramref name="expectedValue"/>.</summary>
        public DisableIfAttribute(string fieldName, object expectedValue)
        {
            FieldName = fieldName;
            ExpectedValue = expectedValue;
            HasExpectedValue = true;
        }
    }

    /// <summary>Always render the decorated field disabled and read-only. Useful for runtime-only state.</summary>
    [AttributeUsage(AttributeTargets.Field, Inherited = true, AllowMultiple = false)]
    public sealed class InspectorReadOnlyAttribute : PropertyAttribute
    {
    }

    /// <summary>
    /// Assigns the decorated field to a named visual group in the inspector. The custom editor pulls all fields
    /// with the same group name together under a single bold, underlined header, regardless of which class in
    /// the hierarchy declared them.
    /// <para>
    /// Use this instead of <see cref="HeaderAttribute"/> when a base class and a subclass both contribute fields
    /// to the same logical section. For example <c>VehicleWheel</c> declares the suspension geometry and
    /// <c>WheeledVehicleWheel</c> adds caster, king pin, camber and toe. Both sets of fields should appear under a
    /// single "Suspension" header in the inspector.
    /// </para>
    /// <para>
    /// The first grouped field met while iterating the serialized properties in declaration order decides where
    /// the group appears. All other members of that group are pulled up to render directly under the group header
    /// in their original declaration order, most-derived class first and then base classes. That order matches
    /// how Unity surfaces serialized properties.
    /// </para>
    /// <para>Fields without a <see cref="GroupAttribute"/> render in their normal declaration position. Mixing
    /// grouped and ungrouped fields is fine.</para>
    /// </summary>
    [AttributeUsage(AttributeTargets.Field, Inherited = true, AllowMultiple = false)]
    public sealed class GroupAttribute : PropertyAttribute
    {
        /// <summary>The group's header text. Fields with the same name share one header.</summary>
        public string Name { get; }

        /// <summary>Puts the field in the group called <paramref name="name"/>.</summary>
        public GroupAttribute(string name)
        {
            Name = name;
        }
    }
}
