Shader "Wall Placement/Paving Neon"
{
    Properties
    {
        _CellMask("Installable Cells", 2D) = "black" {}
        _CellCount("Cell Count", Vector) = (1, 1, 0, 0)
        _Strength("Brightness", Float) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-5" "RenderType"="Transparent" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_CellMask);
            SAMPLER(sampler_CellMask);
            CBUFFER_START(UnityPerMaterial)
                float4 _CellCount;
                float _Strength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 cell = input.uv * _CellCount.xy;
                float2 edge = .5 - abs(frac(cell) - .5);
                float2 coverage = fwidth(cell);
                float2 core = 1 - smoothstep(.009, .025 + coverage * .55, edge);
                float2 aura = 1 - smoothstep(.018, .10 + coverage, edge);
                float2 flow = pow(saturate(cos(float2(cell.y, cell.x) * 2.9
                    + floor(cell) * 1.12 - _Time.y * 5.8)), 9);
                float shimmer = max(core.x * flow.x, core.y * flow.y);
                float spacing = 1 - smoothstep(.07, .33, max(coverage.x, coverage.y));
                float mask = SAMPLE_TEXTURE2D(_CellMask, sampler_CellMask, input.uv).r;
                float3 color = float3(.17, .025, .44) * max(aura.x, aura.y) * .22
                    + float3(.36, .075, .83) * max(core.x, core.y) * .33
                    + float3(.66, .30, 1.0) * shimmer * .68;
                return half4(color * mask * spacing * _Strength, 0);
            }
            ENDHLSL
        }
    }
}
