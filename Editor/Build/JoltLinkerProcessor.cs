using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security;
using System.Text;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.UnityLinker;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Keeps the Jolt message methods through managed code stripping. Jolt finds OnJoltCollisionEnter,
    /// OnJoltTriggerEnter, OnJoltControllerColliderHit and the rest by reflection, like Unity messages, so no code
    /// references them. Unity 6000.3's linker happens to keep the non-empty methods of the MonoBehaviours it keeps,
    /// even at High, as checked with an IL2CPP player. This link.xml makes the messages independent of that heuristic.
    /// Before the linker runs it preserves those methods on every MonoBehaviour in the loaded assemblies.
    /// </summary>
    internal sealed class JoltLinkerProcessor : IUnityLinkerProcessor
    {
        /// <summary>
        /// Every message method name that JoltContactDispatch and PhysicsCharacterVirtual.Contacts look up by
        /// reflection.
        /// </summary>
        internal static readonly string[] MessageNames =
        {
            "OnJoltCollisionEnter",
            "OnJoltCollisionStay",
            "OnJoltCollisionExit",
            "OnJoltTriggerEnter",
            "OnJoltTriggerStay",
            "OnJoltTriggerExit",
            "OnJoltControllerColliderHit",
        };

        private const string FileName = "JoltPhysics.MessageMethods.link.xml";

        /// <summary>Order among Unity's linker processors. 0 runs with the default order.</summary>
        public int callbackOrder => 0;

        /// <summary>
        /// Writes the link.xml for this build into the project's Temp folder and returns its path for the linker.
        /// </summary>
        public string GenerateAdditionalLinkXmlFile(BuildReport report, UnityLinkerBuildPipelineData data)
        {
            // The linker's input folder is empty with the incremental build pipeline, so the Editor's loaded
            // assemblies are scanned instead. Entries for assemblies the player does not have are ignored.
            string xml = BuildLinkXml(out int methodCount);

            // The linker reads the file after this returns, so it must outlive the call. Temp is cleared on exit.
            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", "JoltPhysics"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, FileName);
            File.WriteAllText(path, xml, new UTF8Encoding(false));

            if (methodCount > 0)
                Debug.Log($"[Jolt] Preserving {methodCount} Jolt message method(s) from code stripping ({path}).");

            return path;
        }

        /// <summary>
        /// link.xml that keeps every Jolt message method declared on a MonoBehaviour in the loaded assemblies. The
        /// Editor's compiled assemblies are scanned, so a message declared only under <c>#if !UNITY_EDITOR</c> is not
        /// seen. Assemblies are marked ignoreIfMissing, so Editor-only ones do not stop the linker.
        /// </summary>
        internal static string BuildLinkXml(out int methodCount)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public |
                                       BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

            HashSet<string> names = new HashSet<string>(MessageNames, StringComparer.Ordinal);
            SortedDictionary<string, SortedDictionary<string, SortedSet<string>>> perAssembly = new SortedDictionary<string, SortedDictionary<string, SortedSet<string>>>(StringComparer.Ordinal);
            methodCount = 0;

            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.IsDynamic)
                    continue;

                string assemblyName = assembly.GetName().Name;
                if (!CanDeclareMonoBehaviours(assembly))
                    continue;

                foreach (Type type in GetTypesSafe(assembly))
                {
                    if (type is not { IsClass: true } || !typeof(MonoBehaviour).IsAssignableFrom(type))
                        continue;

                    MethodInfo[] methods;
                    try { methods = type.GetMethods(flags); }
                    catch (Exception) { continue; }

                    foreach (MethodInfo method in methods)
                    {
                        if (!names.Contains(method.Name))
                            continue;

                        if (!perAssembly.TryGetValue(assemblyName, out SortedDictionary<string, SortedSet<string>> types))
                            perAssembly[assemblyName] = types = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);

                        string typeName = LinkerTypeName(type);
                        if (!types.TryGetValue(typeName, out SortedSet<string> methodNames))
                            types[typeName] = methodNames = new SortedSet<string>(StringComparer.Ordinal);

                        if (methodNames.Add(method.Name))
                            methodCount++;
                    }
                }
            }

            StringBuilder xml = new StringBuilder();
            xml.AppendLine("<!-- Generated by Jolt.Physics.Editor.JoltLinkerProcessor: Jolt message methods are found by reflection. -->");
            xml.AppendLine("<linker>");
            foreach (KeyValuePair<string, SortedDictionary<string, SortedSet<string>>> assembly in perAssembly)
            {
                xml.Append("  <assembly fullname=\"").Append(SecurityElement.Escape(assembly.Key)).AppendLine("\" ignoreIfMissing=\"1\">");
                foreach (KeyValuePair<string, SortedSet<string>> type in assembly.Value)
                {
                    xml.Append("    <type fullname=\"").Append(SecurityElement.Escape(type.Key)).AppendLine("\" preserve=\"nothing\">");
                    foreach (string method in type.Value)
                        xml.Append("      <method name=\"").Append(method).AppendLine("\" />");

                    xml.AppendLine("    </type>");
                }

                xml.AppendLine("  </assembly>");
            }

            xml.AppendLine("</linker>");
            return xml.ToString();
        }

        // Only assemblies that reference the one defining MonoBehaviour can declare components. This skips the BCL quickly.
        private static readonly string MonoBehaviourAssembly = typeof(MonoBehaviour).Assembly.GetName().Name;

        private static bool CanDeclareMonoBehaviours(Assembly assembly)
        {
            if (assembly.GetName().Name == MonoBehaviourAssembly)
                return false;

            try
            {
                foreach (AssemblyName reference in assembly.GetReferencedAssemblies())
                {
                    if (reference.Name == MonoBehaviourAssembly || reference.Name == "UnityEngine")
                        return true;
                }
            }
            catch (Exception)
            {
                return true;
            }

            return false;
        }

        // The linker names nested types Outer/Inner where reflection uses Outer+Inner.
        private static string LinkerTypeName(Type type) => type.FullName?.Replace('+', '/') ?? type.Name;

        private static IEnumerable<Type> GetTypesSafe(Assembly assembly)
        {
            try { return assembly.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { return ex.Types; }
            catch (Exception) { return Array.Empty<Type>(); }
        }
    }
}
