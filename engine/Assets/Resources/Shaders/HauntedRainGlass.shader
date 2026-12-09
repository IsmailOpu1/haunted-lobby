// Rain on a window's glass (Storm.cs; tasks-v2 section 6, row 1), drawn just inside the pane: the night sky beyond, a
// lightning flash (the global _HauntedFlash) whitening it, and the rain on the glass catching both: small drops that
// come and go and runnels that slide down, each a little lens. All drawn here from where a point is in the world: along
// _Right (the pane's across, a unit vector) and up, so drops keep their size on any window and any glass mesh can wear
// it (the shutters' panes are one mesh). _Bottom and _Height (world y) shade the sky from the sill to the head.
// Blended over the glass. In Resources so a build keeps it.
Shader "Haunted/RainGlass"
{
    Properties
    {
        _Right ("Across the pane (world, unit)", Vector) = (1, 0, 0, 0)
        _Bottom ("Sill (world y)", Float) = 0
        _Height ("Pane height (m)", Float) = 1.5
        _Sky ("Night sky (linear)", Color) = (0.010, 0.013, 0.022, 1)
        _FlashSky ("Flash (linear)", Color) = (0.55, 0.62, 0.8, 1)
        _Seed ("Seed", Float) = 0
        _Solid ("Solid (a wall behind: the sky painted, nothing through)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _Right, _Sky, _FlashSky;
            float _Bottom, _Height, _Seed, _Solid;
            float _HauntedFlash;

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 world : TEXCOORD0; float fog : TEXCOORD1; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.world = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.world);
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            float Hash(float2 p) { p = frac(p * float2(123.34, 456.21) + _Seed); p += dot(p, p + 45.32); return frac(p.x * p.y); }

            // Static drops: one to a cell, each living its own short life, round, brightest at the rim.
            float Drops(float2 m, float t)
            {
                float2 cell = floor(m), f = frac(m) - 0.5;
                float n = Hash(cell);
                float2 at = (float2(Hash(cell + 7.1), Hash(cell + 3.7)) - 0.5) * 0.6;
                float life = frac(t * (0.15 + 0.2 * n) + n);
                float r = 0.12 + 0.18 * Hash(cell + 1.3);
                float d = length(f - at) / r;
                return smoothstep(1.0, 0.6, d) * smoothstep(0.0, 0.1, life) * smoothstep(1.0, 0.6, life) * step(0.35, n);
            }

            // Runnels: in columns, a drop slides down by fits and starts, leaving a thin wet trail above it.
            float Runnels(float2 m, float t)
            {
                float col = floor(m.x);
                float n = Hash(float2(col, 9.1));
                float x = frac(m.x) - 0.5 - 0.15 * sin(m.y * 2.1 + n * 6.28);
                float speed = 0.25 + 0.5 * n;
                float head = frac(-t * speed + n) * 1.3 - 0.15;
                float y = frac(m.y * 0.25);
                float drop = smoothstep(0.09, 0.02, length(float2(x, (y - head) * 2.5)));
                float trail = smoothstep(0.03, 0.0, abs(x)) * smoothstep(head, head + 0.35, y) * smoothstep(1.0, head + 0.35, y) * 0.35;
                return (drop + trail) * step(0.45, n);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 m = float2(dot(input.world, _Right.xyz), input.world.y);
                float up = saturate((input.world.y - _Bottom) / _Height);
                float t = _Time.y;
                // Beads of about 1 to 2 cm and runnels a hand apart: seen from across a corridor, not only nose to the glass.
                float wet = saturate(Drops(m * 20, t) + Drops(m * 12 + 3.1, t * 0.7) * 0.8 + Runnels(m * float2(6, 1.5), t));
                float flash = _HauntedFlash;
                // The sky darker at the top of the pane, as a cloud deck; the flash fills it.
                float3 sky = _Sky.rgb * (0.7 + 0.3 * (1 - up)) + _FlashSky.rgb * flash * (0.65 + 0.35 * up);
                // Each bead of water is a lens. In the dark it gathers what light there is and shows a little brighter;
                // in a flash it shows the dark ground below, upside down, so the rain stands out dark on the lit sky.
                float lit = saturate(flash * 2.5);
                float3 rgb = sky * lerp(1 + wet * 3.0, 1 - wet * 0.75, lit) + wet * float3(0.02, 0.024, 0.034) * (1 - lit);
                float alpha = max(saturate(0.82 + wet * 0.18), _Solid);
                return float4(MixFog(rgb, input.fog), alpha);
            }
            ENDHLSL
        }
    }
}
