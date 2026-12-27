using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Labyrinth.Rendering
{
    // On the Web the last copy puts the scene on the full-size canvas.
    // Take over that copy only while Auto needs a much smaller scene.
    // The overlay and the browser's colour conversion still follow it.
    internal sealed class SceneResolve : ScriptableRenderPass, IDisposable
    {
        static readonly int Reduction = Shader.PropertyToID("_LabResolve");
        readonly Camera camera;
        readonly Material material = DistrictView.MakeMaterial("LabyrinthResolve");
        bool active;

        sealed class Work
        {
            internal TextureHandle Scene, Canvas;
            internal Material Material;
        }

        // This pass uses the vertex ID of a full-screen triangle. The
        // variant collection can leave it unlinked until Auto first
        // shrinks the scene. Issue the real draw on a private target.
        internal static void WarmUp()
        {
            var copy = Resources.Load<Material>("Labyrinth/LabyrinthResolve");
            var properties = new MaterialPropertyBlock();
            properties.SetTexture("_BlitTexture", Texture2D.blackTexture);
            properties.SetVector("_BlitScaleBias", new Vector4(1, 1, 0, 0));
            properties.SetFloat(Reduction, 1);
            var target = RenderTexture.GetTemporary(4, 2, 0);
            try
            {
                using var draw = new CommandBuffer { name = "Warm scene copy" };
                draw.SetRenderTarget(target);
                draw.DrawProcedural(Matrix4x4.identity, copy, 0, MeshTopology.Triangles, 3, 1, properties);
                Graphics.ExecuteCommandBuffer(draw);
            }
            finally { RenderTexture.ReleaseTemporary(target); }
        }

        internal SceneResolve(Camera camera)
        {
            this.camera = camera;
            renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
            RenderPipelineManager.beginCameraRendering += Enqueue;
        }

        internal void Fit(float scale)
        {
            active = scale <= .875f;
            // One unit at half size. The two coarser steps need less
            // high-frequency contrast as the camera moves.
            if (active) material.SetFloat(Reduction, Mathf.Min(1.25f, 2 * (1 - scale)));
        }

        void Enqueue(ScriptableRenderContext context, Camera next)
        {
            if (active && next == camera && !next.targetTexture)
                next.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(this);
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var targets = frame.Get<UniversalResourceData>();
            var view = frame.Get<UniversalCameraData>();
            if (targets.isActiveTargetBackBuffer || !view.resolveFinalTarget || !view.isDefaultViewport ||
                view.isHdrEnabled || view.postProcessEnabled || view.renderScale >= 1) return;

            using (var builder = graph.AddRasterRenderPass<Work>("Scene to canvas", out var work))
            {
                work.Scene = targets.activeColorTexture;
                work.Canvas = targets.backBufferColor;
                work.Material = material;
                builder.UseTexture(work.Scene);
                builder.SetRenderAttachment(work.Canvas, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc(static (Work work, RasterGraphContext context) =>
                {
                    RTHandle source = work.Scene;
                    Vector4 size = source.useScaling ? source.rtHandleProperties.rtHandleScale : Vector4.one;
                    bool flip = context.GetTextureUVOrigin(work.Scene) != context.GetTextureUVOrigin(work.Canvas);
                    Vector4 region = new Vector4(size.x, flip ? -size.y : size.y, 0, flip ? size.y : 0);
                    Blitter.BlitTexture(context.cmd, source, region, work.Material, 0);
                });
            }
            targets.SwitchActiveTexturesToBackbuffer();
        }

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= Enqueue;
            UnityEngine.Object.Destroy(material);
        }
    }
}
