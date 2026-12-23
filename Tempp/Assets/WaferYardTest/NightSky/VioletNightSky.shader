Shader "Wafer Yard/Violet Night Sky"
{
    Properties
    {
        _HorizonTexture("Horizon Panorama", 2D) = "black" {}
        _SkyTexture("Middle Sky Panorama", 2D) = "black" {}
        _ZenithTexture("Overhead Sky", 2D) = "black" {}
        _Brightness("Brightness", Range(0, 2)) = 1.0
        _Rotation("Rotation", Range(0, 360)) = 90
        _LowerColor("Horizon Sky", Color) = (0.21, 0.10, 0.25, 1)
        _UpperColor("Upper Sky", Color) = (0.065, 0.05, 0.14, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent-100"
            "RenderType" = "Transparent"
        }

        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Front
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_HorizonTexture);
            SAMPLER(sampler_HorizonTexture);
            TEXTURE2D(_SkyTexture);
            SAMPLER(sampler_SkyTexture);
            TEXTURE2D(_ZenithTexture);
            SAMPLER(sampler_ZenithTexture);

            CBUFFER_START(UnityPerMaterial)
                half4 _LowerColor;
                half4 _UpperColor;
                float _Brightness;
                float _Rotation;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.direction = positionWS - GetCameraPositionWS();
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 direction = normalize(input.direction);
                float elevation = degrees(asin(clamp(direction.y, -1.0, 1.0)));
                clip(elevation + 3.5);

                float horizonOpacity = smoothstep(-3.5, 0.6, elevation);
                half3 gradient = lerp(_LowerColor.rgb, _UpperColor.rgb, smoothstep(0.0, 60.0, elevation));
                if (elevation <= 0.0)
                {
                    return half4(gradient * _Brightness, horizonOpacity);
                }

                float longitude = atan2(direction.x, direction.z) * 0.1591549431 + 0.5 + _Rotation / 360.0;
                float horizonU = 1.0 - abs(2.0 * frac(longitude) - 1.0);
                float horizonV = saturate(0.16 + elevation / 50.0);
                float middleU = 1.0 - abs(2.0 * frac(longitude + 0.17) - 1.0);
                float middleV = saturate(0.15 + (elevation - 12.0) / 51.0);

                float sine;
                float cosine;
                sincos(radians(_Rotation), sine, cosine);
                float2 rotatedDirection = float2(
                    direction.x * cosine - direction.z * sine,
                    direction.x * sine + direction.z * cosine);
                float2 overheadUV = 0.5 + 0.68 * rotatedDirection / sqrt(1.0 + direction.y);

                half3 horizon = SAMPLE_TEXTURE2D(_HorizonTexture, sampler_HorizonTexture, float2(horizonU, horizonV)).rgb;
                half3 middle = SAMPLE_TEXTURE2D(_SkyTexture, sampler_SkyTexture, float2(middleU, middleV)).rgb;
                half3 overhead = SAMPLE_TEXTURE2D(_ZenithTexture, sampler_ZenithTexture, overheadUV).rgb;

                float middleBlend = smoothstep(14.0, 32.0, elevation);
                float overheadBlend = smoothstep(30.0, 55.0, elevation);
                half3 panorama = lerp(horizon, middle, middleBlend);
                panorama = lerp(panorama, overhead, overheadBlend);

                float celestialBlend = smoothstep(0.05, 1.2, elevation);
                half3 color = lerp(gradient, panorama, celestialBlend);
                return half4(color * _Brightness, horizonOpacity);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
