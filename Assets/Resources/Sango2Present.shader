// Presents the logical-resolution game framebuffer on the device screen with the xBR-lv2 pixel-art
// upscaler (after Hyllian's xBR-lv2, MIT licence): edges between flat colour areas are found from the
// 5x5 neighbourhood and redrawn as smooth 30/45/60-degree lines, so outlines, diagonals and sprite
// edges come out clean instead of blocky or blurred. The blend width follows the actual scale factor.
// _Mode 1 is sharp-bilinear (square pixels, soft only at texel borders), _Mode 2 plain bilinear.
// With _Fill on, the strips outside the centred 640 panel (_Panel = its u range) show _AmbTex, a small
// blurred copy of the panel built on the CPU, zoomed to the frame width.
Shader "Sango2/Present"
{
    Properties
    {
        _MainTex ("Frame", 2D) = "black" {} _AmbTex ("Ambient", 2D) = "black" {}
        _Bright ("Brightness", Float) = 1 _Mode ("Upscaler", Float) = 0 _Fill ("Side fill", Float) = 0
        _Panel ("Panel u range, zoom", Vector) = (0, 1, 1, 0)
    }
    SubShader
    {
        Tags { "Queue"="Overlay" "RenderType"="Opaque" }
        ZWrite Off ZTest Always Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _Bright;   // fade: 0 = black, 1 = full
            sampler2D _AmbTex;
            float _Mode, _Fill;
            float4 _Panel;   // x, y: panel u range; z: frame width / 640

            #define XBR_Y_WEIGHT 48.0
            #define XBR_EQ_THRESHOLD 15.0
            #define XBR_LV2_COEFFICIENT 2.0

            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (appdata_img v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord; return o; }

            static const float3 Yw = float3(0.2126, 0.7152, 0.0722) * XBR_Y_WEIGHT;
            static const float4 Ao = float4( 1.0, -1.0, -1.0,  1.0);
            static const float4 Bo = float4( 1.0,  1.0, -1.0, -1.0);
            static const float4 Co = float4( 1.5,  0.5, -0.5,  0.5);
            static const float4 Ax = float4( 1.0, -1.0, -1.0,  1.0);
            static const float4 Bx = float4( 0.5,  2.0, -0.5, -2.0);
            static const float4 Cx = float4( 1.0,  1.0, -0.5,  0.0);
            static const float4 Ay = float4( 1.0, -1.0, -1.0,  1.0);
            static const float4 By = float4( 2.0,  0.5, -2.0, -0.5);
            static const float4 Cy = float4( 2.0,  0.0, -1.0,  0.5);
            static const float4 Ci = float4(0.25, 0.25, 0.25, 0.25);

            float4 df(float4 a, float4 b) { return abs(a - b); }
            float4 eq(float4 a, float4 b) { return step(df(a, b), XBR_EQ_THRESHOLD - 0.0001); }
            float4 ne(float4 a, float4 b) { return 1.0 - step(abs(a - b), 0.0001); }
            float4 wd(float4 a, float4 b, float4 c, float4 d, float4 e, float4 f, float4 g, float4 h)
            { return df(a, b) + df(a, c) + df(d, e) + df(d, f) + 4.0 * df(g, h); }
            float cdf(float3 a, float3 b) { float3 d = abs(a - b); return d.r + d.g + d.b; }
            float3 T(float2 uv) { return tex2D(_MainTex, uv).rgb; }

            fixed4 frag (v2f i) : SV_Target
            {
                float2 ts = _MainTex_TexelSize.xy;
                float2 pos = i.uv * _MainTex_TexelSize.zw;
                float2 fw = fwidth(pos);
                if (_Fill > 0.5 && (i.uv.x < _Panel.x || i.uv.x > _Panel.y))
                {
                    // The panel image zoomed to the frame width (vertically centred), blurred and dimmed.
                    float2 auv = float2(i.uv.x, 0.5 + (i.uv.y - 0.5) / _Panel.z);
                    return fixed4(tex2D(_AmbTex, auv).rgb * (0.45 * _Bright), 1);
                }
                if (_Mode > 1.5) return fixed4(tex2D(_MainTex, i.uv).rgb * _Bright, 1);
                if (_Mode > 0.5)
                {
                    // sharp-bilinear: each texel is a flat square; only a one-screen-pixel band at its border blends.
                    float2 scale = max(1.0 / max(fw, 1e-4), 1.0);
                    float2 cd = frac(pos) - 0.5;
                    float2 range = 0.5 - 0.5 / scale;
                    float2 f = (cd - clamp(cd, -range, range)) * scale + 0.5;
                    return fixed4(tex2D(_MainTex, (floor(pos) + f) * ts).rgb * _Bright, 1);
                }
                float2 fp = frac(pos);
                float2 tc = (floor(pos) + 0.5) * ts;
                float2 dx = float2(ts.x, 0), dy = float2(0, ts.y);

                float3 A1 = T(tc - dx - 2*dy), B1 = T(tc - 2*dy), C1 = T(tc + dx - 2*dy);
                float3 A  = T(tc - dx - dy),   B  = T(tc - dy),   C  = T(tc + dx - dy);
                float3 D  = T(tc - dx),        E  = T(tc),        F  = T(tc + dx);
                float3 G  = T(tc - dx + dy),   H  = T(tc + dy),   I  = T(tc + dx + dy);
                float3 G5 = T(tc - dx + 2*dy), H5 = T(tc + 2*dy), I5 = T(tc + dx + 2*dy);
                float3 A0 = T(tc - 2*dx - dy), D0 = T(tc - 2*dx), G0 = T(tc - 2*dx + dy);
                float3 C4 = T(tc + 2*dx - dy), F4 = T(tc + 2*dx), I4 = T(tc + 2*dx + dy);

                float4 b = float4(dot(B, Yw), dot(D, Yw), dot(H, Yw), dot(F, Yw));
                float4 c = float4(dot(C, Yw), dot(A, Yw), dot(G, Yw), dot(I, Yw));
                float4 e = dot(E, Yw).xxxx;
                float4 d = b.yzwx, f = b.wxyz, g = c.zwxy, h = b.zwxy, ii = c.wxyz;
                float4 i4 = float4(dot(I4, Yw), dot(C1, Yw), dot(A0, Yw), dot(G5, Yw));
                float4 i5 = float4(dot(I5, Yw), dot(C4, Yw), dot(A1, Yw), dot(G0, Yw));
                float4 h5 = float4(dot(H5, Yw), dot(F4, Yw), dot(B1, Yw), dot(D0, Yw));
                float4 f4 = h5.yzwx;

                float4 fx      = Ao * fp.y + Bo * fp.x;
                float4 fx_left = Ax * fp.y + Bx * fp.x;
                float4 fx_up   = Ay * fp.y + By * fp.x;

                float4 lv0 = ne(e, f) * ne(e, h);
                float4 lv1 = lv0 * saturate((1.0 - eq(f, b)) * (1.0 - eq(h, d))
                                          + eq(e, ii) * (1.0 - eq(f, i4)) * (1.0 - eq(h, i5))
                                          + eq(e, g) + eq(e, c));
                float4 lv2_left = ne(e, g) * ne(d, g);
                float4 lv2_up   = ne(e, c) * ne(b, c);

                float delta = clamp(length(fw), 0.05, 0.5);
                float4 fx45i = saturate((fx      + delta - Co - Ci) / (2.0 * delta));
                float4 fx45  = saturate((fx      + delta - Co)      / (2.0 * delta));
                float4 fx30  = saturate((fx_left + delta - Cx)      / (2.0 * delta));
                float4 fx60  = saturate((fx_up   + delta - Cy)      / (2.0 * delta));

                float4 edr      = step(wd(e, c, g, ii, h5, f4, h, f), wd(h, d, i5, f, i4, b, e, ii) - 0.0001) * lv1;
                float4 edr_left = step(XBR_LV2_COEFFICIENT * df(f, g), df(h, c)) * lv2_left * edr;
                float4 edr_up   = step(XBR_LV2_COEFFICIENT * df(h, c), df(f, g)) * lv2_up * edr;

                fx45  *= edr; fx30 *= edr_left; fx60 *= edr_up; fx45i *= edr;
                float4 px = step(df(e, f), df(e, h));
                float4 mx = max(max(fx30, fx60), max(fx45, fx45i));

                float3 res1 = E;
                res1 = lerp(res1, lerp(H, F, px.x), mx.x);
                res1 = lerp(res1, lerp(B, D, px.z), mx.z);
                float3 res2 = E;
                res2 = lerp(res2, lerp(F, B, px.y), mx.y);
                res2 = lerp(res2, lerp(D, H, px.w), mx.w);
                float3 res = lerp(res1, res2, step(cdf(E, res1), cdf(E, res2)));
                return fixed4(res * _Bright, 1);
            }
            ENDCG
        }
    }
}
