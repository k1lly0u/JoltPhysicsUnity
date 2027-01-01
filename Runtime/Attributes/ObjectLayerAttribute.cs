using System;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Put this on an integer field that holds a Jolt object layer index. The Inspector then shows it as a dropdown
    /// of the object layers defined in the active <see cref="Configuration.JoltConfiguration"/>, much like Unity's
    /// layer field.
    /// </summary>
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = false)]
    public class ObjectLayerAttribute : PropertyAttribute
    {
    }

    /// <summary>
    /// Marks an integer field that holds a Jolt broad phase layer index. No custom drawer uses it yet, so the field
    /// still shows as a plain number in the Inspector.
    /// </summary>
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = false)]
    public class BroadphaseLayerAttribute : PropertyAttribute
    {
    }
}