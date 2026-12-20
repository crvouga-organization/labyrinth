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
    // Keep the two runtime shaders reachable when the startup scene is empty.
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
            pipeline.msaaSampleCount = web ? 1 : 2;
            pipeline.supportsHDR = !web;
            pipeline.mainLightShadowmapResolution = web ? 1024 : 2048;
            pipeline.additionalLightsShadowmapResolution = 1024;
            // No Web material samples scene depth. Keep depth testing but
            // don't force a full-screen copy or an extra geometry prepass.
            pipeline.supportsCameraDepthTexture = !web;
            AssetDatabase.CreateAsset(pipeline, Generated + "/Harbor.asset");
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;

            MaterialAsset("LabyrinthDistrict", "Labyrinth/Tide and Timber", true);
            MaterialAsset("LabyrinthSky", "Labyrinth/High Water Sky", false);
            if (!AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(
                    "Assets/Labyrinth/Player/Resources/Labyrinth/Tideglass.tss"))
                throw new BuildFailedException("Missing desktop theme.");
            AssetDatabase.SaveAssets();
            if (GraphicsSettings.defaultRenderPipeline != pipeline ||
                QualitySettings.renderPipeline != pipeline ||
                EditorGraphicsSettings.GetRenderPipelineGlobalSettingsAsset<UniversalRenderPipeline>() != globals ||
                pipeline.rendererDataList.Length != 1 || pipeline.rendererDataList[0] != renderer ||
                !pipeline.supportsMainLightShadows)
                throw new BuildFailedException("Incomplete URP settings or missing main light shadows.");
        }

        static void MaterialAsset(string resource, string name, bool instancing)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(
                $"Assets/Labyrinth/Rendering/Resources/{resource}.shader");
            if (!shader || shader.name != name || ShaderUtil.ShaderHasError(shader))
                throw new BuildFailedException($"Missing or invalid shader {name}.");
            var material = new Material(shader) { enableInstancing = instancing };
            AssetDatabase.CreateAsset(material, $"{Generated}/Resources/Labyrinth/{resource}.mat");
            if (!material.HasProperty("_Clouds") || !material.HasProperty("_Weather") ||
                (instancing && (!material.HasProperty("_Glazes") || !material.HasProperty("_GlazeRoughness") ||
                                !material.HasProperty("_Pigments") || !material.HasProperty("_Cutouts") ||
                                !material.HasProperty("_Cull"))))
                throw new BuildFailedException($"Incomplete material bindings on {name}.");
        }
    }
}
