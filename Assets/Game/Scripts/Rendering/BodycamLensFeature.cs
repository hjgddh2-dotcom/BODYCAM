using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace Game.Rendering
{
    /// <summary>
    /// Full-screen lens pass. Runs only for game cameras that carry a <see cref="BodycamLens"/> component,
    /// so the Scene view and utility cameras stay undistorted.
    /// </summary>
    public sealed class BodycamLensFeature : ScriptableRendererFeature
    {
        public Shader shader;

        Material _material;
        LensPass _pass;

        public override void Create()
        {
            if (shader == null) shader = Shader.Find("Hidden/Game/BodycamLens");
            if (shader != null) _material = CoreUtils.CreateEngineMaterial(shader);
            _pass = new LensPass { renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (_material == null) return;
            if (Application.isMobilePlatform && !Game.Mobile.MobileSettings.LensOn) return;
            var cam = renderingData.cameraData.camera;
            if (renderingData.cameraData.cameraType != CameraType.Game) return;
            if (!cam.TryGetComponent(out BodycamLens lens) || !lens.isActiveAndEnabled) return;
            lens.Apply(_material);
            _pass.material = _material;
            renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing) => CoreUtils.Destroy(_material);

        sealed class LensPass : ScriptableRenderPass
        {
            public Material material;

            public LensPass() => requiresIntermediateTexture = true;

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer) return;

                var source = resources.activeColorTexture;
                var desc = renderGraph.GetTextureDesc(source);
                desc.name = "_BodycamLensColor";
                desc.clearBuffer = false;
                desc.depthBufferBits = 0;
                var destination = renderGraph.CreateTexture(desc);

                var blit = new RenderGraphUtils.BlitMaterialParameters(source, destination, material, 0);
                renderGraph.AddBlitPass(blit, "Bodycam Lens");
                resources.cameraColor = destination;
            }
        }
    }
}
