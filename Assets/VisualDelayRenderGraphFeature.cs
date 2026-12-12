using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

[System.Serializable, VolumeComponentMenu("Custom Post-processing/Visual Delay (Unity 6)")]
public class VisualDelayVolume : VolumeComponent, IPostProcessComponent
{
    public ClampedFloatParameter delay = new ClampedFloatParameter(0.85f, 0f, 0.98f);
    public ClampedFloatParameter intensity = new ClampedFloatParameter(0f, 0f, 1f);
    public BoolParameter useUnscaledTime = new BoolParameter(false);

    public bool IsActive() => intensity.value > 0f;
    public bool IsTileCompatible() => false;
}

public class VisualDelayRenderGraphFeature : ScriptableRendererFeature
{
    private class VisualDelayPass : ScriptableRenderPass
    {
        private const float ReferenceFps = 60f;

        private readonly Material m_Material;
        private RTHandle m_HistoryA;
        private RTHandle m_HistoryB;
        private bool m_SwapHistory = false;
        private bool m_IsHistoryInitialized = false;

        private static readonly int DelayProperty = Shader.PropertyToID("_Delay");
        private static readonly int IntensityProperty = Shader.PropertyToID("_Intensity");
        private static readonly int HistoryTexProperty = Shader.PropertyToID("_HistoryTex");

        public VisualDelayPass(Material material)
        {
            m_Material = material;
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
        }

        private class PassData
        {
            public TextureHandle source;
            public TextureHandle historyInput;
            public TextureHandle destination;
            public Material material;
            public float effectiveDelay;
            public float intensity;
            public bool isHistoryInitialized;
            public RTHandle rawHistoryHandle;
        }

        private static float ComputeFrameRateIndependentDelay(float baseDelay, float deltaTime)
        {
            if (baseDelay <= 0f) return 0f;
            float clampedDt = Mathf.Max(0f, deltaTime);
            return Mathf.Pow(baseDelay, clampedDt * ReferenceFps);
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (m_Material == null) return;

            var stack = VolumeManager.instance.stack;
            var volume = stack.GetComponent<VisualDelayVolume>();
            if (volume == null || !volume.IsActive()) return;

            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();

            if (!resourceData.activeColorTexture.IsValid()) return;

            TextureHandle activeColor = resourceData.activeColorTexture;
            RenderTextureDescriptor desc = cameraData.cameraTargetDescriptor;
            desc.depthBufferBits = 0;
            desc.msaaSamples = 1;

            bool reallocA = RenderingUtils.ReAllocateHandleIfNeeded(
                ref m_HistoryA, desc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_2DDelayHistoryA");
            bool reallocB = RenderingUtils.ReAllocateHandleIfNeeded(
                ref m_HistoryB, desc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_2DDelayHistoryB");

            if (reallocA || reallocB)
            {
                m_IsHistoryInitialized = false;
                m_SwapHistory = false;
            }

            RTHandle currentReadHandle = m_SwapHistory ? m_HistoryB : m_HistoryA;
            RTHandle currentWriteHandle = m_SwapHistory ? m_HistoryA : m_HistoryB;

            TextureHandle historyReadTex = renderGraph.ImportTexture(currentReadHandle);
            TextureHandle historyWriteTex = renderGraph.ImportTexture(currentWriteHandle);
            TextureHandle tempTarget = UniversalRenderer.CreateRenderGraphTexture(
                renderGraph, desc, "_2DDelayTemp", clear: false);

            // Seed both history buffers on first frame so neither has uninitialized garbage
            if (!m_IsHistoryInitialized)
            {
                using (var builder = renderGraph.AddRasterRenderPass<PassData>("2D Visual Delay Init A", out var passData))
                {
                    passData.source = activeColor;
                    passData.destination = historyReadTex;

                    builder.UseTexture(passData.source, AccessFlags.Read);
                    builder.SetRenderAttachment(passData.destination, 0, AccessFlags.Write);

                    builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                    {
                        Blitter.BlitTexture(context.cmd, data.source, new Vector4(1, 1, 0, 0), 0, false);
                    });
                }

                using (var builder = renderGraph.AddRasterRenderPass<PassData>("2D Visual Delay Init B", out var passData))
                {
                    passData.source = activeColor;
                    passData.destination = historyWriteTex;

                    builder.UseTexture(passData.source, AccessFlags.Read);
                    builder.SetRenderAttachment(passData.destination, 0, AccessFlags.Write);

                    builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                    {
                        Blitter.BlitTexture(context.cmd, data.source, new Vector4(1, 1, 0, 0), 0, false);
                    });
                }

                m_IsHistoryInitialized = true;
            }

            float dt = volume.useUnscaledTime.value ? Time.unscaledDeltaTime : Time.deltaTime;
            float effectiveDelay = ComputeFrameRateIndependentDelay(volume.delay.value, dt);

            // 1. Blend current frame with previous frame's history into tempTarget
            using (var builder = renderGraph.AddRasterRenderPass<PassData>("2D Visual Delay Pass", out var passData))
            {
                passData.source = activeColor;
                passData.historyInput = historyReadTex;
                passData.material = m_Material;
                passData.effectiveDelay = effectiveDelay;
                passData.intensity = volume.intensity.value;
                passData.isHistoryInitialized = m_IsHistoryInitialized;

                builder.UseTexture(passData.source, AccessFlags.Read);
                builder.UseTexture(passData.historyInput, AccessFlags.Read);

                // Set tempTarget as the render target for this raster pass
                builder.SetRenderAttachment(tempTarget, 0, AccessFlags.Write);
                builder.AllowGlobalStateModification(true);

                builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                {
                    data.material.SetFloat(DelayProperty, data.effectiveDelay);
                    data.material.SetFloat(IntensityProperty, data.intensity);

                    // Bind history texture globally for your custom shader
                    context.cmd.SetGlobalTexture(HistoryTexProperty, data.historyInput);
                    data.material.SetTexture("_BlitTexture", data.source);

                    // 1. Draw/Blit current scene combined with history into tempTarget (active render attachment)
                    Blitter.BlitTexture(context.cmd, data.source, new Vector4(1, 1, 0, 0), data.material, 0);
                });
            }

            // 2. Write this frame's result into the alternate history buffer for next frame
            using (var builder = renderGraph.AddRasterRenderPass<PassData>("2D Visual Delay History Update", out var passData))
            {
                passData.source = tempTarget;
                passData.destination = historyWriteTex;

                builder.UseTexture(passData.source, AccessFlags.Read);
                builder.SetRenderAttachment(passData.destination, 0, AccessFlags.Write);

                builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                {
                    Blitter.BlitTexture(context.cmd, data.source, new Vector4(1, 1, 0, 0), 0, false);
                });
            }

            // 3. Copy processed output back into activeColorTexture since activeColorTexture is read-only
            using (var builder = renderGraph.AddRasterRenderPass<PassData>("2D Visual Delay Output Copy", out var passData))
            {
                passData.source = tempTarget;
                passData.destination = activeColor;

                builder.UseTexture(passData.source, AccessFlags.Read);
                builder.SetRenderAttachment(passData.destination, 0, AccessFlags.Write);

                builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                {
                    // Copy current frame result back to history texture for the next frame
                    Blitter.BlitTexture(context.cmd, data.source, new Vector4(1, 1, 0, 0), 0, false);
                });
            }

            m_SwapHistory = !m_SwapHistory;
        }

        public void Cleanup()
        {
            m_HistoryA?.Release();
            m_HistoryB?.Release();
            m_HistoryA = null;
            m_HistoryB = null;
            m_SwapHistory = false;
            m_IsHistoryInitialized = false;
        }
    }

    [SerializeField] private Shader m_Shader;
    private Material m_Material;
    private VisualDelayPass m_RenderPass;

    public override void Create()
    {
        if (m_Shader == null) m_Shader = Shader.Find("Hidden/PostProcess/VisualDelayUnity6");
        if (m_Shader != null) m_Material = CoreUtils.CreateEngineMaterial(m_Shader);

        m_RenderPass = new VisualDelayPass(m_Material);
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (renderingData.cameraData.cameraType == CameraType.Game)
        {
            renderer.EnqueuePass(m_RenderPass);
        }
    }

    protected override void Dispose(bool disposing)
    {
        m_RenderPass?.Cleanup();
        CoreUtils.Destroy(m_Material);
    }
}