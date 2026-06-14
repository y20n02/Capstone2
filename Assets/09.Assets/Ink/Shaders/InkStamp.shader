Shader "Hanok/InkStamp"
{
    // 붓 스탬프 — CommandBuffer.DrawMesh로 InkRT에 '안 지우고' 덧칠 → 누적.
    //   _MainTex 알파 = 붓 모양(오카미 brushTexture), _InkColor = 먹색.
    Properties
    {
        _MainTex ("Brush (A)", 2D) = "white" {}
        _InkColor ("Ink Color", Color) = (0.04, 0.03, 0.05, 1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest Always
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            sampler2D _MainTex; float4 _MainTex_ST; fixed4 _InkColor;

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed a = tex2D(_MainTex, i.uv).a;
                return fixed4(_InkColor.rgb, a * _InkColor.a);
            }
            ENDCG
        }
    }
    Fallback Off
}
