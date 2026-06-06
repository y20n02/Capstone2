Shader "Hidden/PreviewTriplanar"
{
    Properties
    {
        _BaseMap ("Albedo (Triplanar)", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1,1,1,1)
        [Normal] _BumpMap ("Normal (Triplanar)", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Float) = 1

        [Header(Ambient Occlusion)]
        _OcclusionMap ("Occlusion (Ambient)", 2D) = "white" {}
        _OcclusionStrength ("Occlusion Strength", Range(0,1)) = 1

        [Header(Displacement)]
        _ParallaxMap ("Height (Displacement)", 2D) = "black" {}
        _Parallax ("Displacement Strength", Range(0, 0.2)) = 0.02

        [Header(Specular)]
        _Smoothness ("Smoothness", Range(0,1)) = 0
        _Metallic ("Metallic", Range(0,1)) = 0
        _SpecularHighlightsToggle ("Specular Highlights", Float) = 1

        _TriplanarScale ("Triplanar Scale", Float) = 0.5
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        LOD 200

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            // 키워드 선언 없음 — URP 글로벌 키워드 공간과 충돌 회피.
            // (메인 라이트 + 앰비언트 PBR. 그림자/추가광원은 생략되지만 키워드 에러가 안 남.)

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);        SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);        SAMPLER(sampler_BumpMap);
            TEXTURE2D(_OcclusionMap);   SAMPLER(sampler_OcclusionMap);
            TEXTURE2D(_ParallaxMap);    SAMPLER(sampler_ParallaxMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _BaseColor;
                float _BumpScale;
                float _OcclusionStrength;
                float _Parallax;
                float _Smoothness;
                float _Metallic;
                float _TriplanarScale;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
            };

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                VertexPositionInputs pos = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = pos.positionCS;
                OUT.positionWS  = pos.positionWS;
                OUT.normalWS    = TransformObjectToWorldNormal(IN.normalOS);
                return OUT;
            }

            half SampleHeight(float2 uv)
            {
                return SAMPLE_TEXTURE2D(_ParallaxMap, sampler_ParallaxMap, uv).g;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                float3 n = normalize(IN.normalWS);

                // triplanar blend weights
                float3 w = abs(n);
                w = pow(w, 4.0);
                w /= max(w.x + w.y + w.z, 1e-4);

                float s = _TriplanarScale;
                float2 uvX = IN.positionWS.zy * s;
                float2 uvY = IN.positionWS.xz * s;
                float2 uvZ = IN.positionWS.xy * s;

                // ---- displacement (simple triplanar parallax offset) ----
                float3 vWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                float p = _Parallax;
                uvX += vWS.zy * (SampleHeight(uvX) - 0.5) * p;
                uvY += vWS.xz * (SampleHeight(uvY) - 0.5) * p;
                uvZ += vWS.xy * (SampleHeight(uvZ) - 0.5) * p;

                // ---- albedo (triplanar) ----
                half3 cx = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvX).rgb;
                half3 cy = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvY).rgb;
                half3 cz = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvZ).rgb;
                half3 albedo = (cx * w.x + cy * w.y + cz * w.z) * _BaseColor.rgb;

                // ---- ambient occlusion (triplanar) ----
                half ox = SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, uvX).g;
                half oy = SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, uvY).g;
                half oz = SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, uvZ).g;
                half occ = ox * w.x + oy * w.y + oz * w.z;
                occ = lerp(1.0, occ, _OcclusionStrength);

                // ---- normal (triplanar, whiteout blend) ----
                half3 tnX = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvX), _BumpScale);
                half3 tnY = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvY), _BumpScale);
                half3 tnZ = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvZ), _BumpScale);

                tnX = half3(tnX.xy + n.zy, n.x);
                tnY = half3(tnY.xy + n.xz, n.y);
                tnZ = half3(tnZ.xy + n.xy, n.z);

                half3 worldNormal = normalize(
                    tnX.zyx * w.x +
                    tnY.xzy * w.y +
                    tnZ.xyz * w.z
                );

                // ---- URP standard lighting ----
                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.alpha = 1.0;
                surfaceData.metallic = _Metallic;
                surfaceData.smoothness = _Smoothness;
                surfaceData.occlusion = occ;
                surfaceData.normalTS = half3(0, 0, 1);
                surfaceData.emission = 0;
                surfaceData.specular = 0;

                InputData inputData = (InputData)0;
                inputData.positionWS = IN.positionWS;
                inputData.normalWS = worldNormal;
                inputData.viewDirectionWS = vWS;
                inputData.shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                inputData.fogCoord = 0;
                inputData.vertexLighting = half3(0, 0, 0);
                inputData.bakedGI = SampleSH(worldNormal);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionHCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                return color;
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
