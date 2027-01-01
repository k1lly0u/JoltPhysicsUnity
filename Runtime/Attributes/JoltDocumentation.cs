using System;

namespace Jolt.Physics
{
    /// <summary>
    /// Addresses of this package's documentation site. The inspector help buttons and the
    /// <see cref="UnityEngine.HelpURLAttribute"/> of each component are built from these, so the site address only
    /// lives here.
    /// </summary>
    public static class JoltDocumentation
    {
        /// <summary>Root address of the documentation site, ending with a slash.</summary>
        public const string SiteUrl = "https://k1lly0u.github.io/JoltPhysicsUnityDocs/";

        /// <summary>Folder of the scripting API pages. A type's page is its full name followed by ".html".</summary>
        public const string ApiUrl = SiteUrl + "api/";

        /// <summary>
        /// Folder of the Component reference pages. A component's page is its class name followed by ".html", and each
        /// component's <see cref="UnityEngine.HelpURLAttribute"/> points there.
        /// </summary>
        public const string ComponentsUrl = SiteUrl + "components/";

        /// <summary>Folder of the manual pages.</summary>
        public const string ManualUrl = SiteUrl + "manual/";

        /// <summary>
        /// Returns the scripting API page of a type, for example
        /// <c>https://k1lly0u.github.io/JoltPhysicsUnityDocs/api/Jolt.Physics.RigidPhysicsBody.html</c>.
        /// Nested types use a dot between the outer and inner name, and generic types end with a dash and their number
        /// of type parameters, the same way the site names its pages.
        /// </summary>
        public static string GetApiPageUrl(Type type)
        {
            if (type == null)
                throw new ArgumentNullException(nameof(type));

            if (type.IsGenericType)
                type = type.GetGenericTypeDefinition();

            string name = type.FullName ?? type.Name;
            return ApiUrl + name.Replace('+', '.').Replace('`', '-') + ".html";
        }

        /// <summary>
        /// Returns the Component reference page of a component or asset, for example
        /// <c>https://k1lly0u.github.io/JoltPhysicsUnityDocs/components/RigidPhysicsBody.html</c>. Only the package's
        /// components and assets have one. For any other type use <see cref="GetApiPageUrl"/>.
        /// </summary>
        public static string GetComponentPageUrl(Type type)
        {
            if (type == null)
                throw new ArgumentNullException(nameof(type));

            return ComponentsUrl + type.Name + ".html";
        }
    }
}
