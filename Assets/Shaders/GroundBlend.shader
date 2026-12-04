// 섬 바닥: 풀밭과 흙길 텍스처를 월드 좌표로 반복시키고, 순찰 경로 마스크(가장자리가 노이즈로 번진)로 섞는다.
// 흙길을 바닥 위에 판으로 얹으면 경계가 자로 그은 직선이 되어 따로 노는 느낌이 나서, 한 면 안에서 섞어 칠한다.
Shader "MRD/GroundBlend"
{
    Properties
    {
        _GrassTex ("Grass", 2D) = "white" {}
        _DirtTex ("Dirt", 2D) = "white" {}
        _MaskTex ("Path Mask (R)", 2D) = "black" {}
        _TileSize ("Tile Size (world units)", Float) = 6
        _MaskRect ("Mask Rect (minX, minZ, sizeX, sizeZ)", Vector) = (0, 0, 1, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_GrassTex); SAMPLER(sampler_GrassTex);
            TEXTURE2D(_DirtTex);  SAMPLER(sampler_DirtTex);
            TEXTURE2D(_MaskTex);  SAMPLER(sampler_MaskTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _GrassTex_ST;
                float4 _DirtTex_ST;
                float4 _MaskTex_ST;
                float _TileSize;
                float4 _MaskRect;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fogFactor : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = pos.positionCS;
                output.positionWS = pos.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.fogFactor = ComputeFogFactor(pos.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 uv = input.positionWS.xz / _TileSize;
                half3 grass = SAMPLE_TEXTURE2D(_GrassTex, sampler_GrassTex, uv).rgb;
                half3 dirt = SAMPLE_TEXTURE2D(_DirtTex, sampler_DirtTex, uv + 0.37).rgb;

                float2 maskUV = (input.positionWS.xz - _MaskRect.xy) / _MaskRect.zw;
                half mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, maskUV).r;

                // 경계 부근에선 풀 텍스처의 밝은 잎(키 큰 풀)이 흙 위로 먼저 덮이도록 살짝 밀어준다.
                half grassLum = dot(grass, half3(0.3, 0.59, 0.11));
                half edge = 1.0 - abs(mask * 2.0 - 1.0);
                half t = saturate(mask - edge * (grassLum - 0.3) * 0.8);
                half3 albedo = lerp(grass, dirt, t);

                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half3 normal = normalize(input.normalWS);
                half ndl = saturate(dot(normal, mainLight.direction));
                half3 lighting = mainLight.color * ndl * mainLight.shadowAttenuation * mainLight.distanceAttenuation + SampleSH(normal);

                half3 color = MixFog(albedo * lighting, input.fogFactor);
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half frag(Varyings input) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
