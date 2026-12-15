Shader "Wall Placement/Glow"
{
    Properties
    {
        [HDR] _Tint("Tint", Color) = (1, 1, 1, 1)
        _Shape("Shape", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                half _Shape;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 centered = input.uv * 2 - 1;
                float ribbon = (1 - smoothstep(.07, 1, abs(centered.y)))
                    * smoothstep(0, .12, input.uv.x) * (1 - smoothstep(.78, 1, input.uv.x));
                float puff = 1 - smoothstep(.19, .99, dot(centered, centered));
                float diamond = 1 - smoothstep(.79, 1, pow(abs(centered.x), .55) + pow(abs(centered.y), .55));
                float opacity = lerp(ribbon, puff, step(.5, _Shape));
                opacity = lerp(opacity, diamond, step(1.5, _Shape));
                float outline = 1 - smoothstep(.12, 1, abs(centered.y));
                opacity = lerp(opacity, outline, step(2.5, _Shape));
                float heightFade = 1 - .72 * smoothstep(.48, 1, input.uv.y);
                float edge = pow(abs(centered.x), 5);
                float band = pow(saturate(cos((input.uv.y - _Time.y * .72) * 6.283185)), 12);
                float panel = saturate((.58 + .20 * edge + .12 * band) * heightFade);
                opacity = lerp(opacity, panel, step(3.5, _Shape));
                half4 color = _Tint * input.color;
                color.rgb *= 1 + ribbon * (1 - step(.5, _Shape)) * .55;
                color.a *= opacity;
                return color;
            }
            ENDHLSL
        }
    }
}
