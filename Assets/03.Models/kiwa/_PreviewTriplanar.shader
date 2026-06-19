Shader "Hidden/PreviewTriplanar"
{
    Properties
    {
        _BaseMap ("Albedo (Triplanar)", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1,1,1,1)

        [Normal]
        _BumpMap ("Normal (Triplanar)", 2D) = "bump" {}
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

        [Header(Triplanar)]
        _TriplanarScale ("Triplanar Scale", Float) = 0.5
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
        }

        LOD 200

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM

            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            TEXTURE2D(_BumpMap);
            SAMPLER(sampler_BumpMap);

            TEXTURE2D(_OcclusionMap);
            SAMPLER(sampler_OcclusionMap);

            TEXTURE2D(_ParallaxMap);
            SAMPLER(sampler_ParallaxMap);

            CBUFFER_START(UnityPerMaterial)

                // 각 텍스처의 Tiling / Offset 값
                float4 _BaseMap_ST;
                float4 _BumpMap_ST;
                float4 _OcclusionMap_ST;
                float4 _ParallaxMap_ST;

                float4 _BaseColor;

                float _BumpScale;
                float _OcclusionStrength;
                float _Parallax;

                float _Smoothness;
                float _Metallic;
                float _SpecularHighlightsToggle;

                float _TriplanarScale;

            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;

                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;

                UNITY_SETUP_INSTANCE_ID(IN);

                VertexPositionInputs positionInputs =
                    GetVertexPositionInputs(IN.positionOS.xyz);

                OUT.positionHCS = positionInputs.positionCS;
                OUT.positionWS = positionInputs.positionWS;
                OUT.normalWS =
                    TransformObjectToWorldNormal(IN.normalOS);

                return OUT;
            }

            // 일반적인 Tiling / Offset 적용 함수
            float2 ApplyTilingOffset(float2 uv, float4 textureST)
            {
                return uv * textureST.xy + textureST.zw;
            }

            half SampleHeight(float2 uv)
            {
                return SAMPLE_TEXTURE2D(
                    _ParallaxMap,
                    sampler_ParallaxMap,
                    uv
                ).g;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 geometryNormal = normalize(IN.normalWS);

                // Triplanar 축별 혼합 비율
                float3 blendWeight = abs(geometryNormal);
                blendWeight = pow(blendWeight, 4.0);

                blendWeight /= max(
                    blendWeight.x +
                    blendWeight.y +
                    blendWeight.z,
                    0.0001
                );

                // 기본 월드 좌표 Triplanar UV
                float scale = max(abs(_TriplanarScale), 0.0001);

                float2 projectedX = IN.positionWS.zy * scale;
                float2 projectedY = IN.positionWS.xz * scale;
                float2 projectedZ = IN.positionWS.xy * scale;

                float3 viewDirectionWS =
                    GetWorldSpaceNormalizeViewDir(IN.positionWS);

                // Height 맵에 자체 Tiling / Offset 적용
                float2 heightUvX =
                    ApplyTilingOffset(projectedX, _ParallaxMap_ST);

                float2 heightUvY =
                    ApplyTilingOffset(projectedY, _ParallaxMap_ST);

                float2 heightUvZ =
                    ApplyTilingOffset(projectedZ, _ParallaxMap_ST);

                half heightX = SampleHeight(heightUvX);
                half heightY = SampleHeight(heightUvY);
                half heightZ = SampleHeight(heightUvZ);

                // 실제 메시 변형이 아닌 단순 Parallax UV 이동
                float parallaxStrength = _Parallax;

                projectedX +=
                    viewDirectionWS.zy *
                    (heightX - 0.5) *
                    parallaxStrength;

                projectedY +=
                    viewDirectionWS.xz *
                    (heightY - 0.5) *
                    parallaxStrength;

                projectedZ +=
                    viewDirectionWS.xy *
                    (heightZ - 0.5) *
                    parallaxStrength;

                // 각 맵마다 별도의 Tiling / Offset 적용
                float2 baseUvX =
                    ApplyTilingOffset(projectedX, _BaseMap_ST);

                float2 baseUvY =
                    ApplyTilingOffset(projectedY, _BaseMap_ST);

                float2 baseUvZ =
                    ApplyTilingOffset(projectedZ, _BaseMap_ST);


                float2 normalUvX =
                    ApplyTilingOffset(projectedX, _BumpMap_ST);

                float2 normalUvY =
                    ApplyTilingOffset(projectedY, _BumpMap_ST);

                float2 normalUvZ =
                    ApplyTilingOffset(projectedZ, _BumpMap_ST);


                float2 occlusionUvX =
                    ApplyTilingOffset(projectedX, _OcclusionMap_ST);

                float2 occlusionUvY =
                    ApplyTilingOffset(projectedY, _OcclusionMap_ST);

                float2 occlusionUvZ =
                    ApplyTilingOffset(projectedZ, _OcclusionMap_ST);

                // Albedo
                half3 colorX = SAMPLE_TEXTURE2D(
                    _BaseMap,
                    sampler_BaseMap,
                    baseUvX
                ).rgb;

                half3 colorY = SAMPLE_TEXTURE2D(
                    _BaseMap,
                    sampler_BaseMap,
                    baseUvY
                ).rgb;

                half3 colorZ = SAMPLE_TEXTURE2D(
                    _BaseMap,
                    sampler_BaseMap,
                    baseUvZ
                ).rgb;

                half3 albedo =
                    (
                        colorX * blendWeight.x +
                        colorY * blendWeight.y +
                        colorZ * blendWeight.z
                    ) *
                    _BaseColor.rgb;

                // Ambient Occlusion
                half occlusionX = SAMPLE_TEXTURE2D(
                    _OcclusionMap,
                    sampler_OcclusionMap,
                    occlusionUvX
                ).g;

                half occlusionY = SAMPLE_TEXTURE2D(
                    _OcclusionMap,
                    sampler_OcclusionMap,
                    occlusionUvY
                ).g;

                half occlusionZ = SAMPLE_TEXTURE2D(
                    _OcclusionMap,
                    sampler_OcclusionMap,
                    occlusionUvZ
                ).g;

                half occlusion =
                    occlusionX * blendWeight.x +
                    occlusionY * blendWeight.y +
                    occlusionZ * blendWeight.z;

                occlusion = lerp(
                    1.0,
                    occlusion,
                    _OcclusionStrength
                );

                // Normal Map
                half3 tangentNormalX = UnpackNormalScale(
                    SAMPLE_TEXTURE2D(
                        _BumpMap,
                        sampler_BumpMap,
                        normalUvX
                    ),
                    _BumpScale
                );

                half3 tangentNormalY = UnpackNormalScale(
                    SAMPLE_TEXTURE2D(
                        _BumpMap,
                        sampler_BumpMap,
                        normalUvY
                    ),
                    _BumpScale
                );

                half3 tangentNormalZ = UnpackNormalScale(
                    SAMPLE_TEXTURE2D(
                        _BumpMap,
                        sampler_BumpMap,
                        normalUvZ
                    ),
                    _BumpScale
                );

                // 각 투영축의 노멀을 월드 방향으로 변환
                tangentNormalX = half3(
                    tangentNormalX.xy + geometryNormal.zy,
                    geometryNormal.x
                );

                tangentNormalY = half3(
                    tangentNormalY.xy + geometryNormal.xz,
                    geometryNormal.y
                );

                tangentNormalZ = half3(
                    tangentNormalZ.xy + geometryNormal.xy,
                    geometryNormal.z
                );

                half3 worldNormal = normalize(
                    tangentNormalX.zyx * blendWeight.x +
                    tangentNormalY.xzy * blendWeight.y +
                    tangentNormalZ.xyz * blendWeight.z
                );

                // URP 조명 데이터
                SurfaceData surfaceData = (SurfaceData)0;

                surfaceData.albedo = albedo;
                surfaceData.alpha = 1.0;
                surfaceData.metallic = _Metallic;
                surfaceData.smoothness = _Smoothness;
                surfaceData.occlusion = occlusion;
                surfaceData.normalTS = half3(0, 0, 1);
                surfaceData.emission = half3(0, 0, 0);
                surfaceData.specular = half3(0, 0, 0);

                InputData inputData = (InputData)0;

                inputData.positionWS = IN.positionWS;
                inputData.normalWS = worldNormal;
                inputData.viewDirectionWS = viewDirectionWS;
                inputData.shadowCoord =
                    TransformWorldToShadowCoord(IN.positionWS);

                inputData.fogCoord = 0;
                inputData.vertexLighting = half3(0, 0, 0);
                inputData.bakedGI = SampleSH(worldNormal);
                inputData.normalizedScreenSpaceUV =
                    GetNormalizedScreenSpaceUV(IN.positionHCS);

                inputData.shadowMask = half4(1, 1, 1, 1);

                half4 finalColor =
                    UniversalFragmentPBR(inputData, surfaceData);

                return finalColor;
            }

            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}