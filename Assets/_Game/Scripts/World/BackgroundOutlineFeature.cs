using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RendererUtils;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace DeliveryRider
{
    // URP 17 RenderGraph path. A shader-tag mask selects background materials without changing physics layers.
    public sealed class BackgroundOutlineFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader shader;
        private Material material;
        private OutlinePass pass;
        public override void Create()
        {
            CoreUtils.Destroy(material);
            material = shader != null ? CoreUtils.CreateEngineMaterial(shader) : null;
            pass = new OutlinePass { renderPassEvent = RenderPassEvent.BeforeRenderingTransparents };
        }
        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var settings = BackgroundLook.CurrentSettings;
            var camera = renderingData.cameraData;
            if (settings == null || !settings.Enabled || settings.Outline <= 0f || material == null
                || camera.renderType != CameraRenderType.Base || camera.isPreviewCamera
                || camera.cameraType == CameraType.Reflection) return;
            material.SetFloat("_OutlineStrength", settings.Outline);
            pass.Setup(material);
            renderer.EnqueuePass(pass);
        }
        protected override void Dispose(bool disposing) => CoreUtils.Destroy(material);

        private sealed class OutlinePass : ScriptableRenderPass
        {
            private Material material;
            private static readonly int MaskId = Shader.PropertyToID("_BackgroundMask");
            private sealed class MaskData { public RendererListHandle list; }
            private sealed class EdgeData { public TextureHandle source; public Material material; }
            public OutlinePass() => ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal);
            public void Setup(Material value) { material = value; requiresIntermediateTexture = true; }
            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer || !resources.cameraNormalsTexture.IsValid()) return;
                var source = resources.activeColorTexture;
                var descriptor = graph.GetTextureDesc(source);
                descriptor.name = "Background only mask";
                descriptor.colorFormat = GraphicsFormat.R8_UNorm;
                descriptor.depthBufferBits = DepthBits.None;
                descriptor.clearBuffer = true; descriptor.clearColor = Color.black;
                var mask = graph.CreateTexture(descriptor);
                var camera = frameData.Get<UniversalCameraData>();
                var rendering = frameData.Get<UniversalRenderingData>();
                var listDescription = new RendererListDesc(new ShaderTagId("BackgroundMask"), rendering.cullResults, camera.camera)
                { renderQueueRange = RenderQueueRange.opaque, sortingCriteria = SortingCriteria.CommonOpaque, layerMask = -1 };
                using (var builder = graph.AddRasterRenderPass<MaskData>("Mask visible background", out var data))
                {
                    data.list = graph.CreateRendererList(listDescription);
                    builder.UseRendererList(data.list);
                    builder.SetRenderAttachment(mask, 0, AccessFlags.Write);
                    // Read the real opaque depth: foreground actors and existing opaque clouds occlude the mask.
                    builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.Read);
                    builder.SetGlobalTextureAfterPass(mask, MaskId);
                    builder.SetRenderFunc(static (MaskData d, RasterGraphContext context) => context.cmd.DrawRendererList(d.list));
                }
                descriptor = graph.GetTextureDesc(source);
                descriptor.name = "Background outlined color"; descriptor.clearBuffer = false;
                var result = graph.CreateTexture(descriptor);
                using (var builder = graph.AddRasterRenderPass<EdgeData>("Thin background outlines", out var data))
                {
                    data.source = source; data.material = material;
                    builder.UseTexture(source, AccessFlags.Read);
                    builder.UseTexture(mask, AccessFlags.Read);
                    builder.UseTexture(resources.cameraDepthTexture, AccessFlags.Read);
                    builder.UseTexture(resources.cameraNormalsTexture, AccessFlags.Read);
                    builder.SetRenderAttachment(result, 0, AccessFlags.Write);
                    builder.SetRenderFunc(static (EdgeData d, RasterGraphContext context) =>
                        Blitter.BlitTexture(context.cmd, d.source, new Vector4(1f,1f,0f,0f), d.material, 0));
                }
                // Keep URP's camera-stack target intact, including the phone overlay camera.
                graph.AddBlitPass(result, source, Vector2.one, Vector2.zero, passName: "Composite background outlines");
            }
        }
    }
}
