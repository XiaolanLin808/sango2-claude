// Presents the logical-resolution game framebuffer on the device screen.
// "Sharp bilinear": nearest-neighbour inside texels, bilinear only across texel edges,
// so pixel art stays crisp at non-integer scale factors (e.g. 480 -> 1179 rows on iPhone).
Shader "Sango2/Present"
{
    Properties { _MainTex ("Frame", 2D) = "black" {} _Bright ("Brightness", Float) = 1 }
    SubShader
    {
        Tags { "Queue"="Overlay" "RenderType"="Opaque" }
        ZWrite Off ZTest Always Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _Bright;   // fade: 0 = black, 1 = full
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (appdata_img v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord; return o; }
            fixed4 frag (v2f i) : SV_Target
            {
                // The texture uses bilinear filtering; snapping uv to the nearest texel edge and
                // compressing the blend to one screen pixel gives crisp pixels without shimmer.
                float2 pix = i.uv * _MainTex_TexelSize.zw;
                float2 edge = floor(pix + 0.5);
                float2 d = clamp((pix - edge) / max(fwidth(pix), 1e-5), -0.5, 0.5);
                return fixed4(tex2D(_MainTex, (edge + d) * _MainTex_TexelSize.xy).rgb * _Bright, 1);
            }
            ENDCG
        }
    }
}
