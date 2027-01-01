using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
#endif

namespace Jolt.Physics.Examples
{
    /// <summary>
    /// Lets the example scenes render in any render pipeline. The scenes are built in a URP project, so their renderers
    /// and terrains point at URP's default materials. In a built-in or HDRP project those materials are missing or
    /// their shader has nothing that pipeline can draw, and the objects show up magenta. When the scene loads, this
    /// gives every such renderer and terrain the default material of the pipeline in use. Colors come from
    /// <see cref="ExampleTint"/> and other property block scripts that set both <c>_BaseColor</c> and <c>_Color</c>, so
    /// they survive the swap.
    /// Materials the pipeline can draw are left alone, so in a URP project nothing changes.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(-10000)]
    [AddComponentMenu("Jolt/Examples/Example Pipeline Materials")]
    public class ExamplePipelineMaterials : MonoBehaviour
    {
        private static Material _fallbackMaterial;
        private static Material _fallbackTerrainMaterial;

        private void OnEnable() => Apply(gameObject.scene);

        /// <summary>
        /// Gives every renderer and terrain in <paramref name="scene"/> whose material the active render pipeline cannot
        /// draw that pipeline's default material instead. Returns how many material slots and terrains it changed.
        /// </summary>
        public static int Apply(Scene scene)
        {
            if (!scene.IsValid())
                return 0;

            string pipelineTag = ActivePipelineTag();
            Material material = null;
            int changed = 0;

            // Found by type, because the scene is still loading while OnEnable runs and has no root objects yet.
            foreach (Renderer r in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (r.gameObject.scene != scene)
                    continue;

                Material[] materials = r.sharedMaterials;
                bool replace = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (CanDraw(materials[i], pipelineTag))
                        continue;

                    if (!material)
                        material = DefaultMaterial();

                    if (!material)
                        return changed;

                    materials[i] = material;
                    replace = true;
                    changed++;
                }

                if (replace)
                    r.sharedMaterials = materials;
            }

            foreach (Terrain terrain in FindObjectsByType<Terrain>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (terrain.gameObject.scene != scene)
                    continue;

                // An empty template renders magenta in the built-in pipeline too, so it gets the default as well.
                Material template = terrain.materialTemplate;
                if (CanDraw(template, pipelineTag))
                    continue;

                Material terrainMaterial = DefaultTerrainMaterial();
                if (terrainMaterial == template)
                    continue;

                terrain.materialTemplate = terrainMaterial;
                changed++;
            }

            return changed;
        }

        /// <summary>
        /// True when <paramref name="material"/> has a shader with a subshader for the pipeline whose shader tag is
        /// <paramref name="pipelineTag"/>. The built-in pipeline has an empty tag and draws only untagged subshaders.
        /// Scriptable pipelines draw untagged subshaders too.
        /// </summary>
        public static bool CanDraw(Material material, string pipelineTag)
        {
            if (!material)
                return false;

            Shader shader = material.shader;
            if (!shader || shader.name == "Hidden/InternalErrorShader")
                return false;

            // Made here because Unity does not allow tag IDs in static initializers of a MonoBehaviour.
            ShaderTagId tagId = new("RenderPipeline");
            for (int i = 0; i < shader.subshaderCount; i++)
            {
                string tag = shader.FindSubshaderTagValue(i, tagId).name;
                if (string.IsNullOrEmpty(tag) || tag == pipelineTag)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// The shader tag of the active render pipeline, for example UniversalPipeline or HDRenderPipeline. Empty for
        /// the built-in pipeline.
        /// </summary>
        public static string ActivePipelineTag()
        {
            RenderPipelineAsset pipeline = GraphicsSettings.currentRenderPipeline;
            return pipeline ? pipeline.renderPipelineShaderTag ?? "" : "";
        }

        private static Material DefaultMaterial()
        {
            RenderPipelineAsset pipeline = GraphicsSettings.currentRenderPipeline;
            if (pipeline)
            {
                // URP and HDRP only return their default material in the Editor. Builds have it baked in by the scene
                // processor below, and the default shader is the fallback.
                Material material = pipeline.defaultMaterial;
                return material ? material : Fallback(ref _fallbackMaterial, pipeline.defaultShader);
            }

#if UNITY_EDITOR
            Material builtIn = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Material.mat");
            if (builtIn)
                return builtIn;
#endif

            Shader standard = Shader.Find("Standard");
            return Fallback(ref _fallbackMaterial, standard ? standard : Shader.Find("Legacy Shaders/Diffuse"));
        }

        private static Material DefaultTerrainMaterial()
        {
            RenderPipelineAsset pipeline = GraphicsSettings.currentRenderPipeline;
            if (pipeline)
                return pipeline.defaultTerrainMaterial;

#if UNITY_EDITOR
            Material builtIn = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Terrain-Standard.mat");
            if (builtIn)
                return builtIn;
#endif

            return Fallback(ref _fallbackTerrainMaterial, Shader.Find("Nature/Terrain/Standard"));
        }

        private static Material Fallback(ref Material cached, Shader shader)
        {
            if (!shader)
                return null;

            if (!cached || cached.shader != shader)
                cached = new Material(shader) { name = "Example Default " + shader.name, hideFlags = HideFlags.DontSave };

            return cached;
        }

#if UNITY_EDITOR
        // Swaps the materials while a build processes each scene, so players get the same Editor-only default
        // materials and their shaders are included in the build.
        private sealed class BuildProcessor : IProcessSceneWithReport
        {
            public int callbackOrder => 0;

            public void OnProcessScene(Scene scene, BuildReport report)
            {
                if (report == null)
                    return;

                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    if (root.GetComponentInChildren<ExamplePipelineMaterials>(true))
                    {
                        Apply(scene);
                        return;
                    }
                }
            }
        }
#endif
    }
}
