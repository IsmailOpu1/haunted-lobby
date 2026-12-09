// The storm's rain (Storm.cs; tasks-v2 section 6, row 1): the falling streaks, the splashes and the rings on the
// courtyard's puddles. Particles of faint light, added to what is behind (no sorting), each its texture times its
// particle colour (an sRGB colour, as three's) times _Tint; a lightning flash (the global _HauntedFlash, 0 to 1) lights
// them up by _FlashGain, as rain shows white in a flash. Fogged as the hotel is. In Resources so a build keeps it.
Shader "Haunted/Rain"
{
    Properties
    {
        _MainTex ("Shape (alpha)", 2D) = "white" {}
        _Tint ("Tint (linear)", Color) = (1, 1, 1, 1)
        _FlashGain ("Flash gain", Float) = 6
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float4 _Tint;
            float _FlashGain;
            float _HauntedFlash;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float fog : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = float4(SRGBToLinear(input.color.rgb), input.color.a);
                output.uv = input.uv;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float shape = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).a;
                float3 rgb = input.color.rgb * _Tint.rgb * (1 + _HauntedFlash * _FlashGain);
                return float4(MixFog(rgb, input.fog), shape * input.color.a * _Tint.a);
            }
            ENDHLSL
        }
    }
}
