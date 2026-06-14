Shader "Hanok/InkBleed"
{
    // 먹 번짐 / 스며듦 셰이더 (2D).
    // Graphics.Blit(_inkMask, displayRT, mat) 로 사용한다.
    //   _MainTex : 그려진 잉크 마스크 (alpha = 먹 농도/커버리지)
    //   _Bleed   : 0=그린 그대로(선명) → 1=완전히 번져 종이에 스며듦
    // 붓끝의 부드러운 alpha 헤일로를 임계값으로 깎아내며, _Bleed 가 커지면
    // 임계값이 낮아져(=헤일로가 더 드러남) 노이즈로 들쭉날쭉하게 번진다.
    Properties
    {
        _MainTex     ("Ink Mask (A)", 2D) = "black" {}
        _NoiseTex    ("Noise", 2D) = "gray" {}
        _InkColor    ("Ink Color", Color) = (0.05, 0.04, 0.06, 1)
        _Bleed       ("Bleed (0..1)", Range(0,1)) = 0
        _BleedWidth  ("Bleed Width", Range(0,0.5)) = 0.18
        _BleedJitter ("Bleed Jitter", Range(0,1)) = 0.5
        _Softness    ("Edge Softness", Range(0.001,0.5)) = 0.08
        _NoiseScale  ("Noise Scale", Float) = 4
        _EdgeDarken  ("Wet Edge Darken", Range(0,1)) = 0.35
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" }
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            sampler2D _MainTex;
            sampler2D _NoiseTex;
            float4 _InkColor;
            float _Bleed, _BleedWidth, _BleedJitter, _Softness, _NoiseScale, _EdgeDarken;

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                half m = tex2D(_MainTex, i.uv).a;            // 그려진 먹 농도
                half n = tex2D(_NoiseTex, i.uv * _NoiseScale).r;

                // 번질수록 임계값을 낮춰 부드러운 헤일로를 더 드러내고, 노이즈로 흔든다.
                half thr = lerp(0.5, 0.5 - _BleedWidth, _Bleed);
                thr += (n - 0.5) * _BleedJitter * _Bleed;

                half a = smoothstep(thr, thr + _Softness, m);

                // 젖은 테두리: alpha 가 0~1 전이되는 가장자리 띠를 살짝 진하게.
                half rim = saturate(a * (1.0 - a) * 4.0);
                half3 rgb = _InkColor.rgb * (1.0 - rim * _EdgeDarken);

                return half4(rgb, a * _InkColor.a);
            }
            ENDCG
        }
    }
    Fallback Off
}
