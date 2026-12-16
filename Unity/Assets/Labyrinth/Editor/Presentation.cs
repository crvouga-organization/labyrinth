using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Labyrinth.Editor
{
    // These are build products, never authority inputs. Only the two material
    // resource names below cross the Editor boundary. The runtime owns cameras,
    // lighting, player controls, UI, audio and placement from the loaded chart.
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
            renderer.renderingMode = RenderingMode.ForwardPlus;
            AssetDatabase.CreateAsset(renderer, Generated + "/Renderer.asset");
            var pipeline = UniversalRenderPipelineAsset.Create(renderer);
            pipeline.useSRPBatcher = true;
            pipeline.renderScale = 1f;
            pipeline.msaaSampleCount = 2;
            pipeline.supportsHDR = true;
            pipeline.mainLightShadowmapResolution = 2048;
            pipeline.additionalLightsShadowmapResolution = 1024;
            pipeline.supportsCameraDepthTexture = true;
            AssetDatabase.CreateAsset(pipeline, Generated + "/Harbor.asset");
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;

            // An empty startup scene has no materials for the shader stripper
            // to discover. Keep one actual asset for each runtime material family.
            AssetDatabase.CreateFolder(Generated, "Resources");
            AssetDatabase.CreateFolder(Generated + "/Resources", "Labyrinth");
            MaterialAsset("Lit");
            MaterialAsset("Unlit");
            AssetDatabase.SaveAssets();
            if (GraphicsSettings.defaultRenderPipeline != pipeline ||
                QualitySettings.renderPipeline != pipeline ||
                EditorGraphicsSettings.GetRenderPipelineGlobalSettingsAsset<UniversalRenderPipeline>() != globals ||
                pipeline.rendererDataList.Length != 1 || pipeline.rendererDataList[0] != renderer ||
                !pipeline.supportsMainLightShadows)
                throw new BuildFailedException("Incomplete URP settings or missing main light shadows.");
        }

        static void MaterialAsset(string name)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(
                $"Packages/com.unity.render-pipelines.universal/Shaders/{name}.shader");
            if (!shader || shader.name != "Universal Render Pipeline/" + name)
                throw new BuildFailedException($"Missing URP {name} shader.");
            var material = new Material(shader) { enableInstancing = true };
            AssetDatabase.CreateAsset(material, $"{Generated}/Resources/Labyrinth/{name}.mat");
        }
    }
}
