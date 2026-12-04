using Sango2.Data;
using UnityEngine;

namespace Sango2.Platform
{
    /// <summary>
    /// Owns the logical framebuffer and presents it inside the screen's safe area.
    /// The logical height is always 480 (the original game's); the width follows the safe area's
    /// aspect ratio (640 on 4:3, about 1000-1040 on a landscape iPhone), so views that can show more
    /// of the world do, and fixed 640×480 screens are centred. It reacts to rotation and resizes.
    /// </summary>
    public sealed class GameDisplay : MonoBehaviour
    {
        public const int LogicalHeight = 480;
        public const int MinWidth = 640, MaxWidth = 1200;

        public FrameBuffer Frame { get; private set; }
        public Rect ScreenRect { get; private set; }   // where the frame is drawn, in screen pixels (origin bottom-left)
        public int Width => Frame.Width;
        public int Height => Frame.Height;
        /// <summary>X offset of a centred 640-wide panel.</summary>
        public int CenterX => (Frame.Width - 640) / 2;
        public event System.Action Resized;

        Texture2D _tex;
        Material _mat;
        Camera _cam;
        Rect _lastSafe;
        Vector2Int _lastScreen;
        Mesh _quad;
        GameObject _quadGo;
        TextOverlay _text;
        /// <summary>The system-font text layer, or null when the device has no CJK font.</summary>
        internal TextOverlay TextLayer => _text;
        ushort[] _upload;

        void Awake()
        {
            _cam = gameObject.AddComponent<Camera>();
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = Color.black;
            _cam.orthographic = true;
            _cam.nearClipPlane = 0.1f; _cam.farClipPlane = 100f;
            _cam.useOcclusionCulling = false;
            _cam.allowHDR = false;
            _cam.allowMSAA = false;
            _mat = new Material(Resources.Load<Shader>("Sango2Present"));
            _quad = new Mesh();
            _quad.vertices = new[] { new Vector3(0, 0), new Vector3(1, 0), new Vector3(1, 1), new Vector3(0, 1) };
            // The framebuffer row 0 is the top of the screen, so flip v.
            _quad.uv = new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0) };
            _quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            // One quad in front of an orthographic camera measured in screen pixels.
            _quadGo = new GameObject("Frame");
            DontDestroyOnLoad(_quadGo);   // not a child: the camera object moves when the screen size changes
            _quadGo.AddComponent<MeshFilter>().sharedMesh = _quad;
            var mr = _quadGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            var map = Resources.Load<TextAsset>("Big5Map");
            HiText.SetMap(map != null ? map.bytes : null);
            try { _text = new TextOverlay(); } catch (System.Exception e) { Debug.LogWarning("System font unavailable: " + e.Message); }
            if (_text == null || !_text.Ok) { _text = null; HiText.Enabled = false; }
            Layout(true);
        }

        void Update() => Layout(false);

        void Layout(bool force)
        {
            var safe = Screen.safeArea;
            var scr = new Vector2Int(Screen.width, Screen.height);
            if (!force && safe == _lastSafe && scr == _lastScreen) return;
            _lastSafe = safe; _lastScreen = scr;
            if (safe.width < 1 || safe.height < 1) safe = new Rect(0, 0, scr.x, scr.y);

            float aspect = safe.width / safe.height;
            int w = Mathf.Clamp(Mathf.RoundToInt(LogicalHeight * aspect / 2f) * 2, MinWidth, MaxWidth);
            // Fit the logical frame into the safe area (letterbox only when the aspect is outside the clamp).
            float scale = Mathf.Min(safe.width / w, safe.height / LogicalHeight);
            float dw = w * scale, dh = LogicalHeight * scale;
            ScreenRect = new Rect(safe.x + (safe.width - dw) / 2f, safe.y + (safe.height - dh) / 2f, dw, dh);
            _cam.orthographicSize = scr.y / 2f;
            _cam.transform.position = new Vector3(scr.x / 2f, scr.y / 2f, -10f);
            _quadGo.transform.position = new Vector3(ScreenRect.x, ScreenRect.y, 0f);
            _quadGo.transform.localScale = new Vector3(ScreenRect.width, ScreenRect.height, 1f);

            if (Frame == null || Frame.Width != w)
            {
                var old = Frame;
                Frame = new FrameBuffer(w, LogicalHeight);
                HiText.Target = Frame; HiText.Clear();
                _upload = new ushort[Frame.Pixels.Length];
                if (_tex != null) Destroy(_tex);
                _tex = new Texture2D(w, LogicalHeight, TextureFormat.RGB565, false, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    name = "Sango2Frame"
                };
                _mat.mainTexture = _tex;
                if (old != null) Resized?.Invoke();
            }
        }

        /// <summary>Fade level 0 (black) .. 16 (full), like the original palette fades.</summary>
        public int Brightness = 16;

        /// <summary>Uploads the framebuffer; call once per frame after drawing.</summary>
        public void Present()
        {
            float bright = Mathf.Clamp(Brightness, 0, 16) / 16f;
            _mat.SetFloat("_Bright", bright);
            var pixels = Frame.Pixels;
            if (_text != null)
            {
                // Intact glyphs are taken out of the uploaded frame and redrawn at screen resolution.
                if (HiText.Glyphs.Count > 0)
                {
                    System.Array.Copy(pixels, _upload, pixels.Length);
                    if (HiText.Resolve(pixels, _upload) > 0) pixels = _upload;
                }
                _text.Build(ScreenRect, Frame.Width, Frame.Height, bright);
                HiText.Clear();
            }
            _tex.SetPixelData(pixels, 0);
            _tex.Apply(false, false);
        }

        /// <summary>Screen pixel (origin bottom-left) to logical coordinates (origin top-left).</summary>
        public Vector2Int ToLogical(Vector2 screen)
        {
            var r = ScreenRect;
            float x = (screen.x - r.x) / r.width * Frame.Width;
            float y = (1f - (screen.y - r.y) / r.height) * Frame.Height;
            return new Vector2Int(Mathf.FloorToInt(x), Mathf.FloorToInt(y));
        }
    }
}
