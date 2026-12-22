using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Labyrinth.Rendering
{
    // Lay down the depth of everything solid before colouring any of it. The
    // browser otherwise shades walls hidden behind nearer walls. URP switches
    // its own version off on the Web, where it needs the two depths to match
    // exactly. This one stands a little behind and keeps the usual comparison,
    // so rounding can never open a hole. Trees take part with a pass of their
    // own, since a crown is several sprays deep and only its front is worth
    // lighting. Near trees are lit where the depth is equal, which holds because
    // both of their passes run one vertex program. Leaves of the built world
    // stay out: too few of them overlap.
    internal sealed class SceneDepth : ScriptableRenderPass, IDisposable
    {
        internal const string Tag = "LabyrinthSolid";
        static readonly ShaderTagId Solid = new ShaderTagId(Tag);
        readonly Camera camera;

        sealed class Work { internal RendererListHandle List; }

        internal SceneDepth(Camera camera)
        {
            this.camera = camera;
            renderPassEvent = RenderPassEvent.BeforeRenderingOpaques;
            // At full size URP would draw straight into the page's canvas. That has
            // one sample to a pixel whatever the quality asks for: edges stay hard,
            // and leaves, which are cut out by coverage, tear open.
            requiresIntermediateTexture = true;
            RenderPipelineManager.beginCameraRendering += Enqueue;
        }

        void Enqueue(ScriptableRenderContext context, Camera next)
        {
            if (next == camera) next.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(this);
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var rendering = frame.Get<UniversalRenderingData>();
            var view = frame.Get<UniversalCameraData>();
            var targets = frame.Get<UniversalResourceData>();
            var draw = RenderingUtils.CreateDrawingSettings(Solid, rendering, view,
                frame.Get<UniversalLightData>(), SortingCriteria.CommonOpaque);
            draw.perObjectData = PerObjectData.None;
            using var builder = graph.AddRasterRenderPass<Work>("Solid depth", out var work);
            work.List = graph.CreateRendererList(new RendererListParams(rendering.cullResults, draw,
                new FilteringSettings(RenderQueueRange.opaque)));
            builder.UseRendererList(work.List);
            // Keep the colour target bound too. A change of target would make
            // a tile-based GPU store the depth and read it back.
            builder.SetRenderAttachment(targets.activeColorTexture, 0);
            builder.SetRenderAttachmentDepth(targets.activeDepthTexture, AccessFlags.ReadWrite);
            builder.SetRenderFunc(static (Work work, RasterGraphContext context) =>
                context.cmd.DrawRendererList(work.List));
        }

        public void Dispose() => RenderPipelineManager.beginCameraRendering -= Enqueue;
    }
}
