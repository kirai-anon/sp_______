using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;

public class ExtremeChromaticAberrationFeature : ScriptableRendererFeature
{
    [Tooltip("Optional: leave empty to auto-find Hidden/PostProcess/ExtremeChromaticAberrationUnity6")]
    public Shader shader;

    private Material mat;
    private ExtremeAberrationPass pass;

    public override void Create()
    {
        Shader targetShader = shader != null
            ? shader
            : Shader.Find("Hidden/PostProcess/ExtremeChromaticAberrationUnity6");

        if (targetShader != null)
            mat = CoreUtils.CreateEngineMaterial(targetShader);

        pass = new ExtremeAberrationPass(mat);
        pass.renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (mat == null) return;
        if (renderingData.cameraData.cameraType != CameraType.Game &&
            renderingData.cameraData.cameraType != CameraType.SceneView) return;

        var stack = VolumeManager.instance.stack;
        var volumeComponent = stack.GetComponent<ExtremeChromaticAberration>();
        if (volumeComponent == null || !volumeComponent.IsActive()) return;

        pass.Setup(volumeComponent.intensity.value, volumeComponent.edgeFalloff.value);
        renderer.EnqueuePass(pass);
    }

    protected override void Dispose(bool disposing)
    {
        CoreUtils.Destroy(mat);
    }

    class ExtremeAberrationPass : ScriptableRenderPass
    {
        private readonly Material mat;
        private float intensity;
        private float falloff;

        private static readonly int IntensityID = Shader.PropertyToID("_Intensity");
        private static readonly int FalloffID = Shader.PropertyToID("_EdgeFalloff");

        public ExtremeAberrationPass(Material material)
        {
            mat = material;
            requiresIntermediateTexture = true;
        }

        public void Setup(float intensityVal, float falloffVal)
        {
            intensity = intensityVal;
            falloff = falloffVal;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (mat == null) return;

            var resourceData = frameData.Get<UniversalResourceData>();
            if (resourceData.isActiveTargetBackBuffer) return;

            var source = resourceData.activeColorTexture;
            var desc = renderGraph.GetTextureDesc(source);
            desc.name = "_ExtremeChromaticAberrationTex";
            desc.clearBuffer = false;

            var destination = renderGraph.CreateTexture(desc);

            mat.SetFloat(IntensityID, intensity);
            mat.SetFloat(FalloffID, falloff);

            var blitParams = new RenderGraphUtils.BlitMaterialParameters(source, destination, mat, 0);
            RenderGraphUtils.AddBlitPass(renderGraph, blitParams, "Extreme Chromatic Aberration");

            resourceData.cameraColor = destination;
        }
    }
}
