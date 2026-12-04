using System.Collections.Generic;
using System.Text;
using Sango2.Data;
using UnityEngine;

namespace Sango2.Platform
{
    /// <summary>
    /// Redraws the frame's intact glyphs (<see cref="HiText"/>) with the system's simplified-Chinese font at screen
    /// resolution, in one mesh over the frame quad. Each glyph keeps the original cell, colour and drop shadow
    /// (the shadow is its own glyph one logical pixel down-right), and is clipped like the original.
    /// No font ships with the app: iOS has PingFang SC, Windows Microsoft YaHei.
    /// </summary>
    sealed class TextOverlay
    {
        static readonly string[] OsFonts = { "PingFang SC", "Heiti SC", "STHeiti", "Microsoft YaHei", "SimHei", "Noto Sans CJK SC", "Arial Unicode MS" };
        const char Ref = '国';

        // Ink metrics of the original fonts (rows inside the cell): CJK ink top/bottom and the ASCII baseline.
        struct Metrics { public float InkTop, InkBottom, Baseline; }
        static Metrics For(int size) => size >= 20
            ? new Metrics { InkTop = 2, InkBottom = 16, Baseline = 15 }
            : new Metrics { InkTop = 2, InkBottom = 13, Baseline = 14 };

        readonly GlyphSource _font;
        readonly Material _mat;
        readonly Mesh _mesh = new Mesh();
        readonly GameObject _go;
        readonly List<Vector3> _v = new List<Vector3>();
        readonly List<Vector2> _uv = new List<Vector2>();
        readonly List<Color32> _c = new List<Color32>();
        readonly List<int> _tri = new List<int>();
        readonly StringBuilder _chars20 = new StringBuilder(), _chars15 = new StringBuilder();
        readonly HashSet<char> _seen20 = new HashSet<char>(), _seen15 = new HashSet<char>();
        float _scaleFor = -1; int _fs20, _fs15;

        // Plain Unicode strings in screen pixels (top-left origin), for screens drawn outside the framebuffer.
        struct Free { public string S; public float X, Y; public int Px; public Color32 C; }
        readonly List<Free> _free = new List<Free>(), _freeShown = new List<Free>();

        public bool Ok => _font != null;

        public TextOverlay()
        {
            _font = PickFont();
            if (_font == null) return;
            _mat = new Material(Resources.Load<Shader>("Sango2Text")) { mainTexture = _font.Texture, renderQueue = 4001 };
            _mesh.MarkDynamic();
            _go = new GameObject("Text");
            Object.DontDestroyOnLoad(_go);
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var mr = _go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            _go.transform.position = new Vector3(0, 0, -1f);
        }

        /// <summary>A glyph source that really has simplified Chinese, or null (text then stays bitmap).</summary>
        static GlyphSource PickFont()
        {
            if (NativeGlyphs.Available)
            {
                var n = new NativeGlyphs();
                if (n.HasSimplified()) { Debug.Log("[Sango2] text overlay font: CoreText PingFang SC"); return n; }
                Debug.Log("[Sango2] CoreText PingFang SC lacks simplified Chinese");
            }
            string[] installed;
            try { installed = Font.GetOSInstalledFontNames(); } catch { installed = new string[0]; }
            var cands = new List<string>(OsFonts);
            foreach (var n in installed)
                if ((n.Contains("PingFang") || n.Contains("SC") || n.Contains("GB") || n.Contains("Hei") || n.Contains("Song"))
                    && !cands.Contains(n)) cands.Add(n);
            foreach (var n in cands)
            {
                if (installed.Length > 0 && System.Array.IndexOf(installed, n) < 0) continue;
                var f = Font.CreateDynamicFontFromOSFont(n, 32);
                if (f == null) continue;
                var src = new UnityFontGlyphs(f);
                if (src.HasSimplified()) { Debug.Log("[Sango2] text overlay font: " + n); return src; }
                Debug.Log("[Sango2] font " + n + " lacks simplified Chinese");
            }
            Debug.LogWarning("[Sango2] no simplified-Chinese system font; text stays bitmap");
            return null;
        }

        /// <summary>Width in screen pixels of <paramref name="s"/> at <paramref name="px"/>.</summary>
        public float Measure(string s, int px)
        {
            _font.Request(s, px);
            float w = 0;
            foreach (char ch in s) if (_font.Get(ch, px, out var ci)) w += ci.advance;
            return w;
        }

        /// <summary>
        /// Queues text at (x, yTop) in screen pixels with a top-left origin (IMGUI coordinates), wrapped at
        /// <paramref name="maxW"/> and at '\n'. Call every frame (Repaint only). Returns the height used.
        /// </summary>
        public float Queue(string s, float x, float yTop, float maxW, int px, Color32 c, float maxBottom = float.MaxValue)
        {
            float lineH = px * 1.45f, y = yTop;
            foreach (var para in s.Split('\n'))
            {
                var line = new StringBuilder(); float w = 0;
                _font.Request(para, px);
                foreach (char ch in para)
                {
                    float a = _font.Get(ch, px, out var ci) ? ci.advance : 0;
                    if (w + a > maxW && line.Length > 0)
                    {
                        if (y + px * 1.2f > maxBottom) return y - yTop;
                        _free.Add(new Free { S = line.ToString(), X = x, Y = y, Px = px, C = c });
                        line.Clear(); w = 0; y += lineH;
                    }
                    line.Append(ch); w += a;
                }
                if (y + px * 1.2f > maxBottom) return y - yTop;
                if (line.Length > 0) _free.Add(new Free { S = line.ToString(), X = x, Y = y, Px = px, C = c });
                y += lineH;
            }
            return y - yTop;
        }

        /// <summary>Font pixel size whose 国 ink is <paramref name="inkPx"/> tall.</summary>
        int SizeFor(float inkPx)
        {
            const int probe = 64;
            _font.Request(Ref.ToString(), probe);
            if (!_font.Get(Ref, probe, out var ci) || ci.maxY - ci.minY <= 0) return Mathf.Max(8, Mathf.RoundToInt(inkPx * 1.1f));
            return Mathf.Clamp(Mathf.RoundToInt(probe * inkPx / (ci.maxY - ci.minY)), 6, 200);
        }

        public void Build(Rect screen, int frameW, int frameH, float bright)
        {
            _v.Clear(); _uv.Clear(); _c.Clear(); _tri.Clear();
            var gl = HiText.Glyphs;
            float s = screen.width / frameW;
            if (!Mathf.Approximately(s, _scaleFor))
            {
                _scaleFor = s;
                var m20 = For(20); var m15 = For(15);
                _fs20 = SizeFor((m20.InkBottom - m20.InkTop) * s);
                _fs15 = SizeFor((m15.InkBottom - m15.InkTop) * s);
            }
            // Request every character first: a texture rebuild invalidates earlier UVs.
            _chars20.Clear(); _chars15.Clear(); _seen20.Clear(); _seen15.Clear();
            _chars20.Append(Ref); _chars15.Append(Ref);
            for (int i = 0; i < gl.Count; i++)
            {
                var g = gl[i];
                if (!g.Valid) continue;
                if (g.Size >= 20) { if (_seen20.Add(g.Ch)) _chars20.Append(g.Ch); }
                else if (_seen15.Add(g.Ch)) _chars15.Append(g.Ch);
            }
            // Free strings are queued from Tick each frame (before this build); nothing queued shows nothing.
            _freeShown.Clear(); _freeShown.AddRange(_free); _free.Clear();
            _font.Request(_chars20.ToString(), _fs20);
            _font.Request(_chars15.ToString(), _fs15);
            // A dynamic font may rebuild its texture on a request and drop glyphs requested before it: request the
            // free strings last, and once more if one of their glyphs is still missing.
            foreach (var f in _freeShown) _font.Request(f.S, f.Px);
            foreach (var f in _freeShown)
                foreach (char ch in f.S)
                    if (ch > ' ' && !_font.Get(ch, f.Px, out _))
                    {
                        _font.Request(_chars20.ToString(), _fs20); _font.Request(_chars15.ToString(), _fs15);
                        foreach (var f2 in _freeShown) _font.Request(f2.S, f2.Px);
                        goto requested;
                    }
            requested:
            _font.Get(Ref, _fs20, out var ref20);
            _font.Get(Ref, _fs15, out var ref15);
            _font.Flush();
            _mat.mainTexture = _font.Texture;
            _mat.SetFloat("_Bright", bright);

            for (int i = 0; i < gl.Count; i++)
            {
                var g = gl[i];
                if (!g.Valid) continue;
                bool big = g.Size >= 20;
                int fs = big ? _fs20 : _fs15;
                if (!_font.Get(g.Ch, fs, out var ci)) continue;
                var m = For(g.Size); var r = big ? ref20 : ref15;
                // Screen coordinates: y up, frame row 0 at the top.
                float sx(float lx) => screen.x + lx * s;
                float sy(float ly) => screen.y + screen.height - ly * s;
                float baseY = g.Ch < 0x80
                    ? sy(g.Y + m.Baseline)
                    : sy(g.Y + (m.InkTop + m.InkBottom) * 0.5f) - (r.minY + r.maxY) * 0.5f;
                float penX = sx(g.X) + (g.W * s - ci.advance) * 0.5f;
                float x0 = penX + ci.minX, x1 = penX + ci.maxX, y0 = baseY + ci.minY, y1 = baseY + ci.maxY;
                // Clip to the original clip rectangle.
                float cx0 = sx(g.Cx0), cx1 = sx(g.Cx1), cy1 = sy(g.Cy0), cy0 = sy(g.Cy1);
                float qx0 = Mathf.Max(x0, cx0), qx1 = Mathf.Min(x1, cx1), qy0 = Mathf.Max(y0, cy0), qy1 = Mathf.Min(y1, cy1);
                if (qx1 <= qx0 || qy1 <= qy0 || x1 <= x0 || y1 <= y0) continue;
                float u0 = (qx0 - x0) / (x1 - x0), u1 = (qx1 - x0) / (x1 - x0), v0 = (qy0 - y0) / (y1 - y0), v1 = (qy1 - y0) / (y1 - y0);
                Vector2 uv(float u, float v) => ci.uvBottomLeft + (ci.uvBottomRight - ci.uvBottomLeft) * u + (ci.uvTopLeft - ci.uvBottomLeft) * v;
                int b = _v.Count;
                _v.Add(new Vector3(qx0, qy0)); _v.Add(new Vector3(qx1, qy0)); _v.Add(new Vector3(qx1, qy1)); _v.Add(new Vector3(qx0, qy1));
                _uv.Add(uv(u0, v0)); _uv.Add(uv(u1, v0)); _uv.Add(uv(u1, v1)); _uv.Add(uv(u0, v1));
                var c = Rgb(g.Color);
                _c.Add(c); _c.Add(c); _c.Add(c); _c.Add(c);
                _tri.Add(b); _tri.Add(b + 2); _tri.Add(b + 1); _tri.Add(b); _tri.Add(b + 3); _tri.Add(b + 2);
            }
            foreach (var f in _freeShown)
            {
                float pen = f.X, baseY = Screen.height - f.Y - f.Px * 0.88f;
                foreach (char ch in f.S)
                {
                    if (!_font.Get(ch, f.Px, out var ci)) continue;
                    int b = _v.Count;
                    _v.Add(new Vector3(pen + ci.minX, baseY + ci.minY)); _v.Add(new Vector3(pen + ci.maxX, baseY + ci.minY));
                    _v.Add(new Vector3(pen + ci.maxX, baseY + ci.maxY)); _v.Add(new Vector3(pen + ci.minX, baseY + ci.maxY));
                    _uv.Add(ci.uvBottomLeft); _uv.Add(ci.uvBottomRight); _uv.Add(ci.uvTopRight); _uv.Add(ci.uvTopLeft);
                    _c.Add(f.C); _c.Add(f.C); _c.Add(f.C); _c.Add(f.C);
                    _tri.Add(b); _tri.Add(b + 2); _tri.Add(b + 1); _tri.Add(b); _tri.Add(b + 3); _tri.Add(b + 2);
                    pen += ci.advance;
                }
            }
            _mesh.Clear();
            _mesh.SetVertices(_v); _mesh.SetUVs(0, _uv); _mesh.SetColors(_c); _mesh.SetTriangles(_tri, 0);
            _mesh.bounds = new Bounds(new Vector3(screen.center.x, screen.center.y, 0), new Vector3(1e5f, 1e5f, 10));
        }

        static Color32 Rgb(ushort c)
        {
            int r = (c >> 11) & 31, g = (c >> 5) & 63, b = c & 31;
            return new Color32((byte)(r * 255 / 31), (byte)(g * 255 / 63), (byte)(b * 255 / 31), 255);
        }
    }
}
