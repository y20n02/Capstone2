Shader "Skybox/CubemapBlend"
{
    // 두 큐브맵(낮/밤)을 _Blend(0=낮,1=밤)로 크로스페이드하는 스카이박스.
    // Unity 기본 Skybox/Cubemap 과 동일한 큐브맵을 그대로 사용 (Day/Night 각각 _Tex 큐브맵).
    Properties
    {
        _Blend ("Blend (0=Day,1=Night)", Range(0,1)) = 0

        [NoScaleOffset] _DayTex ("Day Cubemap", Cube) = "grey" {}
        _DayTint ("Day Tint", Color) = (.5,.5,.5,.5)
        _DayExposure ("Day Exposure", Range(0,8)) = 1.0
        _DayRotation ("Day Rotation", Range(0,360)) = 0

        [NoScaleOffset] _NightTex ("Night Cubemap", Cube) = "grey" {}
        _NightTint ("Night Tint", Color) = (.5,.5,.5,.5)
        _NightExposure ("Night Exposure", Range(0,8)) = 1.0
        _NightRotation ("Night Rotation", Range(0,360)) = 0
    }

    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0

            #include "UnityCG.cginc"

            samplerCUBE _DayTex;
            half4 _DayTex_HDR;
            half4 _DayTint;
            half _DayExposure;
            float _DayRotation;

            samplerCUBE _NightTex;
            half4 _NightTex_HDR;
            half4 _NightTint;
            half _NightExposure;
            float _NightRotation;

            half _Blend;

            float3 RotateAroundYInDegrees(float3 vertex, float degrees)
            {
                float alpha = degrees * UNITY_PI / 180.0;
                float sina, cosa;
                sincos(alpha, sina, cosa);
                float2x2 m = float2x2(cosa, -sina, sina, cosa);
                return float3(mul(m, vertex.xz), vertex.y).xzy;
            }

            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f
            {
                float4 vertex : SV_POSITION;
                float3 dayDir : TEXCOORD0;
                float3 nightDir : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.dayDir = RotateAroundYInDegrees(v.vertex.xyz, _DayRotation);
                o.nightDir = RotateAroundYInDegrees(v.vertex.xyz, _NightRotation);
                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                half4 dayTex = texCUBE(_DayTex, i.dayDir);
                half3 dayCol = DecodeHDR(dayTex, _DayTex_HDR) * _DayTint.rgb * unity_ColorSpaceDouble.rgb * _DayExposure;

                half4 nightTex = texCUBE(_NightTex, i.nightDir);
                half3 nightCol = DecodeHDR(nightTex, _NightTex_HDR) * _NightTint.rgb * unity_ColorSpaceDouble.rgb * _NightExposure;

                half3 col = lerp(dayCol, nightCol, saturate(_Blend));
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
