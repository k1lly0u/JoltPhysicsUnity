using System;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Sets serialized fields on Jolt components by name, so editor tools configure them exactly like the inspector
    /// does, with Undo. A missing field is reported instead of throwing, so tools keep working while a component's
    /// fields change.
    /// </summary>
    public sealed class JoltComponentSetup : IDisposable
    {
        private readonly SerializedObject _so;
        private readonly bool _undo;

        /// <summary>Called with "Type.field" when a field does not exist on the component.</summary>
        public static Action<string> MissingField;

        /// <summary>
        /// Starts editing <paramref name="target"/>. With <paramref name="undo"/> the changes are recorded for Undo
        /// when the setup is disposed.
        /// </summary>
        public JoltComponentSetup(Object target, bool undo = true)
        {
            _so = new SerializedObject(target);
            _undo = undo;
        }

        /// <summary>
        /// Same as the constructor, written to read well in a using statement.
        /// <c>using (JoltComponentSetup s = JoltComponentSetup.For(shape))</c> applies the changes at the end of the block.
        /// </summary>
        public static JoltComponentSetup For(Object target, bool undo = true) => new(target, undo);

        /// <summary>
        /// Returns the serialized property at <paramref name="path"/>, or null after reporting it to
        /// <see cref="MissingField"/>.
        /// </summary>
        public SerializedProperty Find(string path)
        {
            SerializedProperty p = _so.FindProperty(path);
            if (p == null)
                MissingField?.Invoke($"{_so.targetObject.GetType().Name}.{path}");

            return p;
        }

        /// <summary>
        /// True when the component has a serialized field at <paramref name="path"/>. Does not report a missing field.
        /// </summary>
        public bool Has(string path) => _so.FindProperty(path) != null;

        /// <summary>Sets a bool field. Returns this setup so calls can be chained.</summary>
        public JoltComponentSetup Set(string path, bool value) { if (Find(path) is { } p) p.boolValue = value; return this; }

        /// <summary>Sets a float field. Returns this setup so calls can be chained.</summary>
        public JoltComponentSetup Set(string path, float value) { if (Find(path) is { } p) p.floatValue = value; return this; }

        /// <summary>Sets an int field, or an enum field by its value. Returns this setup so calls can be chained.</summary>
        public JoltComponentSetup Set(string path, int value) { if (Find(path) is { } p) SetInt(p, value); return this; }

        /// <summary>Sets a uint field. Returns this setup so calls can be chained.</summary>
        public JoltComponentSetup Set(string path, uint value) { if (Find(path) is { } p) p.uintValue = value; return this; }

        /// <summary>Sets a Vector3 field. Returns this setup so calls can be chained.</summary>
        public JoltComponentSetup Set(string path, Vector3 value) { if (Find(path) is { } p) p.vector3Value = value; return this; }

        /// <summary>Sets a Quaternion field. Returns this setup so calls can be chained.</summary>
        public JoltComponentSetup Set(string path, Quaternion value) { if (Find(path) is { } p) p.quaternionValue = value; return this; }

        /// <summary>Sets an object reference field. Returns this setup so calls can be chained.</summary>
        public JoltComponentSetup Set(string path, Object value) { if (Find(path) is { } p) p.objectReferenceValue = value; return this; }

        /// <summary>Sets an enum field by its value. This works for flag enums too.</summary>
        public JoltComponentSetup SetEnum<T>(string path, T value) where T : Enum
        {
            if (Find(path) is { } p)
                p.intValue = Convert.ToInt32(value);

            return this;
        }

        private static void SetInt(SerializedProperty p, int value)
        {
            if (p.propertyType == SerializedPropertyType.Enum)
                p.intValue = value;
            else
                p.longValue = value;
        }

        /// <summary>Applies the changes to the component, with Undo when the setup was created with it.</summary>
        public void Dispose()
        {
            if (_undo)
                _so.ApplyModifiedProperties();
            else
                _so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
