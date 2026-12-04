using System.Collections.Generic;
using UnityEngine;

namespace Sango2.Platform
{
    /// <summary>Placement of one glyph: box relative to the pen on the baseline (y up), advance, atlas UVs.</summary>
    struct GlyphInfo
    {
        public float minX, minY, maxX, maxY, advance;
        public Vector2 uvBottomLeft, uvBottomRight, uvTopLeft, uvTopRight;
    }

    /// <summary>Where the text overlay gets its glyphs: request a frame's characters first, then read them.</summary>
    abstract class GlyphSource
    {
        public abstract void Request(string s, int px);
        public abstract bool Get(char ch, int px, out GlyphInfo g);
        public abstract Texture Texture { get; }
        /// <summary>Uploads glyphs added since the last call.</summary>
        public virtual void Flush() { }

        // Simplified-only forms: a font without them (for example a fallback face) draws these as empty cells,
        // while shared characters such as 国 look fine.
        public const string Probe = "传戏资测选头补检将国";

        public bool HasSimplified()
        {
            Request(Probe, 48);
            foreach (char ch in Probe)
                if (!Get(ch, 48, out var g) || g.maxX - g.minX < 16 || g.maxY - g.minY < 16) return false;
            return true;
        }
    }

    /// <summary>A Unity dynamic OS font (desktop: Microsoft YaHei and the like).</summary>
    sealed class UnityFontGlyphs : GlyphSource
    {
        readonly Font _f;
        public UnityFontGlyphs(Font f) { _f = f; }
        public override void Request(string s, int px) => _f.RequestCharactersInTexture(s, px);
        public override Texture Texture => _f.material.mainTexture;
        public override bool Get(char ch, int px, out GlyphInfo g)
        {
            g = default;
            if (!_f.GetCharacterInfo(ch, out var ci, px)) return false;
            g.minX = ci.minX; g.maxX = ci.maxX; g.minY = ci.minY; g.maxY = ci.maxY; g.advance = ci.advance;
            g.uvBottomLeft = ci.uvBottomLeft; g.uvBottomRight = ci.uvBottomRight; g.uvTopLeft = ci.uvTopLeft; g.uvTopRight = ci.uvTopRight;
            return true;
        }
    }

    /// <summary>
    /// Glyphs rendered by the platform (iOS CoreText, Plugins/iOS/Sango2Glyphs.mm) into a 2048² alpha atlas packed in
    /// shelves. When the atlas fills up it starts over; glyphs still needed come back on the next request.
    /// </summary>
    sealed class NativeGlyphs : GlyphSource
    {
#if UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern int Sango2_RenderGlyph(int ch, int px, byte[] buf, int cap, float[] m);
        public static bool Available => true;
#else
        static int Sango2_RenderGlyph(int ch, int px, byte[] buf, int cap, float[] m) => 0;
        public static bool Available => false;
#endif
        const int Size = 2048, Cap = 256;
        readonly Texture2D _tex = new Texture2D(Size, Size, TextureFormat.Alpha8, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "Sango2Glyphs" };
        readonly byte[] _pixels = new byte[Size * Size];
        readonly byte[] _buf = new byte[Cap * Cap];
        readonly float[] _m = new float[5];
        readonly Dictionary<long, GlyphInfo> _cache = new Dictionary<long, GlyphInfo>();
        readonly HashSet<long> _missing = new HashSet<long>();
        int _shelfX, _shelfY, _shelfH;
        bool _dirty = true;

        public override Texture Texture => _tex;

        static long Key(char ch, int px) => ((long)px << 16) | ch;

        public override void Request(string s, int px)
        {
            foreach (char ch in s)
            {
                long k = Key(ch, px);
                if (_cache.ContainsKey(k) || _missing.Contains(k)) continue;
                if (Sango2_RenderGlyph(ch, px, _buf, Cap, _m) == 0) { _missing.Add(k); continue; }
                int w = (int)_m[2], h = (int)_m[3];
                var g = new GlyphInfo { minX = _m[0], minY = _m[1], maxX = _m[0] + w, maxY = _m[1] + h, advance = _m[4] };
                if (w > 0 && h > 0)
                {
                    if (_shelfX + w > Size) { _shelfX = 0; _shelfY += _shelfH + 1; _shelfH = 0; }
                    if (_shelfY + h > Size) { Reset(); }
                    int ax = _shelfX, ay = _shelfY;
                    for (int r = 0; r < h; r++)   // CoreText rows are top first; texture rows bottom first
                        System.Buffer.BlockCopy(_buf, r * w, _pixels, (ay + h - 1 - r) * Size + ax, w);
                    _shelfX += w + 1; if (h > _shelfH) _shelfH = h;
                    float u0 = (float)ax / Size, v0 = (float)ay / Size, u1 = (float)(ax + w) / Size, v1 = (float)(ay + h) / Size;
                    g.uvBottomLeft = new Vector2(u0, v0); g.uvBottomRight = new Vector2(u1, v0);
                    g.uvTopLeft = new Vector2(u0, v1); g.uvTopRight = new Vector2(u1, v1);
                    _dirty = true;
                }
                _cache[k] = g;
            }
        }

        void Reset()
        {
            _cache.Clear(); System.Array.Clear(_pixels, 0, _pixels.Length);
            _shelfX = _shelfY = _shelfH = 0; _dirty = true;
        }

        public override bool Get(char ch, int px, out GlyphInfo g) => _cache.TryGetValue(Key(ch, px), out g);

        public override void Flush()
        {
            if (!_dirty) return;
            _dirty = false;
            _tex.SetPixelData(_pixels, 0);
            _tex.Apply(false, false);
        }
    }
}
