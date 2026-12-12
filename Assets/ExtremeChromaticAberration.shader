Shader "Hidden/PostProcess/ExtremeChromaticAberrationUnity6"
{
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

    float _Intensity;
    float _EdgeFalloff;

    float4 Frag(Varyings input) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

        float2 uv = input.texcoord;
        float2 dir = uv - 0.5;
        float dist = length(dir);

        // 0.05 scales _Intensity so 1.0 = normal max, and >1.0 pushes way beyond it
        float strength = (_Intensity * 0.05) * pow(max(dist * 2.0, 0.0001), _EdgeFalloff);
        float2 offset = dir * strength;

        float r = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - offset).r;
        float g = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).g;
        float b = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + offset).b;

        return float4(r, g, b, 1.0);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline" = "UniversalPipeline" }
        LOD 100
        ZTest Always ZWrite Off Cull Off

        Pass
        {
            Name "ExtremeChromaticAberrationUnity6Pass"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
    }
}
