// System-font glyphs drawn over the frame (TextOverlay): the font atlas alpha times the glyph colour.
Shader "Sango2/Text"
{
    Properties { _MainTex ("Font", 2D) = "white" {} _Bright ("Brightness", Float) = 1 }
    SubShader
    {
        Tags { "Queue"="Overlay+1" "RenderType"="Transparent" "IgnoreProjector"="True" }
        ZWrite Off ZTest Always Cull Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _Bright;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.color = v.color; return o; }
            fixed4 frag (v2f i) : SV_Target
            {
                return fixed4(i.color.rgb * _Bright, tex2D(_MainTex, i.uv).a * i.color.a);
            }
            ENDCG
        }
    }
}
