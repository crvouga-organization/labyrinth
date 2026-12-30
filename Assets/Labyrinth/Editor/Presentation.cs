using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace Labyrinth.Editor
{
    // Keep the runtime shaders reachable when the startup scene is empty.
    // The district owns the per-island copies and all their live bindings.
    static class Presentation
    {
        const string Generated = "Assets/Generated";

        public static void Create()
        {
            // Find the package's settings through the documented pipeline
            // attribute. Do not depend on URP internals or serialized field names.
            var settingsType = TypeCache.GetTypesDerivedFrom<RenderPipelineGlobalSettings>()
                .Single(type => !type.IsAbstract && !type.ContainsGenericParameters &&
                    Attribute.IsDefined(type, typeof(SupportedOnRenderPipelineAttribute)) &&
                    SupportedOnRenderPipelineAttribute.IsTypeSupportedOnRenderPipeline(
                        type, typeof(UniversalRenderPipelineAsset)));
            var globals = (RenderPipelineGlobalSettings)ScriptableObject.CreateInstance(settingsType);
            AssetDatabase.CreateAsset(globals, Generated + "/Globals.asset");
            EditorGraphicsSettings.PopulateRenderPipelineGraphicsSettings(globals);
            globals.Initialize();
            EditorGraphicsSettings.SetRenderPipelineGlobalSettingsAsset<UniversalRenderPipeline>(globals);
            EditorUtility.SetDirty(globals);

            var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
            bool web = EditorUserBuildSettings.activeBuildTarget == BuildTarget.WebGL;
            renderer.renderingMode = web ? RenderingMode.Forward : RenderingMode.ForwardPlus;
            AssetDatabase.CreateAsset(renderer, Generated + "/Renderer.asset");
            var pipeline = UniversalRenderPipelineAsset.Create(renderer);
            pipeline.useSRPBatcher = true;
            pipeline.renderScale = 1f;
            // Leaves are cut out by coverage, which needs the samples.
            // Match the Web player's default scene on the loading page.
            // Otherwise each voyage replaces every multisampled target twice.
            pipeline.msaaSampleCount = web ? 2 : 4;
            // Every surface develops its own colour for the screen.
            pipeline.supportsHDR = false;
            pipeline.mainLightShadowmapResolution = 4096;
            pipeline.additionalLightsShadowmapResolution = 1024;
            // A wall in the market stands in the light of more than four lanterns.
            pipeline.maxAdditionalLightsCount = 8;
            // No material samples scene depth. Keep depth testing but
            // don't force a full-screen copy or an extra geometry prepass.
            pipeline.supportsCameraDepthTexture = false;
            // URP tells the shaders how large the shadow map is only when soft
            // shadows are on, and LabyrinthFrame.hlsl softens the edges itself with
            // that size. There is no public way to turn them on.
            var settings = new SerializedObject(pipeline);
            var soft = settings.FindProperty("m_SoftShadowsSupported") ?? throw new BuildFailedException("Missing URP's soft shadow setting.");
            soft.boolValue = true;
            settings.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(pipeline, Generated + "/Harbor.asset");
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;

            MaterialAsset("LabyrinthDistrict", "Labyrinth/Tide and Timber", true);
            MaterialAsset("LabyrinthTree", "Labyrinth/Tree", true);
            MaterialAsset("LabyrinthFarTree", "Labyrinth/FarTree", false);
            MaterialAsset("LabyrinthSky", "Labyrinth/High Water Sky", false);
            MaterialAsset("LabyrinthDome", "Labyrinth/Dome", false);
            MaterialAsset("LabyrinthGround", "Labyrinth/Ground", false);
            MaterialAsset("LabyrinthSea", "Labyrinth/Sea", false);
            MaterialAsset("LabyrinthCover", "Labyrinth/Cover", true);
            MaterialAsset("LabyrinthRock", "Labyrinth/Rock", true);
            MaterialAsset("LabyrinthPlant", "Labyrinth/Plant", true);
            MaterialAsset("LabyrinthStream", "Labyrinth/Stream", false);
            MaterialAsset("LabyrinthCobble", "Labyrinth/Cobble", false);
            MaterialAsset("LabyrinthSpray", "Labyrinth/Spray", false);
            MaterialAsset("LabyrinthFall", "Labyrinth/Fall", false);
            if (web) MaterialAsset("LabyrinthResolve", "Labyrinth/Resolve", false);
            // Drawn many at a time from a material made in play, so this one only keeps the variant in the build.
            MaterialAsset("LabyrinthAnimal", "Labyrinth/Animal", true);
            MaterialAsset("LabyrinthDust", "Labyrinth/Dust", false);
            MaterialAsset("LabyrinthMantle", "Labyrinth/Mantle", false);
            if (!AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(
                    "Assets/Labyrinth/Player/Resources/Labyrinth/Tideglass.tss"))
                throw new BuildFailedException("Missing desktop theme.");
            AssetDatabase.SaveAssets();
            if (web) Compile("Assets/Labyrinth/Rendering/Resources");
            if (GraphicsSettings.defaultRenderPipeline != pipeline ||
                QualitySettings.renderPipeline != pipeline ||
                EditorGraphicsSettings.GetRenderPipelineGlobalSettingsAsset<UniversalRenderPipeline>() != globals ||
                pipeline.rendererDataList.Length != 1 || pipeline.rendererDataList[0] != renderer ||
                !pipeline.supportsMainLightShadows || !pipeline.supportsSoftShadows)
                throw new BuildFailedException("Incomplete URP settings or missing main light shadows.");
        }

        // Import only skims a shader. What the compiler refuses would otherwise
        // stop the build near its end, so the variants that are drawn most are
        // compiled here, the passes that color the picture first.
        static void Compile(string folder)
        {
            const double most = 60;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var jobs = (from path in AssetDatabase.FindAssets("t:Shader", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath)
                        let shader = AssetDatabase.LoadAssetAtPath<Shader>(path)
                        let sub = ShaderUtil.GetShaderData(shader).GetSubshader(0)
                        from i in Enumerable.Range(0, sub.PassCount)
                        let pass = sub.GetPass(i)
                        where pass.Name != "Depth" // The pipeline is told above to draw no such pass.
                        let known = ShaderUtil.GetPassKeywords(shader, new PassIdentifier(0, (uint)i)).Select(keyword => keyword.name).ToArray()
                        let lit = known.Where(name => name is "_MAIN_LIGHT_SHADOWS_CASCADE" or "_ADDITIONAL_LIGHTS" or "INSTANCING_ON")
                        from lighting in known.Where(name => name == "LABYRINTH_KEY_ONLY").Prepend("")
                        let usual = (lighting == "" ? lit : lit.Append(lighting)).ToArray()
                        from own in known.Where(name => name is "_CUT" or "_FOLIAGE" or "_PLAIN" or "_PLANKS" or "_IRON" or "_PLASTER"
                            or "_PAINTED" or "_CLOTH" or "_LAID" or "_LEAVES" or "_SOLID" or "_TUFTS").Prepend("")
                        orderby i
                        select (path, pass, own, usual)).ToArray();
            int done = 0;
            foreach (var (path, pass, own, usual) in jobs)
            {
                if (clock.Elapsed.TotalSeconds > most) break;
                var variant = pass.CompileVariant(ShaderType.Vertex, own == "" ? usual : usual.Append(own).ToArray(),
                    ShaderCompilerPlatform.GLES3x, BuildTarget.WebGL);
                foreach (var note in variant.Messages)
                    if (note.severity == ShaderCompilerMessageSeverity.Error)
                        throw new BuildFailedException($"{path} {pass.Name} {own}: {note.message} ({note.file}:{note.line})");
                done++;
            }
            Debug.Log($"Compiled {done} of {jobs.Length} shader variants in {clock.Elapsed.TotalSeconds:0} s.");
        }

        static void MaterialAsset(string resource, string name, bool instancing)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(
                $"Assets/Labyrinth/Rendering/Resources/{resource}.shader");
            if (!shader || shader.name != name || ShaderUtil.ShaderHasError(shader))
                throw new BuildFailedException($"Missing or invalid shader {name}.");
            var material = new Material(shader) { enableInstancing = instancing };
            AssetDatabase.CreateAsset(material, $"{Generated}/Resources/Labyrinth/{resource}.mat");
            if (resource == "LabyrinthDistrict" && (!material.HasProperty("_Contacts") || !material.HasProperty("_Cull") || !material.HasProperty("_Coverage")))
                throw new BuildFailedException($"Incomplete material bindings on {name}.");
        }
    }
}
