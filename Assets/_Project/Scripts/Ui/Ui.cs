// IMGUI 工具層：虛擬解析度縮放 + 統一樣式 + 常用元件
// 全部用程式畫，不需要任何 prefab / scene 物件。
using System.Collections.Generic;
using UnityEngine;

namespace Profiteer
{
    public static class Ui
    {
        // ---- 調色盤 ----
        public static readonly Color Bg = new Color(0.07f, 0.08f, 0.11f, 1f);
        public static readonly Color Panel = new Color(0.13f, 0.15f, 0.20f, 0.96f);
        public static readonly Color PanelLight = new Color(0.19f, 0.22f, 0.29f, 0.96f);
        public static readonly Color Line = new Color(0.32f, 0.36f, 0.45f, 1f);
        public static readonly Color TextCol = new Color(0.94f, 0.95f, 0.97f, 1f);
        public static readonly Color Dim = new Color(0.62f, 0.66f, 0.74f, 1f);
        public static readonly Color Gold = new Color(0.98f, 0.78f, 0.26f, 1f);
        public static readonly Color Red = new Color(0.89f, 0.27f, 0.23f, 1f);
        public static readonly Color Blue = new Color(0.23f, 0.49f, 0.89f, 1f);
        public static readonly Color Green = new Color(0.25f, 0.72f, 0.38f, 1f);
        public static readonly Color Btn = new Color(0.24f, 0.28f, 0.36f, 1f);
        public static readonly Color BtnHi = new Color(0.32f, 0.38f, 0.48f, 1f);
        public static readonly Color Danger = new Color(0.55f, 0.16f, 0.16f, 1f);
        public static readonly Color Disabled = new Color(0.18f, 0.19f, 0.22f, 1f);

        public static float VW = 1920f, VH = 1080f;
        private static float _scale = 1f;
        private static Vector2 _off;          // 虛擬座標 (0,0) 在螢幕上的位置（像素、原點左下）
        private static Font _font;
        private static readonly Dictionary<string, GUIStyle> _styles = new Dictionary<string, GUIStyle>();
        private static string _toast;
        private static float _toastUntil;

        public static bool Portrait { get { return VW < VH; } }

        /// <summary>IMGUI 虛擬座標 → 螢幕像素用的縮放（Canvas 版的輸入欄要對齊 IMGUI 的格子）。</summary>
        public static float Scale { get { return _scale; } }

        /// <summary>Ui 用的字型（Canvas 的 Text 要跟 IMGUI 用同一顆，中文字才畫得出來）。</summary>
        public static Font FontAsset { get { if (_font == null) Init(); return _font; } }

        /// <summary>把 IMGUI 虛擬座標的矩形換成螢幕像素矩形（原點左下，Overlay Canvas 用）。</summary>
        public static Rect ToScreen(Rect r)
        {
            return new Rect(_off.x + r.x * _scale,
                            _off.y + (VH - r.yMax) * _scale,
                            r.width * _scale,
                            r.height * _scale);
        }

        public static void Toast(string msg) { if (string.IsNullOrEmpty(msg)) return; _toast = msg; _toastUntil = Time.unscaledTime + 2.6f; }
        public static string CurrentToast { get { return Time.unscaledTime < _toastUntil ? _toast : null; } }

        public static void Init()
        {
            ArtCatalog.Init();
            _font = Resources.Load<Font>("Art/Fonts/font_ui");
            if (_font == null)
            {
                // 開發期：抓系統中文字型（打包前要放自己的字型，見素材清單 §6）
                _font = Font.CreateDynamicFontFromOSFont(
                    new[] { "Microsoft JhengHei", "Microsoft YaHei", "Noto Sans TC", "PingFang TC", "SimHei", "Arial Unicode MS", "Arial" }, 32);
            }
        }

        public static void Begin()
        {
            if (_font == null) Init();
            bool portrait = Screen.height >= Screen.width;
            VW = portrait ? 1080f : 1920f;
            VH = portrait ? 1920f : 1080f;
            float sx = Screen.width / VW;
            float sy = Screen.height / VH;
            _scale = Mathf.Min(sx, sy);
            float ox = (Screen.width - VW * _scale) * 0.5f;
            float oy = (Screen.height - VH * _scale) * 0.5f;
            _off = new Vector2(ox, oy);
            GUI.matrix = Matrix4x4.TRS(new Vector3(ox, oy, 0), Quaternion.identity, new Vector3(_scale, _scale, 1));
        }

        public static GUIStyle S(int size, TextAnchor anchor, bool bold = false)
        {
            string key = size + "_" + (int)anchor + "_" + (bold ? 1 : 0);
            GUIStyle st;
            if (_styles.TryGetValue(key, out st)) return st;
            st = new GUIStyle(GUI.skin.label);
            if (_font != null) st.font = _font;
            st.fontSize = size;
            st.alignment = anchor;
            st.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            st.wordWrap = true;
            st.richText = false;
            st.clipping = TextClipping.Clip;
            st.padding = new RectOffset(0, 0, 0, 0);
            st.margin = new RectOffset(0, 0, 0, 0);
            _styles[key] = st;
            return st;
        }

        /// <summary>
        /// v2.4：不換行的樣式。膠囊徽章這種「只有一行的高度」的元件一定要用它，
        /// 否則字一多就會折成兩行、第二行直接衝出膠囊（實機截圖抓到過）。
        /// </summary>
        public static GUIStyle SNoWrap(int size, TextAnchor anchor, bool bold = false)
        {
            string key = "nw_" + size + "_" + (int)anchor + "_" + (bold ? 1 : 0);
            GUIStyle st;
            if (_styles.TryGetValue(key, out st)) return st;
            st = new GUIStyle(S(size, anchor, bold));
            st.wordWrap = false;
            st.clipping = TextClipping.Clip;
            _styles[key] = st;
            return st;
        }

        public static void LabelNoWrap(Rect r, string text, int size = 28, Color? c = null, TextAnchor a = TextAnchor.MiddleLeft)
        {
            var old = GUI.color;
            GUI.color = c ?? TextCol;
            GUI.Label(r, text, SNoWrap(size, a));
            GUI.color = old;
        }

        // ---- 繪圖基本元件 ----
        public static void Rect(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, ArtCatalog.White);
            GUI.color = old;
        }

        public static void Tex(Rect r, Texture2D t, Color c)
        {
            if (t == null) { Rect(r, c); return; }
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, t, ScaleMode.StretchToFill, true);
            GUI.color = old;
        }

        public static void Border(Rect r, float w, Color c)
        {
            Rect(new Rect(r.x, r.y, r.width, w), c);
            Rect(new Rect(r.x, r.yMax - w, r.width, w), c);
            Rect(new Rect(r.x, r.y, w, r.height), c);
            Rect(new Rect(r.xMax - w, r.y, w, r.height), c);
        }

        public static void PanelBox(Rect r, Color? fill = null, Color? border = null, float borderW = 2f)
        {
            Rect(r, fill ?? Panel);
            Border(r, borderW, border ?? Line);
        }

        public static void Label(Rect r, string text, int size = 28, Color? c = null, TextAnchor a = TextAnchor.MiddleLeft)
        {
            var old = GUI.color;
            GUI.color = c ?? TextCol;
            GUI.Label(r, text, S(size, a));
            GUI.color = old;
        }

        /// <summary>按鈕。blockReason != null 表示不可按，點下去會吐出原因（「按不動的按鈕要說話」）。</summary>
        public static bool Button(Rect r, string label, int variant = 0, string blockReason = null, int fontSize = 30)
        {
            bool enabled = string.IsNullOrEmpty(blockReason);
            Color bg = enabled ? (variant == 2 ? Danger : (variant == 1 ? BtnHi : Btn)) : Disabled;
            Color border = enabled ? (variant == 2 ? new Color(0.85f, 0.35f, 0.3f) : Line) : new Color(0.3f, 0.31f, 0.34f);

            bool hover = enabled && r.Contains(Event.current.mousePosition);
            if (hover) bg = Color.Lerp(bg, Color.white, 0.12f);

            Rect(r, bg);
            Border(r, 2f, border);

            var oldc = GUI.color;
            GUI.color = enabled ? TextCol : new Color(0.45f, 0.46f, 0.5f);
            GUI.Label(r, label, S(fontSize, TextAnchor.MiddleCenter, true));
            GUI.color = oldc;

            if (GUI.Button(r, GUIContent.none, GUIStyle.none))
            {
                if (!enabled)
                {
                    Toast(blockReason);
                    return false;
                }
                return true;
            }
            return false;
        }

        public static bool Toggle(Rect r, bool value, string label, int fontSize = 28)
        {
            float box = r.height;
            var boxRect = new Rect(r.x, r.y, box, box);
            Rect(boxRect, value ? new Color(0.55f, 0.18f, 0.18f, 1f) : PanelLight);
            Border(boxRect, 2f, value ? new Color(0.95f, 0.4f, 0.35f) : Line);
            if (value) Label(boxRect, "X", 30, new Color(1f, 0.85f, 0.8f), TextAnchor.MiddleCenter);
            Label(new Rect(r.x + box + 12, r.y, r.width - box - 12, r.height), label, fontSize, value ? new Color(1f, 0.72f, 0.68f) : Dim);
            return GUI.Button(r, GUIContent.none, GUIStyle.none) ? !value : value;
        }

        public static void Bar(Rect r, float fill01, Color fill, Color? back = null)
        {
            Rect(r, back ?? new Color(0.1f, 0.11f, 0.14f, 1f));
            float w = Mathf.Clamp01(fill01) * (r.width - 4);
            if (w > 0) Rect(new Rect(r.x + 2, r.y + 2, w, r.height - 4), fill);
            Border(r, 2f, Line);
        }

        /// <summary>九宮格概念的圓角卡片（用生成的 roundrect 佔位圖）。</summary>
        public static void Card(Rect r, Color? fill = null)
        {
            var tex = ArtCatalog.Shape("roundrect");
            Tex(r, tex, fill ?? Panel);
        }

        public static void Shade(float alpha)
        {
            Rect(new Rect(0, 0, VW, VH), new Color(0, 0, 0, alpha));
        }

        public static void ToastDraw()
        {
            string t = CurrentToast;
            if (t == null) return;
            var st = S(30, TextAnchor.MiddleCenter, true);
            var size = st.CalcSize(new GUIContent(t));
            float w = Mathf.Min(VW - 80, size.x + 60);
            float h = 76;
            var r = new Rect((VW - w) * 0.5f, VH - h - 30, w, h);
            Rect(r, new Color(0.08f, 0.09f, 0.12f, 0.96f));
            Border(r, 2f, Gold);
            Label(r, t, 30, TextCol, TextAnchor.MiddleCenter);
        }

        public static string Money(long v)
        {
            return v.ToString("N0");
        }

        public static Color FactionColor(int f) { return f == 0 ? Red : Blue; }
        public static string FactionName(int f) { return Loc.Faction(f); }
    }
}
