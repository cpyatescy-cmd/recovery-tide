using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace RecoveryTide.Unity
{
    /// <summary>
    /// R8b IMGUI theme + drawing helpers (GDD 11.5 palette & typography; TECH_SPEC 5.4).
    /// Everything is procedural: 1x1 colour textures, cached rounded 9-slice textures generated at runtime, built-in font only.
    /// No external images, fonts or packages. All rects are expressed in the 1400x900 reference virtual canvas and mapped
    /// through R(x,y,w,h) using the current scale/offset (BeginFrame).
    /// </summary>
    public static class HudTheme
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // ---- layout transform (set every OnGUI by GameHud) ----
        public static float S = 1f, Ox = 0f, Oy = 0f;

        public static void BeginFrame(float scale, float ox, float oy) { S = scale; Ox = ox; Oy = oy; }

        /// <summary>Virtual 1400x900 reference rect -> screen pixels.</summary>
        public static Rect R(float x, float y, float w, float h) { return new Rect(Ox + x * S, Oy + y * S, w * S, h * S); }

        // ---- palette (GDD 11.5) ----
        public static readonly Color BgGlass = Hex("#0E130F", 0.90f);
        public static readonly Color BgGlassDeep = Hex("#0A0F0C", 0.94f);
        public static readonly Color BgRaised = Hex("#161D17", 0.95f);
        public static readonly Color Border = Hex("#3C4A3A", 0.95f);
        public static readonly Color BorderSoft = Hex("#2A3529", 0.90f);
        public static readonly Color Text = Hex("#EDE6D2", 1f);
        public static readonly Color Muted = Hex("#9AA38F", 1f);
        public static readonly Color Amber = Hex("#F2B84B", 1f);
        public static readonly Color Green = Hex("#7CD98E", 1f);
        public static readonly Color Cyan = Hex("#5FC6D6", 1f);
        public static readonly Color Red = Hex("#E5604A", 1f);
        public static readonly Color CrimsonDark = Hex("#7E2A26", 1f);
        public static readonly Color Olive = Hex("#8C9A5B", 1f);
        public static readonly Color Sand = Hex("#D9C79A", 1f);
        public static readonly Color Dim = Hex("#000000", 0.58f);
        public static readonly Color DimHeavy = Hex("#000000", 0.74f);

        /// <summary>Eight resource accents (GDD 11.4 icons): food wheat, water cyan, med rose, mats brick, fuel amber, ammo red, parts steel, pers green.</summary>
        public static readonly Color[] ResColors = new Color[]
        {
            Hex("#E3C36B"), Hex("#5FC6D6"), Hex("#F08A7A"), Hex("#BFA57C"),
            Hex("#F2B84B"), Hex("#E5604A"), Hex("#A9BCC4"), Hex("#7CD98E")
        };
        /// <summary>Short resource labels for chips (8).</summary>
        public static readonly string[] ResShort = new string[] { "FOOD", "WATER", "MED", "MATS", "FUEL", "AMMO", "PARTS", "PERS" };
        /// <summary>Compact cost codes (8).</summary>
        public static readonly string[] ResCode = new string[] { "F", "W", "Md", "M", "Fu", "A", "P", "Pe" };
        /// <summary>Full resource names (8).</summary>
        public static readonly string[] ResNames = new string[] { "Food", "Water", "Medicine", "Materials", "Fuel", "Ammo", "Parts", "Personnel" };

        // ---- palette serialisation for DebugSnapshot ----
        public static Dictionary<string, string> PaletteHex()
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            d["bg_glass"] = "#0E130F"; d["bg_raised"] = "#161D17"; d["border"] = "#3C4A3A";
            d["text"] = "#EDE6D2"; d["text_muted"] = "#9AA38F"; d["amber"] = "#F2B84B";
            d["green"] = "#7CD98E"; d["cyan"] = "#5FC6D6"; d["red"] = "#E5604A";
            d["crimson_dark"] = "#7E2A26"; d["olive"] = "#8C9A5B"; d["sand"] = "#D9C79A";
            return d;
        }

        public static Color Hex(string hex, float a = 1f)
        {
            if (string.IsNullOrEmpty(hex)) return new Color(1f, 1f, 1f, a);
            if (hex[0] == '#') hex = hex.Substring(1);
            if (hex.Length < 6) return new Color(1f, 1f, 1f, a);
            int r = ParseHex2(hex, 0), g = ParseHex2(hex, 2), b = ParseHex2(hex, 4);
            return new Color(r / 255f, g / 255f, b / 255f, a);
        }

        static int ParseHex2(string s, int i)
        {
            return HexVal(s[i]) * 16 + HexVal(s[i + 1]);
        }

        static int HexVal(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return 0;
        }

        public static Color A(Color c, float a) { return new Color(c.r, c.g, c.b, a); }
        public static Color Mix(Color a, Color b, float t) { return Color.Lerp(a, b, Mathf.Clamp01(t)); }

        public static float Px(float v) { return v * S; }
        public static int FontPx(int basePx) { return Mathf.Max(7, Mathf.RoundToInt(basePx * S)); }

        // ---- number / text formatting ----
        public static string Num(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "0";
            double r = Math.Round(v);
            if (Math.Abs(v - r) < 0.05) return ((long)r).ToString(Inv);
            if (Math.Abs(v) >= 100.0) return r.ToString(Inv);
            if (Math.Abs(v) >= 10.0) return v.ToString("0.#", Inv);
            return v.ToString("0.##", Inv);
        }

        public static string Signed(double v)
        {
            if (Math.Abs(v) < 0.05) return "0";
            return (v > 0 ? "+" : "-") + Num(Math.Abs(v));
        }

        /// <summary>Compact cost list, e.g. "M24 P10 Pe8" (empty string for zero cost).</summary>
        public static string CostText(double[] cost)
        {
            if (cost == null) return "";
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < 8 && i < cost.Length; i++)
            {
                if (cost[i] <= 1e-9) continue;
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(ResCode[i]).Append(Num(cost[i]));
            }
            return sb.Length == 0 ? "-" : sb.ToString();
        }

        /// <summary>Full cost list, e.g. "Materials 24, Parts 10".</summary>
        public static string CostLong(double[] cost)
        {
            if (cost == null) return "none";
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < 8 && i < cost.Length; i++)
            {
                if (cost[i] <= 1e-9) continue;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(ResNames[i]).Append(' ').Append(Num(cost[i]));
            }
            return sb.Length == 0 ? "none" : sb.ToString();
        }

        public static string CargoText(double[] cargo, int maxItems)
        {
            if (cargo == null) return "";
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            int n = 0;
            for (int i = 0; i < 8 && i < cargo.Length; i++)
            {
                if (cargo[i] <= 1e-6) continue;
                if (n >= maxItems) { sb.Append(" +"); break; }
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(ResCode[i]).Append(Num(cargo[i]));
                n++;
            }
            return sb.ToString();
        }

        // ================================================================ runtime resources (lazy)
        static Texture2D whiteTex;
        static readonly Dictionary<string, Texture2D> roundTex = new Dictionary<string, Texture2D>();
        static readonly Dictionary<string, GUIStyle> roundStyles = new Dictionary<string, GUIStyle>();
        static float stylesScale = -1f;

        // cached text styles (rebuilt when the scale changes)
        public static GUIStyle Header;        // 14 bold caps
        public static GUIStyle HeaderSm;      // 12 bold caps
        public static GUIStyle LabelCaps;     // 11 bold caps
        public static GUIStyle LabelCaps10;   // 10 bold caps
        public static GUIStyle Body;          // 12
        public static GUIStyle BodyWrap;      // 12 wrap clip
        public static GUIStyle BodyLg;        // 13
        public static GUIStyle BodyLgWrap;    // 13 wrap clip
        public static GUIStyle NumSm;         // 11 bold
        public static GUIStyle NumLg;         // 13 bold
        public static GUIStyle Small;          // 10
        public static GUIStyle SmallWrap;     // 10 wrap clip
        public static GUIStyle Tiny;          // 9
        public static GUIStyle TinyWrap;      // 9 wrap clip
        public static GUIStyle LogSt;         // 11
        public static GUIStyle LogWrap;       // 11 wrap clip
        public static GUIStyle ModalTitle;    // 18 bold
        public static GUIStyle ModalTitleLg;  // 24 bold
        public static GUIStyle Btn;           // 12 bold centred

        public static bool IsRepaint
        {
            get { return Event.current != null && Event.current.type == EventType.Repaint; }
        }

        static GUIStyle Mk(FontStyle fs, int px, TextAnchor anchor, bool wrap, bool clip)
        {
            GUIStyle st = new GUIStyle(GUI.skin != null ? GUI.skin.label : new GUIStyle());
            st.font = null;
            st.fontSize = FontPx(px);
            st.fontStyle = fs;
            st.alignment = anchor;
            st.wordWrap = wrap;
            st.richText = false;
            st.clipping = clip ? TextClipping.Clip : TextClipping.Overflow;
            st.padding = new RectOffset(0, 0, 0, 0);
            st.margin = new RectOffset(0, 0, 0, 0);
            st.normal.textColor = Color.white;
            st.hover.textColor = Color.white;
            st.active.textColor = Color.white;
            st.focused.textColor = Color.white;
            return st;
        }

        /// <summary>Creates textures/styles + font styles. Must be called from OnGUI (uses GUI.skin).</summary>
        public static void EnsureStyles(float scale)
        {
            if (whiteTex == null)
            {
                whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                whiteTex.hideFlags = HideFlags.HideAndDontSave;
                whiteTex.SetPixel(0, 0, Color.white);
                whiteTex.Apply(false, false);
                whiteTex.filterMode = FilterMode.Bilinear;
            }
            if (Mathf.Abs(stylesScale - scale) < 0.002f && Header != null) return;
            stylesScale = scale;
            Header = Mk(FontStyle.Bold, 14, TextAnchor.MiddleLeft, false, true);
            HeaderSm = Mk(FontStyle.Bold, 12, TextAnchor.MiddleLeft, false, true);
            LabelCaps = Mk(FontStyle.Bold, 11, TextAnchor.MiddleLeft, false, true);
            LabelCaps10 = Mk(FontStyle.Bold, 10, TextAnchor.MiddleLeft, false, true);
            Body = Mk(FontStyle.Normal, 12, TextAnchor.MiddleLeft, false, true);
            BodyWrap = Mk(FontStyle.Normal, 12, TextAnchor.UpperLeft, true, true);
            BodyLg = Mk(FontStyle.Normal, 13, TextAnchor.MiddleLeft, false, true);
            BodyLgWrap = Mk(FontStyle.Normal, 13, TextAnchor.UpperLeft, true, true);
            NumSm = Mk(FontStyle.Bold, 11, TextAnchor.MiddleLeft, false, true);
            NumLg = Mk(FontStyle.Bold, 13, TextAnchor.MiddleLeft, false, true);
            Small = Mk(FontStyle.Normal, 10, TextAnchor.MiddleLeft, false, true);
            SmallWrap = Mk(FontStyle.Normal, 10, TextAnchor.UpperLeft, true, true);
            Tiny = Mk(FontStyle.Normal, 9, TextAnchor.MiddleLeft, false, true);
            TinyWrap = Mk(FontStyle.Normal, 9, TextAnchor.UpperLeft, true, true);
            LogSt = Mk(FontStyle.Normal, 11, TextAnchor.MiddleLeft, false, true);
            LogWrap = Mk(FontStyle.Normal, 11, TextAnchor.UpperLeft, true, true);
            ModalTitle = Mk(FontStyle.Bold, 18, TextAnchor.MiddleLeft, false, true);
            ModalTitleLg = Mk(FontStyle.Bold, 24, TextAnchor.MiddleCenter, false, true);
            Btn = Mk(FontStyle.Bold, 12, TextAnchor.MiddleCenter, false, true);
        }

        // ---- rounded 9-slice texture + style (radius r, 1px border) ----
        static string Key(Color c) { return ((int)(Mathf.Clamp01(c.r) * 255f)).ToString("X2") + ((int)(Mathf.Clamp01(c.g) * 255f)).ToString("X2") + ((int)(Mathf.Clamp01(c.b) * 255f)).ToString("X2") + ((int)(Mathf.Clamp01(c.a) * 255f)).ToString("X2"); }

        static Texture2D MakeRoundTex(int r, Color fill, Color border)
        {
            int n = 2 * r + 2;
            Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            t.hideFlags = HideFlags.HideAndDontSave;
            t.filterMode = FilterMode.Bilinear;
            t.wrapMode = TextureWrapMode.Clamp;
            Color[] px = new Color[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    bool corner = false, topLeft = false, topRight = false, botLeft = false, botRight = false;
                    float cx = 0f, cy = 0f;
                    if (x < r && y < r) { corner = true; topLeft = true; cx = r; cy = r; }
                    else if (x >= n - r && y < r) { corner = true; topRight = true; cx = n - r; cy = r; }
                    else if (x < r && y >= n - r) { corner = true; botLeft = true; cx = r; cy = n - r; }
                    else if (x >= n - r && y >= n - r) { corner = true; botRight = true; cx = n - r; cy = n - r; }
                    Color c;
                    if (corner)
                    {
                        float dx = (x + 0.5f) - cx, dy = (y + 0.5f) - cy;
                        float dist = Mathf.Sqrt(dx * dx + dy * dy);
                        float outer = r - 0.05f;
                        if (dist > outer + 0.5f) c = new Color(border.r, border.g, border.b, 0f);
                        else
                        {
                            float aa = Mathf.Clamp01(outer + 0.5f - dist);
                            Color baseC = dist > r - 1.25f ? border : fill;
                            c = new Color(baseC.r, baseC.g, baseC.b, baseC.a * aa);
                        }
                    }
                    else if (x == 0 || y == 0 || x == n - 1 || y == n - 1) c = border;
                    else c = fill;
                    px[y * n + x] = c;
                }
            }
            t.SetPixels(px);
            t.Apply(false, false);
            return t;
        }

        static GUIStyle RoundStyle(int radius, Color fill, Color border)
        {
            if (radius <= 1) radius = 1;
            string k = radius + "|" + Key(fill) + "|" + Key(border);
            GUIStyle st;
            if (roundStyles.TryGetValue(k, out st)) return st;
            Texture2D t;
            if (!roundTex.TryGetValue(k, out t))
            {
                t = MakeRoundTex(radius, fill, border);
                roundTex[k] = t;
            }
            st = new GUIStyle();
            st.normal.background = t;
            st.border = new RectOffset(radius, radius, radius, radius);
            st.stretchWidth = true; st.stretchHeight = true;
            st.margin = new RectOffset(0, 0, 0, 0);
            st.padding = new RectOffset(0, 0, 0, 0);
            st.imagePosition = ImagePosition.ImageOnly;
            roundStyles[k] = st;
            return st;
        }

        // ================================================================ primitives
        public static void Fill(Rect r, Color c)
        {
            if (!IsRepaint || whiteTex == null || r.width <= 0f || r.height <= 0f) return;
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, whiteTex);
            GUI.color = old;
        }

        public static void Frame(Rect r, Color c, float thickness = 1f)
        {
            if (!IsRepaint) return;
            float t = Mathf.Max(1f, thickness * S);
            Fill(new Rect(r.x, r.y, r.width, t), c);
            Fill(new Rect(r.x, r.yMax - t, r.width, t), c);
            Fill(new Rect(r.x, r.y, t, r.height), c);
            Fill(new Rect(r.xMax - t, r.y, t, r.height), c);
        }

        /// <summary>Rounded panel with 1px border (procedural 9-slice; radius in virtual px scaled by S).</summary>
        public static void Panel(Rect r, Color fill, Color border, int radius = 4)
        {
            if (!IsRepaint || r.width <= 0f || r.height <= 0f) return;
            int rr = Mathf.Max(1, Mathf.RoundToInt(radius * S));
            GUIStyle st = RoundStyle(rr, fill, border);
            GUI.Box(r, GUIContent.none, st);
        }

        public static void Panel(Rect r, Color fill, Color border, int radius, float borderAlpha) { Panel(r, fill, A(border, borderAlpha), radius); }

        public static void Label(Rect r, string text, GUIStyle st, Color col)
        {
            if (!IsRepaint || string.IsNullOrEmpty(text) || st == null) return;
            Color old = GUI.contentColor;
            GUI.contentColor = col;
            GUI.Label(r, text, st);
            GUI.contentColor = old;
        }

        public static void LabelShadow(Rect r, string text, GUIStyle st, Color col, Color shadow)
        {
            if (!IsRepaint || string.IsNullOrEmpty(text) || st == null) return;
            float o = Mathf.Max(1f, Px(1f));
            Label(new Rect(r.x + o, r.y + o, r.width, r.height), text, st, shadow);
            Label(r, text, st, col);
        }

        public static void LabelR(Rect r, string text, GUIStyle st, Color col)
        {
            if (!IsRepaint || string.IsNullOrEmpty(text) || st == null) return;
            Color old = GUI.contentColor;
            GUI.contentColor = col;
            GUIStyle st2 = st; // alignment: right-aligned labels are drawn with a right-anchored style created on the fly
            GUIStyle right = RightVersion(st);
            GUI.Label(r, text, right);
            GUI.contentColor = old;
        }

        public static void LabelC(Rect r, string text, GUIStyle st, Color col)
        {
            if (!IsRepaint || string.IsNullOrEmpty(text) || st == null) return;
            Color old = GUI.contentColor;
            GUI.contentColor = col;
            GUI.Label(r, text, CenterVersion(st));
            GUI.contentColor = old;
        }

        static readonly Dictionary<GUIStyle, GUIStyle> rightCache = new Dictionary<GUIStyle, GUIStyle>();
        static readonly Dictionary<GUIStyle, GUIStyle> centerCache = new Dictionary<GUIStyle, GUIStyle>();

        static GUIStyle RightVersion(GUIStyle st)
        {
            GUIStyle o;
            if (rightCache.TryGetValue(st, out o) && o.fontSize == st.fontSize) return o;
            o = new GUIStyle(st);
            o.alignment = st.wordWrap ? TextAnchor.UpperRight : TextAnchor.MiddleRight;
            rightCache[st] = o;
            return o;
        }

        static GUIStyle CenterVersion(GUIStyle st)
        {
            GUIStyle o;
            if (centerCache.TryGetValue(st, out o) && o.fontSize == st.fontSize) return o;
            o = new GUIStyle(st);
            o.alignment = st.wordWrap ? TextAnchor.UpperCenter : TextAnchor.MiddleCenter;
            centerCache[st] = o;
            return o;
        }

        public static float TextW(string text, GUIStyle st)
        {
            if (string.IsNullOrEmpty(text) || st == null) return 0f;
            return st.CalcSize(new GUIContent(text)).x;
        }

        public static float TextH(string text, GUIStyle st, float width)
        {
            if (string.IsNullOrEmpty(text) || st == null) return 0f;
            return st.CalcHeight(new GUIContent(text), Mathf.Max(4f, width));
        }

        /// <summary>Truncates text with ".." so it fits maxW pixels in the given style.</summary>
        public static string Fit(string text, GUIStyle st, float maxW)
        {
            if (string.IsNullOrEmpty(text) || st == null) return text ?? "";
            if (maxW <= 4f) return "";
            if (st.CalcSize(new GUIContent(text)).x <= maxW) return text;
            int n = text.Length;
            while (n > 1)
            {
                n--;
                string t = text.Substring(0, n).TrimEnd() + "..";
                if (st.CalcSize(new GUIContent(t)).x <= maxW) return t;
            }
            return "..";
        }

        /// <summary>Progress bar: background + fill fraction (clamped 0..1).</summary>
        public static void Bar(Rect r, float frac, Color fill, Color bg)
        {
            if (!IsRepaint) return;
            Fill(r, bg);
            float f = Mathf.Clamp01(frac);
            if (f > 0.001f) Fill(new Rect(r.x, r.y, r.width * f, r.height), fill);
        }

        public static void Line(Vector2 a, Vector2 b, Color c, float width = 1.5f)
        {
            if (!IsRepaint || whiteTex == null) return;
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 0.01f) return;
            float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            Matrix4x4 old = GUI.matrix;
            Color oldC = GUI.color;
            GUIUtility.RotateAroundPivot(ang, a);
            GUI.color = c;
            float w = Mathf.Max(1f, width * S);
            GUI.DrawTexture(new Rect(a.x, a.y - w * 0.5f, len, w), whiteTex);
            GUI.color = oldC;
            GUI.matrix = old;
        }

        public static bool Hover(Rect r)
        {
            Event e = Event.current;
            if (e == null) return false;
            return r.Contains(e.mousePosition);
        }

        /// <summary>Invisible IMGUI button over a custom-drawn card (works on every event type; honours GUI.enabled).</summary>
        public static bool Hit(Rect r, bool enabled)
        {
            bool prev = GUI.enabled;
            GUI.enabled = prev && enabled;
            bool clk = GUI.Button(r, GUIContent.none, GUIStyle.none);
            GUI.enabled = prev;
            return clk && enabled && prev;
        }

        /// <summary>
        /// Themed button: 28px tall reference (height = rect height), procedural rounded fill, 1px accent border, centred bold caps label.
        /// Returns true on click. Disabled buttons draw dimmed and never fire.
        /// </summary>
        public static bool Button(Rect r, string text, bool enabled, Color accent)
        {
            return Button(r, text, enabled, accent, false);
        }

        /// <summary>H4 audio hook: raised on real button clicks (wired to AudioDirector.Ui by Boot).</summary>
        public static Action<string> OnUiSound;

        public static bool Button(Rect r, string text, bool enabled, Color accent, bool active)
        {
            bool prev = GUI.enabled;
            bool hov = enabled && prev && r.Contains(Event.current.mousePosition);
            Color fill = active ? Mix(BgRaised, accent, 0.30f) : (enabled ? (hov ? Mix(BgRaised, accent, 0.22f) : BgRaised) : A(BgRaised, 0.70f));
            fill.a = active ? 0.98f : (enabled ? 0.96f : 0.72f);
            Color border = !enabled ? A(Border, 0.55f) : (active ? Color.white : (hov ? Mix(accent, Color.white, 0.35f) : A(accent, 0.85f)));
            if (enabled) border.a = 1f; else border.a = 0.5f;
            Panel(r, fill, border, 3);
            Color tc = !enabled ? A(Muted, 0.55f) : (active ? Color.white : (hov ? Color.white : accent));
            tc = Mix(tc, Text, 0.35f);
            if (enabled) tc.a = 1f;
            // keep accent hue readable: label uses text colour, accent stays on border
            tc = !enabled ? A(Muted, 0.55f) : (hov || active ? Color.white : Mix(Text, accent, 0.45f));
            GUIStyle st = Btn;
            if (text != null && st != null && TextW(text, st) > r.width - Px(8f))
            {
                GUIStyle fitSt = TinyButtonStyle(st);
                Color oldC = GUI.contentColor;
                GUI.contentColor = tc;
                if (IsRepaint) GUI.Label(r, Fit(text, fitSt, r.width - Px(6f)), CenterVersion(fitSt));
                GUI.contentColor = oldC;
            }
            else if (IsRepaint)
            {
                Color oldC = GUI.contentColor;
                GUI.contentColor = tc;
                GUI.Label(r, text ?? "", CenterVersion(st));
                GUI.contentColor = oldC;
            }
            GUI.enabled = prev && enabled;
            bool clk = GUI.Button(r, GUIContent.none, GUIStyle.none);
            GUI.enabled = prev;
            bool fired = clk && enabled && prev;
            if (fired && OnUiSound != null) OnUiSound("click");
            return fired;
        }

        /// <summary>H4/H2 custom horizontal slider (0..1): click or drag inside the rect. Call once per OnGUI event; returns the new value.</summary>
        public static float Slider(Rect r, float value, Color accent)
        {
            Event e = Event.current;
            if (e == null) return value;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    if (r.Contains(e.mousePosition) && GUI.enabled)
                    {
                        GUIUtility.hotControl = id;
                        value = Mathf.Clamp01((e.mousePosition.x - r.x) / Mathf.Max(1f, r.width));
                        e.Use();
                    }
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == id)
                    {
                        value = Mathf.Clamp01((e.mousePosition.x - r.x) / Mathf.Max(1f, r.width));
                        e.Use();
                    }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; e.Use(); }
                    break;
                case EventType.Repaint:
                    Panel(r, BgRaised, A(accent, 0.75f), 3);
                    float v = Mathf.Clamp01(value);
                    if (v > 0.001f) Fill(new Rect(r.x + Px(2f), r.y + Px(2f), (r.width - Px(4f)) * v, r.height - Px(4f)), A(accent, 0.85f));
                    float tx = r.x + (r.width - Px(8f)) * v;
                    Fill(new Rect(tx, r.y - Px(3f), Px(8f), r.height + Px(6f)), Color.white);
                    break;
            }
            return value;
        }

        static readonly Dictionary<GUIStyle, GUIStyle> btnSmallCache = new Dictionary<GUIStyle, GUIStyle>();
        static GUIStyle TinyButtonStyle(GUIStyle st)
        {
            GUIStyle o;
            if (btnSmallCache.TryGetValue(st, out o) && o.fontSize == Mathf.Max(7, Mathf.RoundToInt(9.5f * S))) return o;
            o = new GUIStyle(st);
            o.fontSize = Mathf.Max(7, Mathf.RoundToInt(9.5f * S));
            btnSmallCache[st] = o;
            return o;
        }

        // ================================================================ tooltips (hover 0.15 s; GDD 11.4)
        const float TipDelay = 0.15f;
        static string tipCand = null;
        static string tipLast = null;
        static float tipStart = -1f;

        public static void ResetTip() { tipCand = null; }

        /// <summary>Registers a tooltip candidate for rect r. Pass empty text to swallow tips inside r (top-most overlay).</summary>
        public static void Tip(Rect r, string text)
        {
            Event e = Event.current;
            if (e == null) return;
            if (!r.Contains(e.mousePosition)) return;
            tipCand = text ?? "";
        }

        public static string CurrentTipText
        {
            get
            {
                if (tipCand != null) return tipCand;
                if (tipLast != null && tipStart > 0f && Time.unscaledTime - tipStart < TipDelay + 0.1f) return tipLast;
                return "";
            }
        }

        public static void DrawTooltip()
        {
            float now = Time.unscaledTime;
            if (tipCand == null)
            {
                tipLast = null; tipStart = -1f;
                return;
            }
            if (tipCand.Length == 0) { tipLast = null; tipStart = -1f; return; }
            if (tipLast != tipCand) { tipLast = tipCand; tipStart = now; }
            if (now - tipStart < TipDelay) return;
            Event e = Event.current;
            if (e == null || e.type != EventType.Repaint) return;
            float maxW = Px(340f);
            float w = Mathf.Min(maxW, Mathf.Max(Px(160f), TextW(tipCand, SmallWrap == null ? Body : SmallWrap) + Px(18f)));
            float innerW = w - Px(16f);
            float h = TextH(tipCand, SmallWrap, innerW) + Px(14f);
            Vector2 m = e.mousePosition;
            float x = m.x + Px(16f), y = m.y + Px(18f);
            if (x + w > Screen.width - Px(4f)) x = m.x - w - Px(10f);
            if (y + h > Screen.height - Px(4f)) y = m.y - h - Px(10f);
            if (x < Px(4f)) x = Px(4f);
            if (y < Px(4f)) y = Px(4f);
            Rect r = new Rect(x, y, w, h);
            Panel(r, Hex("#10160F", 0.98f), A(Cyan, 0.75f), 4);
            Fill(new Rect(r.x + Px(2f), r.y + Px(2f), Px(3f), r.height - Px(4f)), Cyan);
            Label(new Rect(r.x + Px(10f), r.y + Px(6f), innerW, h - Px(10f)), tipCand, SmallWrap, Text);
        }

        /// <summary>Short key-cap glyph box (used in the controls overlay and camera cluster).</summary>
        public static void KeyCap(Rect r, string text, Color accent)
        {
            Panel(r, A(BgRaised, 0.96f), A(accent, 0.7f), 3);
            LabelC(r, text, LabelCaps10, Text);
        }

        public static string ColorHex(Color c) { return "#" + Key(c).Substring(0, 6); }
    }
}
